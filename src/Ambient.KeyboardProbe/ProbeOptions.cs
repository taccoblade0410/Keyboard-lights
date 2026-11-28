namespace Ambient.KeyboardProbe;

internal enum ProbeCommand
{
    Help,
    Check,
    Set,
    Sequence
}

internal readonly record struct ProbeOptions(ProbeCommand Command, Rgb Color = default)
{
    public static ProbeOptions Parse(string[] arguments) => arguments switch
    {
        [] or ["--help"] or ["-h"] => new(ProbeCommand.Help),
        ["--check"] => new(ProbeCommand.Check),
        ["--set", var hex] when Rgb.TryParse(hex, out Rgb color) => new(ProbeCommand.Set, color),
        ["--sequence", var hex] when Rgb.TryParse(hex, out Rgb color) => new(ProbeCommand.Sequence, color),
        _ => throw new ArgumentException("Use --check, --set RRGGBB, or --sequence RRGGBB.")
    };
}
