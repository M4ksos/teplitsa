namespace Teplitsa.Domain;

/// <summary>
/// Инициатор команд ручного управления: выполняет команды, хранит историю для отмены
/// и помнит, какие устройства сейчас под ручным управлением (автоматика их не трогает).
/// </summary>
public class ManualControlService
{
    private readonly object _lock = new();
    private readonly Stack<IDeviceCommand> _history = new();
    private readonly HashSet<Guid> _manual = new();

    public void Run(IDeviceCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        lock (_lock)
        {
            command.Execute();
            _history.Push(command);
            if (command is SwitchDeviceCommand sw)
                _manual.Add(sw.DeviceId);
        }
    }

    /// <summary>Отменяет последнюю команду. Возвращает её или null, если истории нет.</summary>
    public IDeviceCommand? UndoLast()
    {
        lock (_lock)
        {
            if (_history.Count == 0) return null;

            var command = _history.Pop();
            command.Undo();

            // отменили все ручные действия над устройством: возвращаем его автоматике
            if (command is SwitchDeviceCommand sw &&
                !_history.OfType<SwitchDeviceCommand>().Any(c => c.DeviceId == sw.DeviceId))
                _manual.Remove(sw.DeviceId);

            return command;
        }
    }

    public bool IsOverridden(Guid deviceId)
    {
        lock (_lock) return _manual.Contains(deviceId);
    }

    public bool IsOverridden(Actuator device) => IsOverridden(device.Id);

    /// <summary>Вернуть устройство автоматике (его команды убираются из истории).</summary>
    public void Release(Guid deviceId)
    {
        lock (_lock)
        {
            _manual.Remove(deviceId);

            var keep = _history.Reverse()
                .Where(c => !(c is SwitchDeviceCommand sw && sw.DeviceId == deviceId))
                .ToList();
            _history.Clear();
            foreach (var c in keep) _history.Push(c);
        }
    }

    public void ReleaseAll()
    {
        lock (_lock)
        {
            _manual.Clear();
            _history.Clear();
        }
    }

    /// <summary>Описания последних команд, новые первыми.</summary>
    public IReadOnlyList<string> History(int max = 5)
    {
        lock (_lock) return _history.Take(max).Select(c => c.Description).ToList();
    }
}
