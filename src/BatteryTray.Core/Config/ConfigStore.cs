using System.Text.Json;
using System.Text.RegularExpressions;

namespace BatteryTray.Core.Config;

public static partial class ConfigStore
{
    static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>
    /// Carga la configuración. Si el archivo no existe lo crea con los valores por defecto.
    /// Si está roto, usa los valores por defecto pero NO lo pisa, para no perder lo que escribiste.
    /// </summary>
    public static AppConfig Load(string path)
    {
        if (!File.Exists(path))
        {
            var fresh = new AppConfig();
            Save(path, fresh);
            Log.Info($"Configuración creada con valores por defecto: {path}");
            return fresh;
        }

        try
        {
            var config = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(path), Options) ?? new AppConfig();
            Log.Info($"Configuración cargada: {path}");
            if (Migrate(config))
            {
                try
                {
                    Save(path, config);
                    Log.Info("Configuración actualizada al formato de ids nuevo");
                }
                catch (Exception ex)
                {
                    Log.Warn($"No se pudo guardar la configuración migrada: {ex.Message}");
                }
            }
            return config;
        }
        catch (Exception ex)
        {
            Log.Error($"No se pudo leer {path}, uso valores por defecto", ex);
            return new AppConfig();
        }
    }

    public static void Save(string path, AppConfig config)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(config, Options));
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>
    /// Ids viejos de mandos ("pad:VID:PID:{id de Windows}") → "pad:VID:PID". El id de Windows
    /// cambiaba con el puerto USB y lo que estaba oculto volvía a aparecer.
    /// </summary>
    internal static bool Migrate(AppConfig config)
    {
        var changed = false;

        string Fix(string id)
        {
            var m = OldPadIdRegex().Match(id);
            if (!m.Success) return id;
            changed = true;
            return $"pad:{m.Groups[1].Value.ToUpperInvariant()}:{m.Groups[2].Value.ToUpperInvariant()}";
        }

        config.HiddenDevices = config.HiddenDevices
            .Select(Fix)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var aliases = new Dictionary<string, string>();
        foreach (var (id, name) in config.Aliases)
            aliases[Fix(id)] = name;
        config.Aliases = aliases;
        if (config.TrayDevice is string tray) config.TrayDevice = Fix(tray);
        return changed;
    }

    [GeneratedRegex(@"^pad:([0-9A-Fa-f]{4}):([0-9A-Fa-f]{4}):.+$", RegexOptions.Singleline)]
    private static partial Regex OldPadIdRegex();
}
