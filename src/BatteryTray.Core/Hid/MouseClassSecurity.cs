using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace BatteryTray.Core.Hid;

/// <summary>
/// Seguridad de la clase de dispositivos "Mouse" de Windows.
///
/// Windows no trae esa propiedad: sin ella, cada mouse usa la seguridad normal de su driver y
/// cualquier programa puede mandarle feature reports (así se lee la batería de los Razer). Si otro
/// programa le pone <c>D:P(A;;GA;;;SY)(A;;GA;;;BA)</c>, solo SYSTEM y los administradores pueden
/// abrir los mouse y la batería deja de leerse.
///
/// Reparar necesita administrador: borra la propiedad y reinicia el dispositivo USB padre de cada
/// mouse bloqueado (reiniciar solo la colección HID no alcanza: el objeto conserva la seguridad
/// vieja hasta que se vuelve a crear, como al desenchufar y enchufar).
/// </summary>
public static class MouseClassSecurity
{
    public static readonly Guid MouseClass = new("4d36e96f-e325-11ce-bfc1-08002be10318");

    const uint SpcrpSecuritySds = 0x18;
    const int CrSuccess = 0;

    /// <summary>SDDL que tiene la clase, o null si no tiene (de fábrica).</summary>
    public static string? Get()
    {
        var g = MouseClass;
        var sb = new StringBuilder(4096);
        if (SetupDiGetClassRegistryPropertyW(ref g, SpcrpSecuritySds, out _, sb, (uint)sb.Capacity * 2, out _, IntPtr.Zero, IntPtr.Zero))
            return sb.ToString();
        return null;   // ERROR_INVALID_DATA: la propiedad no existe
    }

    /// <summary>La clase tiene una seguridad que no deja entrar a los usuarios comunes.</summary>
    public static bool IsRestricted()
    {
        var sddl = Get();
        if (string.IsNullOrEmpty(sddl)) return false;
        // Algún permiso para todos (WD), usuarios (BU), autenticados (AU) o interactivos (IU).
        return !(sddl.Contains(";;;WD)") || sddl.Contains(";;;BU)") || sddl.Contains(";;;AU)") || sddl.Contains(";;;IU)"));
    }

    /// <summary>Borra la seguridad de la clase. Necesita administrador.</summary>
    /// <remarks>SetupDiSetClassProperty con DEVPROP_TYPE_EMPTY devuelve "datos no válidos"; la API vieja sí funciona.</remarks>
    public static void Remove()
    {
        var g = MouseClass;
        if (!SetupDiSetClassRegistryPropertyW(ref g, SpcrpSecuritySds, null, 0, IntPtr.Zero, IntPtr.Zero))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    /// <summary>
    /// Reinicia el dispositivo padre (la interfaz USB) de cada colección HID dada, para que Windows
    /// vuelva a crear el mouse con la seguridad nueva. Necesita administrador.
    /// </summary>
    /// <param name="interfacePaths">Rutas \\?\hid#... de las colecciones bloqueadas.</param>
    /// <returns>Instancias reiniciadas (o con error).</returns>
    public static List<string> RestartParents(IEnumerable<string> interfacePaths)
    {
        var done = new List<string>();
        var parents = interfacePaths
            .Select(InstanceIdFromPath)
            .OfType<string>()
            .Select(ParentOf)
            .OfType<string>()
            .Where(p => p.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var parent in parents)
        {
            var psi = new ProcessStartInfo("pnputil.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
            };
            psi.ArgumentList.Add("/restart-device");
            psi.ArgumentList.Add(parent);
            using var p = Process.Start(psi)!;
            var output = p.StandardOutput.ReadToEnd().Trim().Replace(Environment.NewLine, " | ");
            p.WaitForExit(30_000);
            Log.Info($"Mouse: reinicio de {parent} → pnputil {p.ExitCode}: {output}");
            done.Add(parent);
        }
        return done;
    }

    /// <summary>\\?\hid#vid_1532&amp;pid_00df&amp;mi_00#8&amp;2114899d&amp;0&amp;0000#{guid} → HID\VID_1532&amp;PID_00DF&amp;MI_00\8&amp;2114899D&amp;0&amp;0000</summary>
    internal static string? InstanceIdFromPath(string path)
    {
        var p = path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path[4..] : path;
        var guid = p.LastIndexOf("#{", StringComparison.Ordinal);
        if (guid < 0) return null;
        p = p[..guid];
        var parts = p.Split('#');
        return parts.Length < 3 ? null : string.Join('\\', parts).ToUpperInvariant();
    }

    static string? ParentOf(string instanceId)
    {
        if (CM_Locate_DevNodeW(out var node, instanceId, 0) != CrSuccess) return null;
        if (CM_Get_Parent(out var parent, node, 0) != CrSuccess) return null;
        var sb = new StringBuilder(512);
        return CM_Get_Device_IDW(parent, sb, (uint)sb.Capacity, 0) == CrSuccess ? sb.ToString() : null;
    }

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiGetClassRegistryPropertyW(ref Guid g, uint prop, out uint type, StringBuilder buf, uint size, out uint req, IntPtr machine, IntPtr reserved);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiSetClassRegistryPropertyW(ref Guid g, uint prop, byte[]? buffer, uint size, IntPtr machine, IntPtr reserved);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    static extern int CM_Locate_DevNodeW(out uint devInst, string deviceId, uint flags);

    [DllImport("cfgmgr32.dll")]
    static extern int CM_Get_Parent(out uint parent, uint devInst, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    static extern int CM_Get_Device_IDW(uint devInst, StringBuilder buffer, uint length, uint flags);
}
