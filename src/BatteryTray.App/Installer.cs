using System.Diagnostics;
using BatteryTray.Core;

namespace BatteryTray.App;

/// <summary>
/// Instalación en un paso: si el .exe se abre desde otro lado (Descargas, después de formatear,
/// una versión nueva), se copia a %LocalAppData%\Programs\BatteryTray, activa el inicio con Windows
/// y arranca desde ahí. Abrir un .exe más nuevo encima de una instalación existente la actualiza.
/// No necesita administrador.
/// </summary>
internal static class Installer
{
    public const string SilentArgument = "--instalar";

    public static string InstallDir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "BatteryTray");

    public static string InstalledExe => Path.Combine(InstallDir, "BatteryTray.exe");

    public static bool IsInstalledCopy =>
        string.Equals(Path.GetFullPath(Environment.ProcessPath!), Path.GetFullPath(InstalledExe), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Solo el .exe publicado (un único archivo) se instala; una compilación de desarrollo
    /// (bin\Release con BatteryTray.dll al lado) corre donde está.
    /// </summary>
    public static bool IsPublishedSingleFile =>
        !File.Exists(Path.Combine(AppContext.BaseDirectory, "BatteryTray.dll"));

    /// <summary>Pregunta si instalar. true = se instaló y este proceso debe salir.</summary>
    public static bool OfferInstall()
    {
        var update = File.Exists(InstalledExe);
        var text = update
            ? $"Ya hay un BatteryTray instalado en\n{InstallDir}\n\n¿Reemplazarlo por esta versión ({Version})?"
            : $"¿Instalar BatteryTray en esta PC?\n\nSe copia a {InstallDir}, arranca con Windows y queda en la bandeja.\n\n" +
              "\"No\" lo abre solo esta vez, sin instalar.";
        var answer = MessageBox.Show(text, "BatteryTray", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1);
        if (answer != DialogResult.Yes) return false;
        return Install(showErrors: true);
    }

    public static bool Install(bool showErrors)
    {
        try
        {
            StopInstalledInstances();
            Directory.CreateDirectory(InstallDir);
            var tmp = InstalledExe + ".new";
            File.Copy(Environment.ProcessPath!, tmp, overwrite: true);
            File.Move(tmp, InstalledExe, overwrite: true);
            AutoStart.Set(true, InstalledExe);
            Log.Info($"Instalado {Version} en {InstallDir}");
            Process.Start(new ProcessStartInfo(InstalledExe) { UseShellExecute = true, WorkingDirectory = InstallDir });
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("No se pudo instalar", ex);
            if (showErrors)
                MessageBox.Show($"No se pudo instalar:\n{ex.Message}", "BatteryTray", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    /// <summary>Cierra el BatteryTray instalado que esté corriendo, para poder reemplazar el .exe.</summary>
    static void StopInstalledInstances()
    {
        var self = Environment.ProcessId;
        foreach (var p in Process.GetProcessesByName("BatteryTray"))
        {
            using (p)
            {
                if (p.Id == self) continue;
                string? path;
                try { path = p.MainModule?.FileName; }
                catch { continue; }   // de otro usuario o elevado: no es el nuestro
                if (!string.Equals(path, InstalledExe, StringComparison.OrdinalIgnoreCase)) continue;
                Log.Info($"Cerrando la instancia instalada (pid {p.Id}) para actualizarla");
                p.Kill();
                p.WaitForExit(10_000);
            }
        }
    }

    static string Version => typeof(Installer).Assembly.GetName().Version?.ToString(3) ?? "?";
}
