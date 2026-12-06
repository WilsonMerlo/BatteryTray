<#
.SYNOPSIS
    Saca la restricción de seguridad de la clase "Mouse" de Windows para que BatteryTray (y Razer
    Synapse, OpenRGB, etc.) puedan volver a leer la batería de los mouse sin ser administrador.

.DESCRIPTION
    Alguien (otro programa) le puso a la clase de dispositivos Mouse
    {4d36e96f-e325-11ce-bfc1-08002be10318} el descriptor de seguridad
        D:P(A;;GA;;;SY)(A;;GA;;;BA)
    que solo deja abrir los mouse a SYSTEM y a los administradores. Windows no trae esa propiedad
    por defecto: sin ella, cada mouse usa la seguridad normal de su driver.

    Qué hace el script:
      1. Muestra la seguridad actual de la clase.
      2. La guarda en clase-mouse-respaldo.txt (al lado del script) para poder deshacer.
      3. Borra la propiedad (vuelve al comportamiento de fábrica de Windows).
      4. Reinicia los mouse Razer para que tomen la seguridad nueva (el mouse se congela 1-2 s).

    No toca ningún otro dispositivo ni otra clase. Se puede deshacer con -Restaurar.

.PARAMETER SoloVer
    Solo muestra el estado actual; no cambia nada (no necesita administrador).

.PARAMETER Restaurar
    Vuelve a poner la seguridad guardada en clase-mouse-respaldo.txt.

.EXAMPLE
    Start-Process powershell -Verb RunAs -ArgumentList '-NoProfile -ExecutionPolicy Bypass -File "C:\...\Reparar-PermisosMouse.ps1"'
#>
param(
    [switch]$SoloVer,
    [switch]$Restaurar
)

$ErrorActionPreference = 'Stop'
$MouseClass = '{4d36e96f-e325-11ce-bfc1-08002be10318}'
$HidClass = '{745a17a0-74d3-11d0-b6fe-00a0c90f57da}'
$Backup = Join-Path $PSScriptRoot 'clase-mouse-respaldo.txt'
$LogFile = Join-Path $PSScriptRoot 'reparar-mouse-log.txt'
if (-not $SoloVer) { try { Start-Transcript -Path $LogFile -Append | Out-Null } catch { } }

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;

public static class MouseClassSecurity
{
    [StructLayout(LayoutKind.Sequential)]
    struct DEVPROPKEY { public Guid fmtid; public uint pid; }

    // DEVPKEY_DeviceClass_SecuritySDS
    static DEVPROPKEY SecuritySds = new DEVPROPKEY { fmtid = new Guid("4321918b-f69e-470d-a5de-4d88c75ad24b"), pid = 26 };

    const uint DEVPROP_TYPE_EMPTY = 0x0;
    const uint DEVPROP_TYPE_SECURITY_DESCRIPTOR_STRING = 0x14;
    const uint DICLASSPROP_INSTALLER = 0x1;
    const uint SPCRP_SECURITY_SDS = 0x18;

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiGetClassRegistryPropertyW(ref Guid g, uint prop, out uint type, StringBuilder buf, uint size, out uint req, IntPtr machine, IntPtr reserved);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiSetClassPropertyW(ref Guid g, ref DEVPROPKEY key, uint type, byte[] buffer, uint size, uint flags);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiSetClassRegistryPropertyW(ref Guid g, uint prop, byte[] buffer, uint size, IntPtr machine, IntPtr reserved);

    /// <summary>Método 2: borrar por la API vieja de propiedades de registro de la clase.</summary>
    public static void RemoveLegacy(string classGuid)
    {
        var g = new Guid(classGuid);
        if (!SetupDiSetClassRegistryPropertyW(ref g, SPCRP_SECURITY_SDS, null, 0, IntPtr.Zero, IntPtr.Zero))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }

    /// <summary>SDDL actual de la clase, o null si no tiene (comportamiento de fábrica).</summary>
    public static string Get(string classGuid)
    {
        var g = new Guid(classGuid);
        var sb = new StringBuilder(4096);
        uint type, req;
        if (SetupDiGetClassRegistryPropertyW(ref g, SPCRP_SECURITY_SDS, out type, sb, (uint)sb.Capacity * 2, out req, IntPtr.Zero, IntPtr.Zero))
            return sb.ToString();
        int err = Marshal.GetLastWin32Error();
        if (err == 13 || err == 2 || err == 0x490) return null;   // ERROR_INVALID_DATA / no existe
        throw new System.ComponentModel.Win32Exception(err);
    }

    public static void Remove(string classGuid)
    {
        var g = new Guid(classGuid);
        var key = SecuritySds;
        if (!SetupDiSetClassPropertyW(ref g, ref key, DEVPROP_TYPE_EMPTY, null, 0, DICLASSPROP_INSTALLER))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }

    public static void Set(string classGuid, string sddl)
    {
        var g = new Guid(classGuid);
        var key = SecuritySds;
        var bytes = Encoding.Unicode.GetBytes(sddl + "\0");
        if (!SetupDiSetClassPropertyW(ref g, ref key, DEVPROP_TYPE_SECURITY_DESCRIPTOR_STRING, bytes, (uint)bytes.Length, DICLASSPROP_INSTALLER))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }
}
'@

function Show-State {
    $sddl = [MouseClassSecurity]::Get($MouseClass)
    if ($sddl) { Write-Host "Seguridad de la clase Mouse: $sddl" -ForegroundColor Yellow }
    else { Write-Host 'Seguridad de la clase Mouse: (ninguna, de fábrica)' -ForegroundColor Green }
    return $sddl
}

function Restart-RazerMice {
    $mice = Get-PnpDevice -Class Mouse -PresentOnly | Where-Object InstanceId -like 'HID\VID_1532*'
    if (-not $mice) {
        Write-Host 'No hay mouse Razer enchufados: los cambios se aplican la próxima vez que se conecten.'
        return
    }
    # Se reinicia la interfaz USB padre: reiniciar solo la colección HID no le renueva la seguridad.
    $parents = $mice | ForEach-Object { (Get-PnpDeviceProperty -InstanceId $_.InstanceId -KeyName DEVPKEY_Device_Parent).Data } |
        Where-Object { $_ -like 'USB\*' } | Sort-Object -Unique
    Write-Host 'Reiniciando los receptores Razer (el mouse se congela 1-2 segundos)...'
    foreach ($p in $parents) {
        Write-Host "  $p"
        & pnputil.exe /restart-device "$p" | ForEach-Object { Write-Host "    $_" }
    }
}

function Test-Admin {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    return ([Security.Principal.WindowsPrincipal]$id).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

try {
    Write-Host ''
    $current = Show-State

    if ($SoloVer) { return }

    if (-not (Test-Admin)) {
        Write-Host ''
        Write-Host 'Hace falta abrir PowerShell como administrador para cambiar esto.' -ForegroundColor Red
        return
    }

    if ($Restaurar) {
        if (-not (Test-Path $Backup)) { throw "No existe el respaldo $Backup" }
        $saved = (Get-Content $Backup -Raw).Trim()
        if (-not $saved) { throw "El respaldo $Backup está vacío" }
        Write-Host ''
        Write-Host "Se va a volver a poner: $saved"
        if ((Read-Host 'Escribí S y Enter para seguir') -notmatch '^[sS]') { Write-Host 'Cancelado, no se cambió nada.'; return }
        [MouseClassSecurity]::Set($MouseClass, $saved)
        Show-State | Out-Null
        Restart-RazerMice
        Write-Host 'Listo: quedó como antes.' -ForegroundColor Green
        return
    }

    if (-not $current) {
        Write-Host 'No hay nada que reparar.' -ForegroundColor Green
        return
    }

    Write-Host ''
    Write-Host 'Se va a:'
    Write-Host "  1. Guardar la seguridad actual en $Backup"
    Write-Host '  2. Borrarla (Windows vuelve a usar la seguridad normal de cada mouse)'
    Write-Host '  3. Reiniciar los mouse Razer (se congelan 1-2 segundos)'
    if ((Read-Host 'Escribí S y Enter para seguir') -notmatch '^[sS]') { Write-Host 'Cancelado, no se cambió nada.'; return }

    # El respaldo se guarda una sola vez: si ya existe es el original y no se pisa.
    if (-not ((Test-Path $Backup) -and (Get-Content $Backup -Raw).Trim())) {
        Set-Content -Path $Backup -Value $current -Encoding UTF8
        Write-Host "Respaldo guardado en $Backup"
    } else {
        Write-Host "Ya había un respaldo en $Backup (se conserva)"
    }

    # Tres formas, de la más limpia a la más directa; se para en la primera que funciona.
    $hidSddl = [MouseClassSecurity]::Get($HidClass)
    $attempts = @(
        @{ Name = 'borrar la propiedad (SetupDiSetClassProperty)'; Run = { [MouseClassSecurity]::Remove($MouseClass) }; Ok = { -not $args[0] } },
        @{ Name = 'borrar la propiedad (SetupDiSetClassRegistryProperty)'; Run = { [MouseClassSecurity]::RemoveLegacy($MouseClass) }; Ok = { -not $args[0] } }
    )
    if ($hidSddl) {
        $attempts += @{ Name = "poner la misma seguridad que la clase HID ($hidSddl)"; Run = { [MouseClassSecurity]::Set($MouseClass, $hidSddl) }; Ok = { $args[0] -eq $hidSddl } }
    }

    $done = $false
    foreach ($a in $attempts) {
        Write-Host ''
        Write-Host "Intento: $($a.Name)"
        try { & $a.Run; Write-Host '  la API respondió OK' }
        catch { Write-Host "  la API devolvió error: $($_.Exception.Message) (0x$('{0:X8}' -f $_.Exception.InnerException.NativeErrorCode))" -ForegroundColor Yellow }
        Start-Sleep -Seconds 1
        $now = Show-State
        if (& $a.Ok $now) { $done = $true; break }
    }
    if (-not $done) { throw 'Ningún método cambió la seguridad; no se reinició ningún mouse.' }

    # ¿Hay algo que la vuelva a poner sola?
    Start-Sleep -Seconds 5
    Write-Host ''
    Write-Host 'Control 5 segundos después:'
    $later = Show-State
    if ($later -eq $current) { throw 'Algo volvió a poner la restricción enseguida (un servicio o driver instalado la está forzando).' }

    Restart-RazerMice
    Write-Host ''
    Write-Host 'Listo. BatteryTray va a leer el mouse en la próxima consulta (o con "Actualizar").' -ForegroundColor Green
    Write-Host 'Si sigue diciendo que Windows lo bloquea, desenchufá y volvé a enchufar el receptor del mouse'
    Write-Host '(o reiniciá la PC): algunos mouse conservan la seguridad vieja hasta que se vuelven a conectar.'
    Write-Host 'Para deshacer: el mismo script con -Restaurar.'
}
catch {
    Write-Host ''
    Write-Host "Error: $($_.Exception.Message)" -ForegroundColor Red
}
finally {
    if (-not $SoloVer) {
        try { Stop-Transcript | Out-Null } catch { }
        Write-Host ''
        Read-Host 'Enter para cerrar' | Out-Null
    }
}
