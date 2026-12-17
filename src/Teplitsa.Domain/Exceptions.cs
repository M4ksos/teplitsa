namespace Teplitsa.Domain;

/// <summary>Базовое исключение предметной области: ошибка, которую можно показать пользователю.</summary>
public class GreenhouseException : Exception
{
    public GreenhouseException(string message) : base(message) { }
    public GreenhouseException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>План выращивания не прошёл проверку (пересекающиеся стадии или слоты, неверные диапазоны).</summary>
public class InvalidGrowthPlanException : GreenhouseException
{
    public InvalidGrowthPlanException(string message) : base(message) { }
}

/// <summary>Устройство нельзя разместить в указанной точке (за границей теплицы или слишком близко к другому).</summary>
public class DevicePlacementException : GreenhouseException
{
    public DevicePlacementException(string message) : base(message) { }
}

/// <summary>Операция недопустима в текущем состоянии цикла (например, запуск при уже идущем цикле).</summary>
public class CycleStateException : GreenhouseException
{
    public CycleStateException(string message) : base(message) { }
}
