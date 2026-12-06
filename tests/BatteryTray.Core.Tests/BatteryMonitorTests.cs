using BatteryTray.Core.Config;

namespace BatteryTray.Core.Tests;

public class BatteryMonitorTests : IDisposable
{
    sealed class FakeProvider(string name) : IBatteryProvider
    {
        public List<BatteryReading> Next { get; set; } = [];
        public string Name => name;
        public Task<IReadOnlyList<BatteryReading>> QueryAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<BatteryReading>>(Next.ToList());
        public void Dispose() { }
    }

    readonly string _dir = Path.Combine(Path.GetTempPath(), "bt-tests-" + Guid.NewGuid().ToString("N"));
    string StatePath => Path.Combine(_dir, "devices.json");

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    static BatteryReading Reading(string id, string source, int? level, string? hw = null, bool fallback = false) => new()
    {
        Id = id,
        Name = id,
        Source = source,
        Level = level,
        HardwareId = hw,
        Fallback = fallback,
    };

    [Fact]
    public async Task El_mando_de_Windows_no_duplica_al_que_ve_un_proveedor_propio()
    {
        var flydigi = new FakeProvider("Flydigi") { Next = [Reading("flydigi:2401", "Flydigi", 80, "37D7:2401")] };
        var pads = new FakeProvider("Mandos") { Next = [Reading("pad:37D7:2401", "Mandos", 100, "37D7:2401", fallback: true)] };
        using var monitor = new BatteryMonitor([flydigi, pads], new AppConfig());

        await monitor.PollAsync();

        var d = Assert.Single(monitor.Devices);
        Assert.Equal("flydigi:2401", d.Id);
    }

    [Fact]
    public async Task El_mando_de_Windows_se_muestra_si_no_hay_proveedor_propio()
    {
        var pads = new FakeProvider("Mandos") { Next = [Reading("pad:045E:0B13", "Mandos", 70, "045E:0B13", fallback: true)] };
        using var monitor = new BatteryMonitor([pads], new AppConfig());

        await monitor.PollAsync();

        Assert.Equal("pad:045E:0B13", Assert.Single(monitor.Devices).Id);
    }

    [Fact]
    public async Task Las_lecturas_sobreviven_al_reinicio_como_desconectadas()
    {
        var razer = new FakeProvider("Razer") { Next = [Reading("razer:mouse", "Razer", 55, "1532:00DF")] };
        using (var first = new BatteryMonitor([razer], new AppConfig(), StatePath))
            await first.PollAsync();

        // Reinicio: el receptor todavía no aparece.
        var empty = new FakeProvider("Razer");
        using var second = new BatteryMonitor([empty], new AppConfig(), StatePath);
        var d = Assert.Single(second.Devices);
        Assert.False(d.Connected);
        Assert.Equal(55, d.Level);

        await second.PollAsync();
        d = Assert.Single(second.Devices);
        Assert.False(d.Connected);
        Assert.Equal(55, d.Level);

        // Vuelve sin nivel (p. ej. Windows bloquea la lectura): se conserva el último.
        empty.Next = [Reading("razer:mouse", "Razer", null, "1532:00DF") with { Note = "bloqueado" }];
        await second.PollAsync();
        d = Assert.Single(second.Devices);
        Assert.True(d.Connected);
        Assert.Equal(55, d.Level);
        Assert.Equal("bloqueado", d.Note);
    }

    [Fact]
    public async Task Los_ocultos_no_se_muestran_ni_se_guardan()
    {
        var config = new AppConfig { HiddenDevices = ["razer:mouse"] };
        var razer = new FakeProvider("Razer") { Next = [Reading("razer:mouse", "Razer", 55), Reading("razer:headset", "Razer", 40)] };
        using (var monitor = new BatteryMonitor([razer], config, StatePath))
        {
            await monitor.PollAsync();
            Assert.Equal("razer:headset", Assert.Single(monitor.Devices).Id);
        }
        Assert.DoesNotContain("razer:mouse", File.ReadAllText(StatePath));
    }

    [Fact]
    public void Lecturas_de_un_proveedor_que_ya_no_existe_no_se_cargan()
    {
        Directory.CreateDirectory(_dir);
        DeviceStateStore.Save(StatePath, [Reading("x:1", "Viejo", 10)]);
        using var monitor = new BatteryMonitor([new FakeProvider("Razer")], new AppConfig(), StatePath);
        Assert.Empty(monitor.Devices);
    }

    [Fact]
    public void Migra_los_ids_viejos_de_mandos()
    {
        var config = new AppConfig
        {
            HiddenDevices = ["pad:37D7:2401:{wgi/nrid/i\\XC-_U74i-@AWXV24-ghcE-d31h_RofcnN-G}\u0000", "keychron:0000"],
            Aliases = { ["pad:045e:0b13:{wgi/nrid/abc}"] = "Mi Xbox" },
            TrayDevice = "pad:37D7:2401:{otro}",
        };

        Assert.True(ConfigStore.Migrate(config));
        Assert.Equal(["pad:37D7:2401", "keychron:0000"], config.HiddenDevices);
        Assert.Equal("Mi Xbox", config.Aliases["pad:045E:0B13"]);
        Assert.Equal("pad:37D7:2401", config.TrayDevice);
        Assert.False(ConfigStore.Migrate(config));
    }
}
