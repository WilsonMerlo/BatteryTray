using HidSharp;

namespace BatteryTray.Core.Providers.Flydigi;

/// <summary>
/// Mandos Flydigi con el protocolo "V2" (Vader 5 Pro, Apex 5/6), por cable o por su receptor 2.4 GHz.
/// Implementado a partir del driver de SDL, todavía sin probar con el mando real.
///
/// Si el receptor está en modo Xbox 360 (XInput) no expone la interfaz de Flydigi: en ese caso
/// el mando solo puede aparecer por el proveedor de mandos de Windows.
/// </summary>
public sealed class FlydigiHidProvider : IBatteryProvider
{
    static readonly TimeSpan ResponseTimeout = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// Docks/receptores (Flydigi Dock 2 Pro "CD2"): no contestan GET_INFO. Cuando el mando está
    /// conectado, el dock expone además el propio mando (p. ej. 0x2401), que es al que se le pregunta.
    /// </summary>
    static readonly Dictionary<int, int> ReceiverPids = new()
    {
        [0x6001] = 0x2401,   // Dock 2 Pro → Vader 5 Pro
    };

    readonly Dictionary<string, BatteryReading> _seen = [];

    public string Name => "Flydigi (HID)";

    public Task<IReadOnlyList<BatteryReading>> QueryAsync(CancellationToken ct) => Task.Run(() => Query(ct), ct);

    IReadOnlyList<BatteryReading> Query(CancellationToken ct)
    {
        var readings = new Dictionary<string, BatteryReading>();
        var all = DeviceList.Local.GetHidDevices(FlydigiProtocol.VendorId).ToList();
        foreach (var dev in all
                     .Where(d => !ReceiverPids.ContainsKey(d.ProductID))
                     .Where(IsCommandInterface))
        {
            ct.ThrowIfCancellationRequested();
            var reading = QueryDevice(dev);
            if (reading is null) continue;
            readings[reading.Id] = reading;
            _seen[reading.Id] = reading;
        }

        // Dock enchufado sin mando: el mando se apaga solo y el dock deja de exponerlo.
        foreach (var padPid in all.Select(d => d.ProductID).Where(ReceiverPids.ContainsKey).Select(p => ReceiverPids[p]).Distinct())
        {
            var id = $"flydigi:{padPid:X4}";
            if (readings.ContainsKey(id) || _seen.ContainsKey(id)) continue;
            readings[id] = new BatteryReading
            {
                Id = id,
                Name = FlydigiProtocol.Find(padPid).Name,
                Source = Name,
                Kind = DeviceKind.Controller,
                HardwareId = BatteryReading.Hw(FlydigiProtocol.VendorId, padPid),
                Connected = false,
                Note = "Mando apagado (el dock está enchufado)",
            };
        }

        // Respondía y ahora no: mando apagado o fuera del alcance del receptor.
        foreach (var (id, last) in _seen)
            if (!readings.ContainsKey(id))
                readings[id] = last with { Connected = false, Level = null, Note = "Sin respuesta (¿mando apagado?)" };

        return readings.Values.ToList();
    }

    BatteryReading? QueryDevice(HidDevice dev)
    {
        var model = FlydigiProtocol.Find(dev.ProductID);
        HidStream? stream = null;
        try
        {
            if (!dev.TryOpen(out stream)) return null;
            var outputLength = dev.GetMaxOutputReportLength();
            if (outputLength <= 0) return null;

            // Como en SDL, se reintenta: el primer pedido a veces se pierde.
            for (var attempt = 0; attempt < 2; attempt++)
            {
                stream.Write(FlydigiProtocol.InfoRequest(model, outputLength));
                var info = ReadInfo(stream, dev, model);
                if (info is null) continue;

                Log.Debug($"Flydigi {model.Name} (0x{dev.ProductID:X4}): batería 0x{info.RawBattery:X2} = {info.Percent}% {info.Charging}");
                return new BatteryReading
                {
                    Id = $"flydigi:{dev.ProductID:X4}",
                    HardwareId = BatteryReading.Hw(FlydigiProtocol.VendorId, dev.ProductID),
                    Name = model.Name,
                    Source = Name,
                    Kind = DeviceKind.Controller,
                    Level = info.Percent,
                    Charging = info.Charging,
                    Note = model.Scale >= 20 ? "Informa la batería de a escalones de 20 %" : null,
                };
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or TimeoutException)
        {
            Log.Debug($"Flydigi: error con 0x{dev.ProductID:X4}: {ex.Message}");
        }
        finally
        {
            stream?.Dispose();
        }
        return null;
    }

    static FlydigiInfo? ReadInfo(HidStream stream, HidDevice dev, FlydigiProtocol.Model model)
    {
        var buffer = new byte[Math.Max(dev.GetMaxInputReportLength(), 64)];
        var deadline = DateTime.UtcNow + ResponseTimeout;
        while (DateTime.UtcNow < deadline)
        {
            stream.ReadTimeout = Math.Max(1, (int)(deadline - DateTime.UtcNow).TotalMilliseconds);
            int n;
            try { n = stream.Read(buffer, 0, buffer.Length); }
            catch (TimeoutException) { break; }
            // El mando manda también reports de estado (0xEF): se ignoran hasta la respuesta.
            var info = FlydigiProtocol.ParseInfo(buffer.AsSpan(0, n), model);
            if (info is not null) return info;
        }
        return null;
    }

    /// <summary>La interfaz de comandos de Flydigi usa la página de uso de fabricante 0xFFA0.</summary>
    static bool IsCommandInterface(HidDevice dev)
    {
        try
        {
            return dev.GetReportDescriptor().DeviceItems
                .SelectMany(i => i.Usages.GetAllValues())
                .Any(u => (u >> 16) == FlydigiProtocol.VendorUsagePage);
        }
        catch
        {
            return false;
        }
    }

    public void Dispose() { }
}
