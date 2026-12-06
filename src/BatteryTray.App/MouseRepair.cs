using System.ComponentModel;
using System.Diagnostics;
using BatteryTray.Core;
using BatteryTray.Core.Hid;

namespace BatteryTray.App;

/// <summary>
/// Repara la seguridad de la clase Mouse (ver <see cref="MouseClassSecurity"/>): la app, sin
/// permisos, junta los mouse bloqueados y se relanza a sí misma como administrador con
/// "--reparar-mouse" para hacer el cambio. Windows muestra el aviso de UAC.
/// </summary>
internal static class MouseRepair
{
    public const string Argument = "--reparar-mouse";

    /// <summary>Fabricantes cuyos mouse se leen por la colección del mouse.</summary>
    static readonly int[] Vendors = [0x1532 /* Razer */];

    /// <summary>Lanza la reparación elevada y espera a que termine. false si se canceló el UAC o falló.</summary>
    public static async Task<bool> RunElevatedAsync()
    {
        var blocked = Vendors.SelectMany(v => HidInterfaces.FindAccessDenied(v)).Select(b => b.Path).ToList();
        var psi = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = true,
            Verb = "runas",
        };
        psi.ArgumentList.Add(Argument);
        foreach (var path in blocked) psi.ArgumentList.Add(path);

        try
        {
            using var p = Process.Start(psi);
            if (p is null) return false;
            await p.WaitForExitAsync();
            Log.Info($"Reparación de permisos del mouse terminó con código {p.ExitCode}");
            return p.ExitCode == 0;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            Log.Info("Reparación de permisos del mouse: cancelada en el aviso de administrador");
            return false;
        }
    }

    /// <summary>Lo que corre el proceso elevado.</summary>
    public static int RunAsAdmin(IEnumerable<string> blockedPaths)
    {
        try
        {
            var before = MouseClassSecurity.Get();
            if (MouseClassSecurity.IsRestricted())
            {
                Log.Info($"Mouse: la clase tenía la seguridad {before}; se borra (vuelve a la de fábrica)");
                MouseClassSecurity.Remove();
                if (MouseClassSecurity.IsRestricted())
                {
                    Log.Error($"Mouse: Windows no aceptó borrar la seguridad de la clase ({MouseClassSecurity.Get()})");
                    return 2;
                }
            }
            MouseClassSecurity.RestartParents(blockedPaths);
            return 0;
        }
        catch (Exception ex)
        {
            Log.Error("No se pudieron reparar los permisos del mouse", ex);
            return 1;
        }
    }
}
