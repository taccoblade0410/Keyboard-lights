# AMBIENT.

Standalone cinematic keyboard lighting for the ASUS TUF Gaming F15
`FX506LH_FX506LH`. This repository contains the first-stage C# keyboard probe.

## Test on the laptop

The probe runs locally on 64-bit Windows using the existing ASUS system
control driver. The bundled executable includes .NET. Turn on the keyboard
backlight and pause lighting control in Armoury Crate or G-Helper if either
is active. Keep your previous lighting preset available so you can reapply
it after the test.

Open PowerShell in the extracted probe folder and run:

```powershell
.\Ambient.KeyboardProbe.exe --check
.\Ambient.KeyboardProbe.exe --sequence C87842
```

`--check` prints the detected Windows version and ASUS model and attempts to
open the driver. The sequence sends red, green, blue and amber
(`#C87842`), waiting at least one second after each send. Only answer
`y` if the physical keyboard matches the requested color and stays steady.
`N`, Enter or Ctrl+C stops the sequence. Share the console output and note
any delayed changes, incorrect colors, flicker or reversion you see.

To try another static color, run:

```powershell
.\Ambient.KeyboardProbe.exe --set '#5368C5'
```

The last color may persist after exit. The probe has no verified readback
for the old color, so reapply your prior preset using your lighting controls.
If `--check` reports access denied, try it in an elevated PowerShell. If
Windows reports that `ATKACPI` is missing, check that the ASUS System
Control Interface driver for your exact model is installed.

## Driver findings

- G-Helper's TUF direct-color path uses `TUFKeyboardRGB` with a static effect
  and zero speed. It sends an ASUS `DEVS` request through the
  `ATKACPI` device using IOCTL `0x0022240C`.
  [G-Helper direct color path](https://github.com/seerge/g-helper/blob/f4b1435fecdee4b6bf4e9c0efa1d25944a8237b6/app/USB/Aura.cs#L853-L864)
- The primary RGB endpoint is `0x00100056` with a `0xB4` command. For a
  primary device-level rejection on initial detection, the legacy endpoint
  `0x0010005A` receives `0xB3` followed by `0xB4`. The probe reports
  both legacy results and uses the acknowledged path for the rest of the
  session. A failed Windows call or truncated response stops the probe.
  [G-Helper ACPI implementation](https://github.com/seerge/g-helper/blob/f4b1435fecdee4b6bf4e9c0efa1d25944a8237b6/app/AsusACPI.cs#L932-L962)
- Only static keyboard RGB packets are available in the probe. There is
  no continuous write loop. A driver acknowledgement records acceptance
  of the request. The operator confirms what the LEDs actually show.

## Verification status

| Check | Result |
| --- | --- |
| RGB packet layout, argument validation, model matching, response parsing | Covered by offline checks |
| FX506LH physical red, green, blue and custom color output | Pending the laptop test |
| Stable sustained update rate, recording overhead, and visible flicker | Unmeasured |

WPF development is gated on a successful physical test. A passing test
establishes static color compatibility for the tested laptop and driver.
Sustained update stability and recording overhead require their own
measurements on the laptop.

## Build the probe

Use the .NET 10 SDK. Build and run the offline checks:

```powershell
dotnet build src/Ambient.KeyboardProbe -c Release
dotnet run --project tests/Ambient.KeyboardProbe.Tests -c Release
```

Publish the self-contained Windows x64 executable:

```powershell
dotnet publish src/Ambient.KeyboardProbe -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false -o artifacts/keyboard-probe
```

Source license and upstream attribution are in [LICENSE](LICENSE) and
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
