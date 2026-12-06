using Windows.Gaming.Input;

namespace BatteryTray.Core.Providers;

/// <summary>
/// Cualquier mando que Windows reconozca (Xbox por adaptador inalámbrico, Bluetooth o USB, y otros
/// compatibles) y que informe batería por Windows.Gaming.Input.
///
/// Ojo: los mandos de Xbox informan la batería en pasos gruesos (vacío/bajo/medio/lleno),
/// así que vas a ver valores como 70 % y no el número exacto. Los mandos de terceros en modo
/// XInput (Flydigi, etc.) suelen informar un 100 % fijo: por eso estas lecturas son de respaldo y
/// se ocultan si un proveedor propio ve el mismo VID:PID.
///
/// El id es "pad:VID:PID" (más "#2", "#3"… si hay varios iguales): el NonRoamableId de Windows
/// cambia al enchufar el receptor en otro puerto y rompía los alias y la lista de ocultos.
/// </summary>
public sealed class GameControllerProvider : IBatteryProvider
{
    public string Name => "Mandos (Windows.Gaming.Input)";

    /// <summary>La lista de mandos se llena en segundo plano después del primer acceso.</summary>
    public void Start()
    {
        _ = RawGameController.RawGameControllers;
        _ = Gamepad.Gamepads;
    }

    public Task<IReadOnlyList<BatteryReading>> QueryAsync(CancellationToken ct)
    {
        var readings = new List<BatteryReading>();
        var count = new Dictionary<string, int>();
        foreach (var rc in RawGameController.RawGameControllers.OrderBy(c => c.NonRoamableId, StringComparer.Ordinal))
        {
            var report = rc.TryGetBatteryReport();
            // Con cable o sin batería: Windows devuelve NotPresent (o nada).
            if (report is null || report.Status == Windows.System.Power.BatteryStatus.NotPresent) continue;

            int? level = report.RemainingCapacityInMilliwattHours is int rem && report.FullChargeCapacityInMilliwattHours is int full && full > 0
                ? (int)Math.Round(Math.Clamp(rem * 100.0 / full, 0, 100))
                : null;

            var hw = BatteryReading.Hw(rc.HardwareVendorId, rc.HardwareProductId);
            var n = count[hw] = count.GetValueOrDefault(hw) + 1;
            readings.Add(new BatteryReading
            {
                Id = n == 1 ? $"pad:{hw}" : $"pad:{hw}#{n}",
                HardwareId = hw,
                Fallback = true,
                Name = FriendlyName(rc),
                Source = Name,
                Kind = DeviceKind.Controller,
                Level = level,
                Charging = report.Status switch
                {
                    Windows.System.Power.BatteryStatus.Charging => ChargingState.Charging,
                    Windows.System.Power.BatteryStatus.Discharging or Windows.System.Power.BatteryStatus.Idle => ChargingState.NotCharging,
                    _ => ChargingState.Unknown,
                },
            });
        }
        return Task.FromResult<IReadOnlyList<BatteryReading>>(readings);
    }

    static string FriendlyName(RawGameController rc) =>
        rc.HardwareVendorId == 0x045E && rc.DisplayName.Contains("Xbox", StringComparison.OrdinalIgnoreCase)
            ? "Mando Xbox"
            : rc.DisplayName;

    public void Dispose() { }
}
