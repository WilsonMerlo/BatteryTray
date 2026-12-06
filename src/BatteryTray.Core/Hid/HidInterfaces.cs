using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace BatteryTray.Core.Hid;

/// <summary>
/// Lista las interfaces HID presentes directamente con CfgMgr, incluidas las que HidSharp
/// descarta porque no las puede abrir. Sirve para detectar colecciones a las que Windows niega el
/// acceso (p. ej. la del mouse, si la clase Mouse tiene una seguridad restringida a administradores).
/// </summary>
public static partial class HidInterfaces
{
    static Guid HidInterfaceGuid = new("4d1e55b2-f16f-11cf-88cb-001111000030");

    const int CrSuccess = 0;
    const uint PresentOnly = 0;   // CM_GET_DEVICE_INTERFACE_LIST_PRESENT
    const int ErrorAccessDenied = 5;

    public sealed record Blocked(int Vid, int Pid, string Path);

    /// <summary>Interfaces HID de ese fabricante que existen pero que Windows no deja abrir.</summary>
    /// <param name="openablePaths">Rutas que ya se sabe que abren (se saltean); null = probar todas.</param>
    public static List<Blocked> FindAccessDenied(int vid, IEnumerable<string>? openablePaths = null)
    {
        var known = (openablePaths ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = new List<Blocked>();
        foreach (var path in ListPaths())
        {
            if (known.Contains(path)) continue;
            var m = VidPidRegex().Match(path);
            if (!m.Success) continue;
            var v = int.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            if (v != vid) continue;
            var p = int.Parse(m.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

            using var h = CreateFileW(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (h.IsInvalid && Marshal.GetLastWin32Error() == ErrorAccessDenied)
                result.Add(new Blocked(v, p, path));
        }
        return result;
    }

    static List<string> ListPaths()
    {
        var guid = HidInterfaceGuid;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (CM_Get_Device_Interface_List_SizeW(out var len, ref guid, null, PresentOnly) != CrSuccess || len <= 1)
                return [];
            var buffer = new char[len];
            var cr = CM_Get_Device_Interface_List(ref guid, null, buffer, len, PresentOnly);
            if (cr == CrSuccess)
                return new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries).ToList();
            // CR_BUFFER_SMALL: apareció un dispositivo entre las dos llamadas.
        }
        return [];
    }

    [GeneratedRegex(@"vid_([0-9a-f]{4})&pid_([0-9a-f]{4})", RegexOptions.IgnoreCase)]
    private static partial Regex VidPidRegex();

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    static extern int CM_Get_Device_Interface_List_SizeW(out uint length, ref Guid interfaceClass, string? deviceId, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, EntryPoint = "CM_Get_Device_Interface_ListW")]
    static extern int CM_Get_Device_Interface_List(ref Guid interfaceClass, string? deviceId, char[] buffer, uint length, uint flags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFileW(string fileName, uint desiredAccess, uint shareMode,
        IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);
}
