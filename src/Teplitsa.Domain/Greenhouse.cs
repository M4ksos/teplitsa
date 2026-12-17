using System.ComponentModel.DataAnnotations.Schema;

namespace Teplitsa.Domain;

public class Greenhouse
{
    /// <summary>Минимальное расстояние между центрами двух устройств на схеме.</summary>
    public const double MinDistance = 35;

    public int Id { get; private set; }
    public string Name { get; set; } = "";
    public int Width { get; set; } = 800;
    public int Height { get; set; } = 400;
    public List<Sensor> Sensors { get; private set; } = new();
    public List<Actuator> Actuators { get; private set; } = new();

    [NotMapped]
    public IEnumerable<IDevice> Devices => Sensors.Cast<IDevice>().Concat(Actuators);

    /// <summary>Проверяет, можно ли поставить устройство в точку (x; y). <paramref name="ignore"/> — устройство, которое переносят.</summary>
    public void EnsureCanPlace(int x, int y, IDevice? ignore = null)
    {
        if (x < 0 || x > Width || y < 0 || y > Height)
            throw new DevicePlacementException($"Точка ({x}; {y}) за пределами теплицы {Width}×{Height}.");

        foreach (var d in Devices)
        {
            if (ReferenceEquals(d, ignore)) continue;
            var dx = d.Position.X - x;
            var dy = d.Position.Y - y;
            if (Math.Sqrt(dx * dx + dy * dy) < MinDistance)
                throw new DevicePlacementException($"Точка ({x}; {y}) слишком близко к другому устройству ({d.Position.X}; {d.Position.Y}).");
        }
    }

    public void PlaceSensor(Sensor sensor, int x, int y)
    {
        EnsureCanPlace(x, y);
        sensor.Position = new Position { X = x, Y = y };
        Sensors.Add(sensor);
    }

    public void PlaceActuator(Actuator actuator, int x, int y)
    {
        EnsureCanPlace(x, y);
        actuator.Position = new Position { X = x, Y = y };
        Actuators.Add(actuator);
    }

    /// <summary>Удаляет устройство с указанным Id. Возвращает true, если оно было найдено.</summary>
    public bool Remove(Guid id) =>
        Sensors.RemoveAll(s => s.Id == id) > 0 || Actuators.RemoveAll(a => a.Id == id) > 0;
}
