namespace BatteryTray.Core;

public enum DeviceKind { Unknown, Mouse, Keyboard, Headset, Earbuds, Controller }

public enum ChargingState { Unknown, NotCharging, Charging }

/// <summary>Parte de un dispositivo con batería propia (auricular izquierdo, estuche, etc.).</summary>
public sealed record BatteryComponent(string Name, int? Level, ChargingState Charging);

/// <summary>Una lectura de batería de un dispositivo.</summary>
public sealed record BatteryReading
{
    /// <summary>Identificador estable entre lecturas (lo usan los alias y la lista de ocultos).</summary>
    public required string Id { get; init; }

    public required string Name { get; init; }

    /// <summary>Nombre del proveedor que generó la lectura.</summary>
    public required string Source { get; init; }

    public DeviceKind Kind { get; init; }

    /// <summary>0-100, o null si no se sabe.</summary>
    public int? Level { get; init; }

    public ChargingState Charging { get; init; }

    public bool Connected { get; init; } = true;

    /// <summary>Momento en que se obtuvo el nivel.</summary>
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;

    public IReadOnlyList<BatteryComponent> Components { get; init; } = [];

    /// <summary>Aclaración para el usuario (por qué no hay datos, etc.).</summary>
    public string? Note { get; init; }

    /// <summary>
    /// VID:PID del aparato ("37D7:2401"), si se conoce. Sirve para no mostrar dos veces el mismo
    /// dispositivo cuando lo ven dos proveedores (p. ej. el proveedor de Flydigi y el de mandos de Windows).
    /// </summary>
    public string? HardwareId { get; init; }

    /// <summary>
    /// Lectura de respaldo: si otro proveedor informa el mismo <see cref="HardwareId"/>, gana el otro.
    /// </summary>
    public bool Fallback { get; init; }

    /// <summary>Arreglo que la app puede ofrecer para este dispositivo (ver <see cref="Fixes"/>), o null.</summary>
    public string? Fix { get; init; }

    public static string Hw(int vid, int pid) => $"{vid:X4}:{pid:X4}";
}

public static class Fixes
{
    /// <summary>Windows no deja abrir el mouse: reparar la seguridad de la clase Mouse (pide administrador).</summary>
    public const string MousePermissions = "mouse-permissions";
}
