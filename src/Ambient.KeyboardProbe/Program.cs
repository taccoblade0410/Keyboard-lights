using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security;
using Ambient.KeyboardProbe;
using Microsoft.Win32;

try
{
    ProbeOptions options = ProbeOptions.Parse(args);
    if (options.Command == ProbeCommand.Help)
    {
        Console.WriteLine("""
            AMBIENT. Keyboard Probe

              --check              Check the laptop model and open the ASUS driver.
              --set RRGGBB         Send a single static color.
              --sequence RRGGBB    Test red, green, blue, and a custom color interactively.

            Hex accepts RRGGBB or #RRGGBB. Only the ASUS FX506LH is supported by this probe.
            """);
        return 0;
    }

    if (!OperatingSystem.IsWindows())
    {
        Console.Error.WriteLine("Windows on the ASUS FX506LH is required. No hardware command was sent.");
        return 3;
    }

    if (options.Command == ProbeCommand.Sequence && Console.IsInputRedirected)
    {
        Console.Error.WriteLine("Run the sequence in an interactive console so you can confirm each color.");
        return 2;
    }

    return RunOnWindows(options);
}
catch (ArgumentException error)
{
    Console.Error.WriteLine(error.Message);
    return 2;
}
catch (Win32Exception error)
{
    Console.Error.WriteLine($"Probe stopped (Win32 error {error.NativeErrorCode}). {error.Message}");
    return 4;
}
catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
{
    Console.Error.WriteLine($"Probe stopped. {error.Message}");
    return 4;
}

[SupportedOSPlatform("windows")]
static int RunOnWindows(ProbeOptions options)
{
    Console.WriteLine($"AMBIENT. Keyboard Probe {typeof(ProbeOptions).Assembly.GetName().Version} | {DateTimeOffset.UtcNow:O}");
    Console.WriteLine($"Windows {Environment.OSVersion.Version}");
    using RegistryKey? bios = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
    string? manufacturer = bios?.GetValue("SystemManufacturer") as string;
    string? product = bios?.GetValue("SystemProductName") as string;
    Console.WriteLine($"System manufacturer | {manufacturer ?? "(unavailable)"}");
    Console.WriteLine($"System product      | {product ?? "(unavailable)"}");

    if (!ProbeOptions.IsTargetLaptop(manufacturer, product))
    {
        Console.Error.WriteLine("The detected machine is outside the FX506LH test scope. No hardware command was sent.");
        return 3;
    }

    using var mutex = new Mutex(false, @"Global\Ambient.FX506LH.KeyboardProbe");
    try
    {
        if (!mutex.WaitOne(0))
        {
            Console.Error.WriteLine("Another AMBIENT. keyboard probe already holds the driver session.");
            return 4;
        }
    }
    catch (AbandonedMutexException)
    {
        Console.WriteLine("The previous probe ended without closing its session.");
    }

    try
    {
        using AsusKeyboard keyboard = AsusKeyboard.Open();
        Console.WriteLine(@"Opened \\.\ATKACPI.");
        if (options.Command == ProbeCommand.Check)
        {
            Console.WriteLine("No lighting command was sent. RGB support remains unverified.");
            return 0;
        }

        if (options.Command == ProbeCommand.Set)
        {
            SendColor(keyboard, options.Color);
            return 0;
        }

        return RunSequence(keyboard, options.Color);
    }
    finally
    {
        mutex.ReleaseMutex();
    }
}

static int RunSequence(AsusKeyboard keyboard, Rgb custom)
{
    Console.WriteLine("Enable your keyboard backlight and pause other software that controls its lighting.");
    Console.WriteLine("The last color may remain active. Keep your previous lighting preset available to reapply.");
    if (!Confirm("Begin the four-color visual test?"))
    {
        Console.WriteLine("Sequence canceled before sending a color.");
        return 5;
    }

    (string Name, Rgb Color)[] colors =
    [
        ("red", new(255, 0, 0)),
        ("green", new(0, 255, 0)),
        ("blue", new(0, 0, 255)),
        ("custom", custom)
    ];

    foreach (var (name, color) in colors)
    {
        SendColor(keyboard, color);
        Thread.Sleep(TimeSpan.FromSeconds(1));

        if (!Confirm($"Did the physical keyboard match {name} ({color}) and stay steady?"))
        {
            Console.WriteLine($"Operator did not confirm {name} {color}. Sequence stopped.");
            return 5;
        }

        Console.WriteLine($"Operator confirmed {name} {color}.");
    }

    Console.WriteLine("Operator confirmed all four colors on the physical keyboard.");
    return 0;
}

static void SendColor(AsusKeyboard keyboard, Rgb color)
{
    Console.WriteLine($"Sending {color}.");
    long started = Stopwatch.GetTimestamp();
    keyboard.SetStaticColor(color);
    Console.WriteLine(FormattableString.Invariant(
        $"Driver acknowledged {color} in {Stopwatch.GetElapsedTime(started).TotalMilliseconds:F2} ms (including console logging)."));
    Console.WriteLine("The physical color requires visual confirmation.");
}

static bool Confirm(string question)
{
    Console.Write($"{question} [y/N] ");
    string? answer = Console.ReadLine()?.Trim();
    return string.Equals(answer, "y", StringComparison.OrdinalIgnoreCase)
        || string.Equals(answer, "yes", StringComparison.OrdinalIgnoreCase);
}
