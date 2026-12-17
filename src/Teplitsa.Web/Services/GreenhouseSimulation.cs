using Microsoft.EntityFrameworkCore;
using Teplitsa.Domain;
using Teplitsa.Infrastructure;
using Teplitsa.Web.Models;

namespace Teplitsa.Web.Services;

/// <summary>
/// Фоновая эмуляция теплицы. Раз в 2 секунды обновляет показания датчиков,
/// запускает регулирование по плану выращивания и переключает устройства.
/// Страницы подписываются на <see cref="StateChanged"/> (паттерн «Наблюдатель»).
/// </summary>
public class GreenhouseSimulation : BackgroundService
{
    private const int LogCapacity = 50;

    private readonly IServiceScopeFactory _scopes;
    private readonly ManualControlService _manual;
    private readonly ILogger<GreenhouseSimulation> _logger;
    private readonly ControlSystem _control = new();
    private readonly Random _rng = new();
    private readonly object _sync = new();
    private readonly HashSet<Guid> _outOfRange = new();
    private readonly LinkedList<string> _log = new();      // новые записи в начале

    public Greenhouse? Greenhouse { get; private set; }
    /// <summary>Последний цикл теплицы: идущий или уже завершённый (null — циклов ещё не было).</summary>
    public GrowthCycle? Cycle { get; private set; }
    public TimeSlot? CurrentSlot { get; private set; }
    public bool IsRunning => Cycle is { IsActive: true };

    public event Action? StateChanged;

    public GreenhouseSimulation(IServiceScopeFactory scopes, ManualControlService manual,
                                ILogger<GreenhouseSimulation> logger)
    {
        _scopes = scopes;
        _manual = manual;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try
        {
            await ReloadAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Не удалось загрузить теплицу при старте симуляции");
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                var now = DateTime.Now;
                if (CycleIsOver(now))
                    await FinishCycleAsync(ct);

                Tick(now);
                StateChanged?.Invoke();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // ошибка одного такта не должна останавливать всю симуляцию
                _logger.LogError(ex, "Ошибка в такте симуляции");
            }
        }
    }

    /// <summary>Перечитывает теплицу и последний цикл из БД, сохраняя текущие показания и состояние устройств.</summary>
    public async Task ReloadAsync(CancellationToken ct = default)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GreenhouseDbContext>();

        var gh = await db.Greenhouses
            .AsNoTracking()
            .Include(g => g.Sensors)
            .Include(g => g.Actuators)
            .FirstAsync(ct);

        var cycle = await db.GrowthCycles
            .AsNoTracking()
            .Include(c => c.Plan)
            .Where(c => c.GreenhouseId == gh.Id)
            .OrderByDescending(c => c.StartedAt)
            .FirstOrDefaultAsync(ct);

        lock (_sync)
        {
            if (Greenhouse is not null)
            {
                // переносим состояние из старой копии, чтобы показания не «прыгали» после перезагрузки
                var oldSensors = Greenhouse.Sensors.ToDictionary(s => s.Id);
                foreach (var s in gh.Sensors)
                    if (oldSensors.TryGetValue(s.Id, out var old)) s.SetValue(old.CurrentValue);

                var oldActuators = Greenhouse.Actuators.ToDictionary(a => a.Id);
                for (var i = 0; i < gh.Actuators.Count; i++)
                {
                    var a = gh.Actuators[i];
                    if (oldActuators.TryGetValue(a.Id, out var old))
                    {
                        old.Position = a.Position;
                        gh.Actuators[i] = old;
                    }
                }
            }

            foreach (var s in gh.Sensors.OfType<ActiveSensor>())
                s.DeviationDetected += OnDeviation;

            _outOfRange.IntersectWith(gh.Sensors.Select(s => s.Id));
            Greenhouse = gh;
            Cycle = cycle;
        }

        StateChanged?.Invoke();
    }

    /// <summary>Завершает идущий цикл (вручную или когда закончились сутки плана).</summary>
    public async Task FinishCycleAsync(CancellationToken ct = default)
    {
        int cycleId;
        lock (_sync)
        {
            if (Cycle is not { IsActive: true } active)
                throw new CycleStateException("Нет идущего цикла выращивания.");
            cycleId = active.Id;
        }

        using (var scope = _scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<GreenhouseDbContext>();
            var cycle = await db.GrowthCycles.FirstAsync(c => c.Id == cycleId, ct);
            cycle.Finish(DateTime.Now);
            await db.SaveChangesAsync(ct);
        }

        AddLog("Цикл выращивания завершён.");
        await ReloadAsync(ct);
    }

    /// <summary>Выполнить действие под общей блокировкой (чтобы не пересечься с тактом симуляции).</summary>
    public void WithLock(Action action)
    {
        lock (_sync) action();
    }

    public void NotifyChanged() => StateChanged?.Invoke();

    public void AddLog(string message)
    {
        lock (_sync)
        {
            _log.AddFirst($"{DateTime.Now:HH:mm:ss}  {message}");
            while (_log.Count > LogCapacity) _log.RemoveLast();
        }
    }

    public IReadOnlyList<string> GetLog()
    {
        lock (_sync) return _log.ToList();
    }

    private bool CycleIsOver(DateTime now)
    {
        lock (_sync) return Cycle is { IsActive: true } c && c.IsOver(now);
    }

    private void OnDeviation(ActiveSensor sensor, double value)
    {
        lock (_sync)
        {
            // пишем в журнал один раз при выходе за коридор, а не на каждом такте
            if (_outOfRange.Add(sensor.Id))
                AddLog($"{Names.Sensor(sensor.Type)} ({sensor.Position.X}; {sensor.Position.Y}): " +
                       $"{value:F1} вне допуска {sensor.MinAllowed:F1}–{sensor.MaxAllowed:F1}");
        }
    }

    private void Tick(DateTime now)
    {
        lock (_sync)
        {
            var gh = Greenhouse;
            var cycle = Cycle;
            if (gh is null) return;

            if (cycle is null || !cycle.IsActive)
            {
                CurrentSlot = null;
                Apply(gh.Actuators, false);       // без цикла автоматика всё выключает
                return;
            }

            var stage = cycle.Plan.GetStageForDay(cycle.CurrentDay(now));
            var slot = stage?.GetSlotAt(now.TimeOfDay);
            CurrentSlot = slot;
            if (stage is null || slot is null)
            {
                Apply(gh.Actuators, false);  // вне расписания автоматические устройства выключены
                return;
            }

            // 1. эмуляция показаний: случайное блуждание плюс влияние включённых устройств
            foreach (var s in gh.Sensors)
            {
                if (s.Type == SensorType.Light)
                {
                    s.SetValue(gh.Actuators.OfType<LightSource>().Count(a => a.IsOn) * 1250);
                    continue;
                }

                var range = PlanRange(s.Type, stage);
                if (range is null) continue;
                var (min, max) = range.Value;

                var span = max - min;
                var lo = min - span * 0.3;     // «чуть шире допустимых значений»
                var hi = max + span * 0.3;

                var drift = gh.Actuators.Where(a => a.IsOn).Sum(a => a.GetInfluence(s.Type));
                var noise = (_rng.NextDouble() - 0.5) * span * 0.15;
                var current = s.CurrentValue == 0 ? (min + max) / 2 : s.CurrentValue;
                var value = Math.Clamp(current + drift + noise, lo, hi);

                if (s is ActiveSensor active)
                {
                    var (aMin, aMax) = AllowedNow(s.Type, stage, slot)!.Value;
                    active.MinAllowed = aMin;
                    active.MaxAllowed = aMax;
                    active.SetValue(value);
                    if (!active.IsOutOfRange) _outOfRange.Remove(active.Id);
                }
                else
                {
                    s.SetValue(value);
                }
            }

            // 2. регулирование по средним показаниям; если датчиков параметра нет, он считается нормальным
            double Avg(SensorType t, double fallback)
            {
                var values = gh.Sensors.Where(x => x.Type == t).Select(x => x.CurrentValue).ToList();
                return values.Count == 0 ? fallback : values.Average();
            }

            var cmd = _control.Regulate(
                new Readings(
                    Avg(SensorType.AirTemperature, slot.TargetTemperature),
                    Avg(SensorType.AirHumidity, (stage.MinHumidity + stage.MaxHumidity) / 2),
                    Avg(SensorType.PH, (stage.MinPh + stage.MaxPh) / 2)),
                stage, slot);

            Apply(gh.Actuators.OfType<Heater>(), cmd.HeaterOn);
            Apply(gh.Actuators.OfType<Cooler>(), cmd.CoolerOn);
            Apply(gh.Actuators.OfType<Humidifier>(), cmd.HumidifierOn);
            Apply(gh.Actuators.OfType<FertilizerDispenser>(), cmd.DispenserOn);
            Apply(gh.Actuators.OfType<LightSource>(), cmd.LightOn);
        }
    }

    // устройства под ручным управлением автоматика не трогает
    private void Apply(IEnumerable<Actuator> devices, bool on)
    {
        foreach (var d in devices)
        {
            if (_manual.IsOverridden(d)) continue;
            d.SetState(on);
        }
    }

    // диапазон по всему этапу: от него считаем границы эмуляции
    private static (double Min, double Max)? PlanRange(SensorType type, GrowthStage stage) => type switch
    {
        SensorType.AirTemperature => (stage.TimeSlots.Min(x => x.TargetTemperature - x.Tolerance),
                                      stage.TimeSlots.Max(x => x.TargetTemperature + x.Tolerance)),
        SensorType.AirHumidity => (stage.MinHumidity, stage.MaxHumidity),
        SensorType.PH => (stage.MinPh, stage.MaxPh),
        _ => null
    };

    // допустимый коридор прямо сейчас (для температуры зависит от слота)
    private static (double Min, double Max)? AllowedNow(SensorType type, GrowthStage stage, TimeSlot slot) => type switch
    {
        SensorType.AirTemperature => (slot.TargetTemperature - slot.Tolerance, slot.TargetTemperature + slot.Tolerance),
        _ => PlanRange(type, stage)
    };
}
