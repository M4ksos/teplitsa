using Microsoft.EntityFrameworkCore;
using Teplitsa.Domain;
using Teplitsa.Infrastructure;
using Teplitsa.Web.Models;

namespace Teplitsa.Web.Services;

/// <summary>
/// Паттерн «Фасад»: единая точка входа для страниц. Скрывает работу с базой данных,
/// симуляцией, фабрикой устройств и ручным управлением.
/// Каждая операция работает в своей области видимости (scope) контекста БД.
/// </summary>
public class GreenhouseFacade
{
    private readonly IServiceScopeFactory _scopes;
    private readonly GreenhouseSimulation _sim;
    private readonly ManualControlService _manual;
    private readonly DeviceFactory _factory;

    public GreenhouseFacade(IServiceScopeFactory scopes, GreenhouseSimulation sim,
                            ManualControlService manual, DeviceFactory factory)
    {
        _scopes = scopes;
        _sim = sim;
        _manual = manual;
        _factory = factory;
    }

    // ---------- планы выращивания ----------

    public async Task<List<GrowthPlan>> GetPlansAsync()
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GreenhouseDbContext>();
        return await db.GrowthPlans.AsNoTracking().OrderBy(p => p.CropName).ToListAsync();
    }

    /// <summary>Сохраняет план. <paramref name="id"/> = 0 — новый план. Возвращает Id сохранённого плана.</summary>
    public async Task<int> SavePlanAsync(int id, GrowthPlan data)
    {
        data.Validate();

        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GreenhouseDbContext>();

        GrowthPlan target;
        if (id == 0)
        {
            target = new GrowthPlan();
            db.GrowthPlans.Add(target);
        }
        else
        {
            target = await db.GrowthPlans.FirstOrDefaultAsync(p => p.Id == id)
                     ?? throw new GreenhouseException("План не найден (возможно, он уже удалён).");
        }

        target.CropName = data.CropName.Trim();
        target.Stages.Clear();
        foreach (var stage in data.Stages)
            target.Stages.Add(CloneStage(stage));

        await db.SaveChangesAsync();
        await _sim.ReloadAsync();               // если правили идущий цикл, симуляция сразу подхватит изменения
        return target.Id;
    }

    public async Task DeletePlanAsync(int id)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GreenhouseDbContext>();

        if (await db.GrowthCycles.AnyAsync(c => c.Plan.Id == id))
            throw new GreenhouseException("По этому плану уже запускались циклы выращивания, удалить его нельзя.");

        var plan = await db.GrowthPlans.FirstOrDefaultAsync(p => p.Id == id)
                   ?? throw new GreenhouseException("План не найден.");
        db.GrowthPlans.Remove(plan);
        await db.SaveChangesAsync();
    }

    // ---------- цикл выращивания ----------

    public async Task StartCycleAsync(int planId)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GreenhouseDbContext>();

        var plan = await db.GrowthPlans.FirstOrDefaultAsync(p => p.Id == planId)
                   ?? throw new GreenhouseException("Выберите план выращивания.");
        plan.Validate();

        var greenhouse = await db.Greenhouses.FirstAsync();
        var running = await db.GrowthCycles.AnyAsync(c => c.GreenhouseId == greenhouse.Id && c.FinishedAt == null);
        if (running)
            throw new CycleStateException("В теплице уже идёт цикл выращивания. Сначала завершите его.");

        db.GrowthCycles.Add(new GrowthCycle
        {
            GreenhouseId = greenhouse.Id,
            Plan = plan,
            StartedAt = DateTime.Now
        });
        await db.SaveChangesAsync();

        _manual.ReleaseAll();                   // новый цикл начинается в автоматическом режиме
        _sim.AddLog($"Запущен цикл выращивания: {plan.CropName}.");
        await _sim.ReloadAsync();
    }

    public Task FinishCycleAsync() => _sim.FinishCycleAsync();

    // ---------- размещение устройств ----------

    public async Task PlaceSensorAsync(SensorType type, bool active, int x, int y)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GreenhouseDbContext>();

        var greenhouse = await LoadGreenhouseAsync(db);
        var sensor = _factory.CreateSensor(type, active);
        greenhouse.PlaceSensor(sensor, x, y);   // проверка границ и расстояния, может бросить DevicePlacementException

        db.Add(sensor);
        db.Entry(sensor).Property("GreenhouseId").CurrentValue = greenhouse.Id;
        await db.SaveChangesAsync();

        _sim.AddLog($"Оператор добавил датчик: {Names.Sensor(type)} ({x}; {y}).");
        await _sim.ReloadAsync();
    }

    public async Task PlaceActuatorAsync(ActuatorType type, int x, int y)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GreenhouseDbContext>();

        var greenhouse = await LoadGreenhouseAsync(db);
        var actuator = _factory.CreateActuator(type);
        greenhouse.PlaceActuator(actuator, x, y);

        db.Add(actuator);
        db.Entry(actuator).Property("GreenhouseId").CurrentValue = greenhouse.Id;
        await db.SaveChangesAsync();

        _sim.AddLog($"Оператор добавил устройство: {Names.Actuator(type)} ({x}; {y}).");
        await _sim.ReloadAsync();
    }

    public async Task MoveDeviceAsync(Guid id, int x, int y)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GreenhouseDbContext>();

        var greenhouse = await LoadGreenhouseAsync(db);
        var device = greenhouse.Devices.FirstOrDefault(d => d.Id == id)
                     ?? throw new GreenhouseException("Устройство не найдено.");
        greenhouse.EnsureCanPlace(x, y, ignore: device);

        IDevice tracked = (IDevice?)await db.Set<Sensor>().FirstOrDefaultAsync(s => s.Id == id)
                          ?? await db.Set<Actuator>().FirstAsync(a => a.Id == id);
        tracked.Position.X = x;
        tracked.Position.Y = y;
        await db.SaveChangesAsync();

        await _sim.ReloadAsync();
    }

    public async Task RemoveDeviceAsync(Guid id)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GreenhouseDbContext>();

        var sensor = await db.Set<Sensor>().FirstOrDefaultAsync(s => s.Id == id);
        if (sensor is not null)
        {
            db.Remove(sensor);
        }
        else
        {
            var actuator = await db.Set<Actuator>().FirstOrDefaultAsync(a => a.Id == id)
                           ?? throw new GreenhouseException("Устройство не найдено.");
            db.Remove(actuator);
        }

        await db.SaveChangesAsync();
        _manual.Release(id);
        _sim.AddLog("Оператор удалил устройство.");
        await _sim.ReloadAsync();
    }

    // ---------- ручное управление ----------

    public Task SwitchDeviceAsync(Guid id, bool on)
    {
        _sim.WithLock(() =>
        {
            var actuator = _sim.Greenhouse?.Actuators.FirstOrDefault(a => a.Id == id)
                           ?? throw new GreenhouseException("Устройство не найдено.");

            var text = $"{(on ? "Включить" : "Выключить")}: {Names.Actuator(actuator.Type)}";
            _manual.Run(new SwitchDeviceCommand(actuator, on, text));
            _sim.AddLog($"Оператор вручную: {text.ToLowerInvariant()}.");
        });

        _sim.NotifyChanged();
        return Task.CompletedTask;
    }

    public Task UndoLastCommandAsync()
    {
        IDeviceCommand? undone = null;
        _sim.WithLock(() => undone = _manual.UndoLast());

        if (undone is null)
            throw new GreenhouseException("Нет действий для отмены.");

        _sim.AddLog($"Отменено: {undone.Description.ToLowerInvariant()}.");
        _sim.NotifyChanged();
        return Task.CompletedTask;
    }

    public Task ReleaseDeviceAsync(Guid id)
    {
        _manual.Release(id);
        _sim.AddLog("Устройство возвращено автоматике.");
        _sim.NotifyChanged();
        return Task.CompletedTask;
    }

    public bool IsManual(Guid id) => _manual.IsOverridden(id);

    public IReadOnlyList<string> CommandHistory(int max = 5) => _manual.History(max);

    // ---------- вспомогательное ----------

    private static async Task<Greenhouse> LoadGreenhouseAsync(GreenhouseDbContext db) =>
        await db.Greenhouses
            .AsNoTracking()
            .Include(g => g.Sensors)
            .Include(g => g.Actuators)
            .FirstAsync();

    private static GrowthStage CloneStage(GrowthStage s) => new()
    {
        DayFrom = s.DayFrom,
        DayTo = s.DayTo,
        MinPh = s.MinPh,
        MaxPh = s.MaxPh,
        MinHumidity = s.MinHumidity,
        MaxHumidity = s.MaxHumidity,
        TimeSlots = s.TimeSlots.Select(t => new TimeSlot
        {
            Start = t.Start,
            End = t.End,
            TargetTemperature = t.TargetTemperature,
            Tolerance = t.Tolerance,
            LightOn = t.LightOn
        }).ToList()
    };
}
