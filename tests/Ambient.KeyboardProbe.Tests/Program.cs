using Ambient.KeyboardProbe;
using Ambient.Lighting;

var warmColor = new Rgb(0xC8, 0x78, 0x42);
Require(ProbeOptions.Parse(["--sequence", "#c87842"]) == new ProbeOptions(ProbeCommand.Sequence, warmColor),
    "The sequence command must correctly parse a custom RGB color.");
Require(ProbeOptions.Parse(["--set", "00FF00"]).Color == new Rgb(0, 255, 0),
    "Hex without a hash must parse.");
Require(!Rgb.TryParse("##123456", out _) && !Rgb.TryParse("12345678", out _) && !Rgb.TryParse("GG1234", out _),
    "Malformed, alpha-channel, and non-hex colors must be rejected.");

const string Asus = "ASUSTeK COMPUTER INC.";
Require(KeyboardModel.IsTargetLaptop(Asus, "FX506LH_FX506LH"), "The reported laptop model must match.");
Require(KeyboardModel.IsTargetLaptop(Asus, "ASUS TUF Gaming F15 FX506LH_FX506LH"), "The full product name must match.");
Require(!KeyboardModel.IsTargetLaptop(Asus, "FX506LHB_FX506LHB"), "A neighboring ASUS variant must be rejected.");
Require(!KeyboardModel.IsTargetLaptop("Another vendor", "FX506LH"), "A different manufacturer must be rejected.");
Require(!KeyboardModel.IsTargetLaptop(Asus, null), "An absent product name must be rejected.");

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

var red = new Rgb(255, 0, 0);
var blue = new Rgb(0, 0, 255);
Require(Lab.FromRgb(warmColor).ToRgb() == warmColor, "Color must round-trip through OKLab.");
var frames = new[]
{
    new LightingKeyframe(0, red, 1, 1, Easing.Smooth),
    new LightingKeyframe(3, blue, 1, 2, Easing.Linear)
};
var timeline = new Timeline(frames, false);
Require(timeline.Duration == 5 && timeline.ColorAt(.9) == red && timeline.ColorAt(3) == blue
    && timeline.ColorAt(5) == blue, "Timeline must preserve the first and last frames and hold durations.");
Require(timeline.ColorAt(2) == Lab.Mix(Lab.FromRgb(red), Lab.FromRgb(blue), .5).ToRgb(),
    "Timeline must interpolate perceptually after the hold.");
Require(new Timeline(frames, true).ColorAt(5.5) == red, "Repeat must restart from the same scene.");
var smoother = new ColorSmoother(1, .05);
Lab redLab = Lab.FromRgb(red), blueLab = Lab.FromRgb(blue);
smoother.Accept(redLab);
Require(smoother.Step(.1) == redLab, "The first usable color seeds the smoother.");
smoother.Accept(Lab.Mix(redLab, blueLab, .01));
Require(smoother.Step(1) == redLab, "Small changes below the threshold must be ignored.");
smoother.Accept(blueLab);
Require(smoother.Step(1) == Lab.Mix(redLab, blueLab, .5), "The half-life must apply in OKLab.");

byte[] scene = new byte[100 * 4];
Require(DominantColor.Extract(scene, 10, 10, 40) == null, "Dark frames must be ignored.");
for (int offset = 0; offset < 70 * 4; offset += 4)
    scene[offset] = scene[offset + 1] = scene[offset + 2] = 255;
for (int offset = 70 * 4; offset < 95 * 4; offset += 4)
    scene[offset + 2] = 255;
for (int offset = 95 * 4; offset < scene.Length; offset += 4)
    scene[offset] = 255;
Require(DominantColor.Extract(scene, 10, 10, 40)?.ToRgb() == red,
    "White text and darker surroundings must not overpower the largest colored area.");
Console.WriteLine("Timeline, interpolation, threshold, and dominant color checks passed.");

static double BassLevel(int frequency)
{
    const int rate = 48000;
    var analyzer = new BassAnalyzer(rate, 2);
    for (int sample = 0; sample < rate / 5; sample++)
    {
        double value = .85 * Math.Sin(Math.Tau * frequency * sample / rate);
        analyzer.Add(value, 0);
        analyzer.Add(-value, 1);
    }
    return analyzer.Take();
}

double bass = BassLevel(70);
Require(bass > .4, "Bass must register even with opposite stereo phases.");
Require(BassLevel(440) == 0 && BassLevel(850) == 0 && BassLevel(6200) == 0,
    "Loud midrange and treble tones must stay below the bass gate.");
var dynamics = new BassDynamics();
var hit = dynamics.Step(bass, .04, 1);
Require(hit.Hit == 1 && hit.Pulse == 1, "A bass onset should start an immediate pulse.");
for (int i = 0; i < 25; i++)
    hit = dynamics.Step(bass, .04, 1);
Require(hit.Hit == 1 && hit.Pulse < .1, "A constant tone must not retrigger.");
for (int i = 0; i < 30; i++)
    hit = dynamics.Step(0, .04, 1);
Require(hit.Level < .01 && hit.Hit == 1, "Silence must fade the audio response.");
hit = dynamics.Step(bass, .04, 1);
Require(hit.Hit == 2 && BassDynamics.PaletteIndex(hit.Hit, 1) == 0
    && BassDynamics.PaletteIndex(hit.Hit, 4) == 1 && BassDynamics.PaletteIndex(5, 4) == 0,
    "A new bass hit must cycle the multicolor palette and keep the single color fixed.");
Console.WriteLine("Bass filtering, stereo phase, onset, silence, and palette checks passed.");
