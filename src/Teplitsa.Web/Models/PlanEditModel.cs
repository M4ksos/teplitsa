using Teplitsa.Domain;

namespace Teplitsa.Web.Models;

/// <summary>
/// Редактируемая копия плана для формы. Время хранится в часах (число), потому что поле
/// ввода работает с числами, а в доменный план превращается через <see cref="ToDomain"/>.
/// </summary>
public class PlanEditModel
{
    public int Id { get; set; }
    public string CropName { get; set; } = "";
    public List<StageEditModel> Stages { get; set; } = new();

    public static PlanEditModel CreateDefault() => new()
    {
        CropName = "",
        Stages = { StageEditModel.CreateDefault(1) }
    };

    public static PlanEditModel From(GrowthPlan plan) => new()
    {
        Id = plan.Id,
        CropName = plan.CropName,
        Stages = plan.Stages
            .OrderBy(s => s.DayFrom)
            .Select(s => new StageEditModel
            {
                DayFrom = s.DayFrom,
                DayTo = s.DayTo,
                MinPh = s.MinPh,
                MaxPh = s.MaxPh,
                MinHumidity = s.MinHumidity,
                MaxHumidity = s.MaxHumidity,
                Slots = s.TimeSlots
                    .OrderBy(t => t.Start)
                    .Select(t => new SlotEditModel
                    {
                        StartHour = t.Start.TotalHours,
                        EndHour = t.End.TotalHours,
                        TargetTemperature = t.TargetTemperature,
                        Tolerance = t.Tolerance,
                        LightOn = t.LightOn
                    }).ToList()
            }).ToList()
    };

    public GrowthPlan ToDomain() => new()
    {
        CropName = CropName?.Trim() ?? "",
        Stages = Stages.Select(s => new GrowthStage
        {
            DayFrom = s.DayFrom,
            DayTo = s.DayTo,
            MinPh = s.MinPh,
            MaxPh = s.MaxPh,
            MinHumidity = s.MinHumidity,
            MaxHumidity = s.MaxHumidity,
            TimeSlots = s.Slots.Select(t => new TimeSlot
            {
                Start = TimeSpan.FromHours(t.StartHour),
                End = TimeSpan.FromHours(t.EndHour),
                TargetTemperature = t.TargetTemperature,
                Tolerance = t.Tolerance,
                LightOn = t.LightOn
            }).ToList()
        }).ToList()
    };
}

public class StageEditModel
{
    public int DayFrom { get; set; }
    public int DayTo { get; set; }
    public double MinPh { get; set; }
    public double MaxPh { get; set; }
    public double MinHumidity { get; set; }
    public double MaxHumidity { get; set; }
    public List<SlotEditModel> Slots { get; set; } = new();

    public static StageEditModel CreateDefault(int dayFrom) => new()
    {
        DayFrom = dayFrom,
        DayTo = dayFrom + 29,
        MinPh = 5.0,
        MaxPh = 6.0,
        MinHumidity = 85,
        MaxHumidity = 95,
        Slots =
        {
            new SlotEditModel { StartHour = 0, EndHour = 14, TargetTemperature = 28, LightOn = true },
            new SlotEditModel { StartHour = 14, EndHour = 24, TargetTemperature = 22, LightOn = false }
        }
    };
}

public class SlotEditModel
{
    public double StartHour { get; set; }
    public double EndHour { get; set; }
    public double TargetTemperature { get; set; }
    public double Tolerance { get; set; } = 1.0;
    public bool LightOn { get; set; }
}
