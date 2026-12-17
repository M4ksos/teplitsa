namespace Teplitsa.Domain;

/// <summary>
/// Фабрика устройств: создаёт датчики и исполнительные устройства по типу,
/// чтобы остальной код не зависел от конкретных классов.
/// </summary>
public class DeviceFactory
{
    public Sensor CreateSensor(SensorType type, bool active)
    {
        if (!active)
            return new PassiveSensor(type);

        var (min, max) = DefaultRange(type);
        return new ActiveSensor(type) { MinAllowed = min, MaxAllowed = max };
    }

    public Actuator CreateActuator(ActuatorType type) => type switch
    {
        ActuatorType.Heater => new Heater(),
        ActuatorType.Cooler => new Cooler(),
        ActuatorType.Humidifier => new Humidifier(),
        ActuatorType.FertilizerDispenser => new FertilizerDispenser(),
        ActuatorType.LightSource => new LightSource(),
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Неизвестный тип устройства")
    };

    // стартовый коридор активного датчика; во время работы цикла его заменяет коридор из плана
    private static (double Min, double Max) DefaultRange(SensorType type) => type switch
    {
        SensorType.AirTemperature => (20, 30),
        SensorType.WaterTemperature => (15, 25),
        SensorType.AirHumidity => (80, 95),
        SensorType.PH => (5.0, 6.5),
        SensorType.Light => (0, 20000),
        SensorType.NutrientConcentration => (1, 3),
        _ => (double.MinValue, double.MaxValue)
    };
}
