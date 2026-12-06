using BatteryTray.Core;
using BatteryTray.Core.Config;

namespace BatteryTray.App;

internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        Log.Init(AppPaths.LogDir);
        Application.ThreadException += (_, e) => Log.Error("Excepción no controlada en la interfaz", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error("Excepción no controlada", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Error("Tarea con excepción no observada", e.Exception);
            e.SetObserved();
        };

        // Modo de prueba: dibuja la ventanita y los íconos a un PNG y sale.
        if (args.Length >= 2 && args[0] == "--preview")
            return Preview.Run(args[1]);

        // Proceso elevado que lanza la app para reparar los permisos del mouse.
        if (args.Length >= 1 && args[0] == MouseRepair.Argument)
            return MouseRepair.RunAsAdmin(args.Skip(1));

        // Instalar/actualizar sin preguntar.
        if (args.Length >= 1 && args[0] == Installer.SilentArgument)
            return Installer.Install(showErrors: false) ? 0 : 1;

        var firstRun = !File.Exists(AppPaths.ConfigFile);

        // Abierto desde Descargas (o una versión nueva): ofrecer instalarlo en su carpeta fija.
        if (args.Length == 0 && Installer.IsPublishedSingleFile && !Installer.IsInstalledCopy && Installer.OfferInstall())
            return 0;

        // Una sola instancia por usuario.
        using var mutex = new Mutex(initiallyOwned: true, @"Local\BatteryTray.App", out var isFirst);
        if (!isFirst)
        {
            Log.Info("Ya hay una instancia corriendo; salgo");
            return 0;
        }

        Log.Info($"BatteryTray iniciado ({Environment.ProcessPath})");

        // Primera vez en esta PC (p. ej. después de formatear) desde la carpeta instalada: que arranque con Windows.
        if (firstRun && Installer.IsInstalledCopy)
        {
            try { AutoStart.Set(true); Log.Info("Primera ejecución: inicio con Windows activado"); }
            catch (Exception ex) { Log.Error("No se pudo activar el inicio con Windows", ex); }
        }
        Application.Run(new TrayApplicationContext());
        return 0;
    }
}
