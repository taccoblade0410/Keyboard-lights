using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Ambient.KeyboardProbe;

internal static class KeyboardModel
{
    [SupportedOSPlatform("windows")]
    public static (string? Manufacturer, string? Product) Read()
    {
        using RegistryKey? bios = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        return (bios?.GetValue("SystemManufacturer") as string, bios?.GetValue("SystemProductName") as string);
    }

    public static bool IsTargetLaptop(string? manufacturer, string? product)
    {
        if (manufacturer is null || product is null)
            return false;

        string maker = manufacturer.Trim();
        if (!maker.Equals("ASUSTeK COMPUTER INC.", StringComparison.OrdinalIgnoreCase)
            && !maker.Equals("ASUS", StringComparison.OrdinalIgnoreCase))
            return false;

        return product.Split(['_', ' ', '-'], StringSplitOptions.RemoveEmptyEntries)
            .Contains("FX506LH", StringComparer.OrdinalIgnoreCase);
    }
}
