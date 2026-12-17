using System.ComponentModel.DataAnnotations.Schema;

namespace Teplitsa.Domain;

public class TimeSlot
{
    public TimeSpan Start { get; set; }
    public TimeSpan End { get; set; }
    public double TargetTemperature { get; set; }
    public double Tolerance { get; set; } = 1.0;   // допуск вокруг цели, чтобы реле не дребезжало
    public bool LightOn { get; set; }
}

public class GrowthStage
{
    public int DayFrom { get; set; }
    public int DayTo { get; set; }
    public double MinPh { get; set; }
    public double MaxPh { get; set; }
    public double MinHumidity { get; set; }
    public double MaxHumidity { get; set; }
    public List<TimeSlot> TimeSlots { get; set; } = new();

    public TimeSlot? GetSlotAt(TimeSpan timeOfDay) =>
        TimeSlots.FirstOrDefault(s => timeOfDay >= s.Start && timeOfDay < s.End);

    /// <summary>Проверка стадии. <paramref name="number"/> — порядковый номер для сообщений об ошибках.</summary>
    public void Validate(int number)
    {
        var who = $"Стадия {number}";

        if (DayFrom < 1)
            throw new InvalidGrowthPlanException($"{who}: первые сутки не могут быть меньше 1.");
        if (DayTo < DayFrom)
            throw new InvalidGrowthPlanException($"{who}: последние сутки не могут быть раньше первых.");
        if (MinPh < 0 || MaxPh > 14 || MinPh >= MaxPh)
            throw new InvalidGrowthPlanException($"{who}: коридор pH должен лежать в пределах 0–14, минимум меньше максимума.");
        if (MinHumidity < 0 || MaxHumidity > 100 || MinHumidity >= MaxHumidity)
            throw new InvalidGrowthPlanException($"{who}: коридор влажности должен лежать в пределах 0–100 %, минимум меньше максимума.");
        if (TimeSlots.Count == 0)
            throw new InvalidGrowthPlanException($"{who}: добавьте хотя бы один временной слот.");

        var ordered = TimeSlots.OrderBy(t => t.Start).ToList();
        for (var i = 0; i < ordered.Count; i++)
        {
            var t = ordered[i];
            var slot = $"{who}, слот {i + 1}";

            if (t.Start < TimeSpan.Zero || t.End > TimeSpan.FromHours(24) || t.Start >= t.End)
                throw new InvalidGrowthPlanException($"{slot}: время должно быть в пределах 0–24 ч, начало раньше конца.");
            if (t.Tolerance <= 0)
                throw new InvalidGrowthPlanException($"{slot}: допуск температуры должен быть больше нуля.");
            if (t.TargetTemperature < 0 || t.TargetTemperature > 60)
                throw new InvalidGrowthPlanException($"{slot}: целевая температура должна быть в пределах 0–60 °C.");
            if (i > 0 && t.Start < ordered[i - 1].End)
                throw new InvalidGrowthPlanException($"{who}: слоты {i} и {i + 1} пересекаются по времени.");
        }
    }
}

public class GrowthPlan
{
    public int Id { get; private set; }
    public string CropName { get; set; } = "";
    public List<GrowthStage> Stages { get; set; } = new();

    /// <summary>Последние сутки плана (после них цикл считается завершённым).</summary>
    [NotMapped]
    public int LastDay => Stages.Count == 0 ? 0 : Stages.Max(s => s.DayTo);

    public GrowthStage? GetStageForDay(int day) =>
        Stages.FirstOrDefault(s => day >= s.DayFrom && day <= s.DayTo);

    /// <summary>Проверяет план целиком; при ошибке бросает <see cref="InvalidGrowthPlanException"/>.</summary>
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(CropName))
            throw new InvalidGrowthPlanException("Не указано название культуры.");
        if (Stages.Count == 0)
            throw new InvalidGrowthPlanException("План должен содержать хотя бы одну стадию.");

        var ordered = Stages.OrderBy(s => s.DayFrom).ToList();
        for (var i = 0; i < ordered.Count; i++)
        {
            ordered[i].Validate(i + 1);
            if (i > 0 && ordered[i].DayFrom <= ordered[i - 1].DayTo)
                throw new InvalidGrowthPlanException($"Стадии {i} и {i + 1} пересекаются по суткам.");
        }
    }
}

public class GrowthCycle
{
    public int Id { get; private set; }
    public int GreenhouseId { get; set; }
    public GrowthPlan Plan { get; set; } = null!;
    public DateTime StartedAt { get; set; }
    public DateTime? FinishedAt { get; private set; }

    [NotMapped]
    public bool IsActive => FinishedAt is null;

    public TimeSpan Elapsed(DateTime now) => (FinishedAt ?? now) - StartedAt;

    // «прошло 12 суток, 7 часов» = идёт 13-е сутки
    public int CurrentDay(DateTime now) => (int)Elapsed(now).TotalDays + 1;

    /// <summary>Сутки плана закончились: цикл пора завершать.</summary>
    public bool IsOver(DateTime now) => CurrentDay(now) > Plan.LastDay;

    public void Finish(DateTime now)
    {
        if (!IsActive)
            throw new CycleStateException("Цикл выращивания уже завершён.");
        FinishedAt = now;
    }
}
