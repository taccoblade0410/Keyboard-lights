using Ambient.KeyboardProbe;

var warmColor = new Rgb(0xC8, 0x78, 0x42);
Require(ProbeOptions.Parse(["--sequence", "#c87842"]) == new ProbeOptions(ProbeCommand.Sequence, warmColor),
    "The sequence command must correctly parse a custom RGB color.");
Require(ProbeOptions.Parse(["--set", "00FF00"]).Color == new Rgb(0, 255, 0),
    "Hex without a hash must parse.");
Require(!Rgb.TryParse("##123456", out _) && !Rgb.TryParse("12345678", out _) && !Rgb.TryParse("GG1234", out _),
    "Malformed, alpha-channel, and non-hex colors must be rejected.");

const string Asus = "ASUSTeK COMPUTER INC.";
Require(ProbeOptions.IsTargetLaptop(Asus, "FX506LH_FX506LH"), "The reported laptop model must match.");
Require(ProbeOptions.IsTargetLaptop(Asus, "ASUS TUF Gaming F15 FX506LH_FX506LH"), "The full product name must match.");
Require(!ProbeOptions.IsTargetLaptop(Asus, "FX506LHB_FX506LHB"), "A neighboring ASUS variant must be rejected.");
Require(!ProbeOptions.IsTargetLaptop("Another vendor", "FX506LH"), "A different manufacturer must be rejected.");
Require(!ProbeOptions.IsTargetLaptop(Asus, null), "An absent product name must be rejected.");

ExpectPacket(KeyboardWrite.Primary, new Rgb(255, 0, 0), "444556530A00000056001000B400FF000000");
ExpectPacket(KeyboardWrite.Primary, new Rgb(0, 255, 0), "444556530A00000056001000B40000FF0000");
ExpectPacket(KeyboardWrite.Primary, new Rgb(0, 0, 255), "444556530A00000056001000B4000000FF00");
ExpectPacket(KeyboardWrite.Primary, warmColor, "444556530A00000056001000B400C8784200");
ExpectPacket(KeyboardWrite.LegacyStage, warmColor, "444556530A0000005A001000B300C8784200");
ExpectPacket(KeyboardWrite.LegacyApply, warmColor, "444556530A0000005A001000B400C8784200");
Require(AsusKeyboardProtocol.ReadResult([0xFF, 0xFF, 0xFF, 0xFF]) == -1, "Raw status must decode as little endian.");

try
{
    AsusKeyboardProtocol.ReadResult([0x01, 0x00, 0x00]);
    throw new InvalidOperationException("A truncated status must fail.");
}
catch (IOException)
{
    Console.WriteLine("Packet, status, CLI, and model checks passed. No driver was opened.");
}

static void ExpectPacket(KeyboardWrite write, Rgb color, string expected)
{
    string actual = Convert.ToHexString(AsusKeyboardProtocol.BuildStaticColorPacket(write, color));
    Require(actual == expected, $"Wrong {write} packet for {color}. Expected {expected}, got {actual}.");
}

static void Require(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}
