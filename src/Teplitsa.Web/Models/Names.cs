using Teplitsa.Domain;

namespace Teplitsa.Web.Models;

/// <summary>Русские названия типов для интерфейса.</summary>
public static class Names
{
    public static string Sensor(SensorType type) => type switch
    {
        SensorType.AirTemperature => "Температура воздуха",
        SensorType.WaterTemperature => "Температура воды",
        SensorType.AirHumidity => "Влажность воздуха",
        SensorType.PH => "Кислотность (pH)",
        SensorType.Light => "Освещённость",
        SensorType.NutrientConcentration => "Питательные вещества",
        _ => type.ToString()
    };

    public static string Actuator(ActuatorType type) => type switch
    {
        ActuatorType.Heater => "Обогреватель",
        ActuatorType.Cooler => "Кондиционер",
        ActuatorType.Humidifier => "Увлажнитель",
        ActuatorType.FertilizerDispenser => "Дозатор удобрений",
        ActuatorType.LightSource => "Источник освещения",
        _ => type.ToString()
    };

    /// <summary>Типы датчиков, значения которых умеет эмулировать симуляция.</summary>
    public static readonly SensorType[] SupportedSensors =
    {
        SensorType.AirTemperature, SensorType.AirHumidity, SensorType.PH, SensorType.Light
    };
}
