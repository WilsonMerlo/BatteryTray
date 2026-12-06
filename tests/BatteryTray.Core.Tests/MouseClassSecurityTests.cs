using BatteryTray.Core.Hid;

namespace BatteryTray.Core.Tests;

public class MouseClassSecurityTests
{
    [Theory]
    [InlineData(@"\\?\hid#vid_1532&pid_00df&mi_00#8&2114899d&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}",
                @"HID\VID_1532&PID_00DF&MI_00\8&2114899D&0&0000")]
    [InlineData(@"\\?\hid#vid_1532&pid_00df&mi_01&col02#8&950fd58&0&0001#{4d1e55b2-f16f-11cf-88cb-001111000030}",
                @"HID\VID_1532&PID_00DF&MI_01&COL02\8&950FD58&0&0001")]
    public void Ruta_de_interfaz_a_instancia(string path, string expected) =>
        Assert.Equal(expected, MouseClassSecurity.InstanceIdFromPath(path));

    [Fact]
    public void Ruta_rara_no_rompe() => Assert.Null(MouseClassSecurity.InstanceIdFromPath("cualquier cosa"));
}
