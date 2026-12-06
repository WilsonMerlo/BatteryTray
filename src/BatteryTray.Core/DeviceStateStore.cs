using System.Text.Json;
using System.Text.Json.Serialization;

namespace BatteryTray.Core;

/// <summary>
/// Guarda la última lectura de cada dispositivo en %AppData%\BatteryTray\devices.json.
///
/// Así, después de reiniciar la PC o de cambiar un receptor de puerto, los dispositivos siguen en la
/// lista ("Desconectado · última lectura …") hasta que vuelven a responder, en vez de desaparecer.
/// </summary>
public static class DeviceStateStore
{
    /// <summary>Un dispositivo que no responde hace más que esto se olvida.</summary>
    static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);

    static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static List<BatteryReading> Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return [];
            var list = JsonSerializer.Deserialize<List<BatteryReading>>(File.ReadAllText(path), Options) ?? [];
            var now = DateTimeOffset.Now;
            return list
                .Where(r => !string.IsNullOrWhiteSpace(r.Id) && now - r.Timestamp < MaxAge)
                .Select(r => r with
                {
                    Connected = false,
                    Note = null,
                    Fix = null,
                    Components = r.Components ?? [],
                })
                .ToList();
        }
        catch (Exception ex)
        {
            Log.Warn($"No se pudo leer {path}: {ex.Message}");
            return [];
        }
    }

    public static void Save(string path, IEnumerable<BatteryReading> readings)
    {
        try
        {
            // Solo vale la pena recordar los que alguna vez dieron un nivel.
            var keep = readings.Where(r => r.Level is not null).ToList();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(keep, Options));
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception ex)
        {
            Log.Warn($"No se pudo guardar {path}: {ex.Message}");
        }
    }
}
