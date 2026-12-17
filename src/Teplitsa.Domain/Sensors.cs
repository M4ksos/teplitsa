namespace Teplitsa.Domain;

/// <summary>Делегат для извещения об отклонении значения датчика от допустимого коридора.</summary>
public delegate void DeviationHandler(ActiveSensor sensor, double value);

public abstract class Sensor : IDevice
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public SensorType Type { get; private set; }
    public Position Position { get; set; } = new();
    public double CurrentValue { get; protected set; }

    protected Sensor() { }                       // для EF Core
    protected Sensor(SensorType type) => Type = type;

    /// <summary>Записать новое показание. Наследники могут расширить поведение.</summary>
    public virtual void SetValue(double value) => CurrentValue = value;
}

/// <summary>Пассивный датчик: хранит значение и отдаёт его по запросу.</summary>
public class PassiveSensor : Sensor
{
    private PassiveSensor() { }
    public PassiveSensor(SensorType type) : base(type) { }

    public double Read() => CurrentValue;
}

/// <summary>Активный датчик: сам следит за значением и извещает, когда оно выходит из допустимого коридора.</summary>
public class ActiveSensor : Sensor
{
    public double MinAllowed { get; set; }
    public double MaxAllowed { get; set; }

    public event DeviationHandler? DeviationDetected;

    private ActiveSensor() { }
    public ActiveSensor(SensorType type) : base(type) { }

    public bool IsOutOfRange => CurrentValue < MinAllowed || CurrentValue > MaxAllowed;

    public override void SetValue(double value)
    {
        base.SetValue(value);
        if (IsOutOfRange)
            DeviationDetected?.Invoke(this, value);
    }
}
