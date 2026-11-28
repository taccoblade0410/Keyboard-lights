using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ambient.Desktop;

internal enum LightingMode { Manual, Screen, Director, Music }
internal enum CaptureKind { Window, Region }

internal readonly record struct ScreenRegion(int X, int Y, int Width, int Height)
{
    public bool Valid => Width is >= 12 and <= 32768 && Height is >= 12 and <= 32768;
    public override string ToString() => $"{Width} × {Height} at {X}, {Y}";
}

internal sealed class Keyframe
{
    public double Time { get; set; }
    public string Hex { get; set; } = "#C87842";
    public double Brightness { get; set; } = 80;
    public double Hold { get; set; }
    public Easing Easing { get; set; } = Easing.Smooth;
    public static Easing[] EasingOptions { get; } = Enum.GetValues<Easing>();

    public LightingKeyframe Validate()
    {
        if (!Rgb.TryParse(Hex, out Rgb rgb))
            throw new ArgumentException($"Enter a six-digit hex color for the keyframe at {Time:g}s.");
        return new LightingKeyframe(Time, rgb, Brightness / 100, Hold, Easing);
    }
}

internal sealed class Preset
{
    public LightingMode Mode { get; set; } = LightingMode.Music;
    public string Hex { get; set; } = "#C87842";
    public double Brightness { get; set; } = 75;
    public double Saturation { get; set; } = 110;
    public double Smoothing { get; set; } = 1.2;
    public double Threshold { get; set; } = .045;
    public bool Gradient { get; set; }
    public bool Repeat { get; set; }
    public int Countdown { get; set; }
    public bool TrayOnStart { get; set; }
    public bool Restore { get; set; } = true;
    public string RestoreHex { get; set; } = "";
    public int HardwareHz { get; set; } = 3;
    public double Intensity { get; set; } = 100;
    public bool MultiColor { get; set; }
    public int SampleHz { get; set; } = 5;
    public CaptureKind CaptureKind { get; set; }
    public ScreenRegion? Region { get; set; }
    public string? WindowTitle { get; set; }
    public List<Keyframe> GradientFrames { get; set; } =
    [
        new() { Time = 0, Hex = "#BE744E" },
        new() { Time = 6, Hex = "#4E719A" },
        new() { Time = 12, Hex = "#BE744E" }
    ];
    public List<Keyframe> DirectorFrames { get; set; } =
    [
        new() { Time = 0, Hex = "#C87842", Hold = 1 },
        new() { Time = 4, Hex = "#507AA6", Hold = 1 },
        new() { Time = 8, Hex = "#8D648C", Hold = 2 }
    ];
}

internal sealed class Settings
{
    public Preset Last { get; set; } = new();
    public Dictionary<string, Preset> Presets { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public string StartKey { get; set; } = "Ctrl+Alt+F9";
    public string StopKey { get; set; } = "Ctrl+Alt+F10";
    public string EmergencyKey { get; set; } = "Ctrl+Alt+F11";
}

internal static class SettingsStore
{
    private static readonly string DirectoryPath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AMBIENT");
    private static readonly string FilePath = Path.Combine(DirectoryPath, "settings.json");
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static Settings Load()
    {
        if (!File.Exists(FilePath))
            return new Settings();
        Settings settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), Options) ?? new Settings();
        settings.Last ??= new Preset();
        settings.Presets = new Dictionary<string, Preset>(
            settings.Presets?.Where(entry => entry.Value != null) ?? [], StringComparer.OrdinalIgnoreCase);
        return settings;
    }

    public static void Save(Settings settings)
    {
        Directory.CreateDirectory(DirectoryPath);
        string temp = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, Options));
            File.Move(temp, FilePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }

    public static Preset Copy(Preset preset) =>
        JsonSerializer.Deserialize<Preset>(JsonSerializer.Serialize(preset, Options), Options)!;
}
