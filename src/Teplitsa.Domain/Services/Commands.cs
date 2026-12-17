namespace Teplitsa.Domain;

/// <summary>Паттерн «Команда»: действие над устройством, которое можно выполнить и отменить.</summary>
public interface IDeviceCommand
{
    string Description { get; }
    void Execute();
    void Undo();
}

public class SwitchDeviceCommand : IDeviceCommand
{
    private readonly Actuator _device;
    private readonly bool _turnOn;
    private readonly string? _description;
    private bool _previous;

    public SwitchDeviceCommand(Actuator device, bool turnOn, string? description = null)
    {
        _device = device ?? throw new ArgumentNullException(nameof(device));
        _turnOn = turnOn;
        _description = description;
    }

    public Guid DeviceId => _device.Id;

    public string Description => _description ?? $"{(_turnOn ? "On" : "Off")} {_device.Type}";

    public void Execute()
    {
        _previous = _device.IsOn;      // запоминаем состояние для отмены
        _device.SetState(_turnOn);
    }

    public void Undo() => _device.SetState(_previous);
}
