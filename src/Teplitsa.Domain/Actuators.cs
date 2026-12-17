namespace Teplitsa.Domain;

public abstract class Actuator : IDevice
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public ActuatorType Type { get; private set; }
    public Position Position { get; set; } = new();
    public bool IsOn { get; private set; }

    protected Actuator() { }
    protected Actuator(ActuatorType type) => Type = type;

    public void TurnOn() => IsOn = true;
    public void TurnOff() => IsOn = false;
    public void SetState(bool on) => IsOn = on;

    /// <summary>
    /// На сколько единиц за один такт эмуляции включённое устройство сдвигает значение параметра.
    /// Каждый тип устройства переопределяет метод по-своему (полиморфизм).
    /// </summary>
    public virtual double GetInfluence(SensorType parameter) => 0;
}

public class Heater : Actuator
{
    public Heater() : base(ActuatorType.Heater) { }

    public override double GetInfluence(SensorType parameter) => parameter switch
    {
        SensorType.AirTemperature => 0.1,
        SensorType.AirHumidity => -0.2,   // нагрев сушит воздух
        _ => 0
    };
}

public class Cooler : Actuator
{
    public Cooler() : base(ActuatorType.Cooler) { }

    public override double GetInfluence(SensorType parameter) => parameter switch
    {
        SensorType.AirTemperature => -0.2,
        _ => 0
    };
}

public class Humidifier : Actuator
{
    public Humidifier() : base(ActuatorType.Humidifier) { }

    public override double GetInfluence(SensorType parameter) => parameter switch
    {
        SensorType.AirHumidity => 0.75,
        _ => 0
    };
}

public class FertilizerDispenser : Actuator
{
    public FertilizerDispenser() : base(ActuatorType.FertilizerDispenser) { }

    public override double GetInfluence(SensorType parameter) => parameter switch
    {
        SensorType.PH => 0.0125,
        _ => 0
    };
}

public class LightSource : Actuator
{
    public LightSource() : base(ActuatorType.LightSource) { }
}
