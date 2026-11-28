# AMBIENT.

AMBIENT. is a local Windows desktop application for single-zone cinematic keyboard lighting on the ASUS TUF Gaming F15 `FX506LH_FX506LH`.

## Run on Windows

Download and extract [AMBIENT-win-x64.zip](https://raw.githubusercontent.com/taccoblade0410/Keyboard-lights/downloads/AMBIENT-win-x64.zip). Double-click **Ambient.exe** inside the extracted folder to open the desktop window. The app bundles .NET and targets 64-bit Windows 10 22H2 and Windows 11. It uses the existing ASUS System Control Interface driver.

Turn on the keyboard backlight and pause any lighting control in Armoury Crate or G-Helper. AMBIENT. reports known lighting processes as possible conflicts. If Windows returns access denied while opening the driver, use **Open as administrator** in the header. The app does not stop ASUS services or change system settings.

| Mode | How to use it |
| --- | --- |
| **Manual Studio** | Choose a color with the picker or hex field, set brightness, and click **Apply to keyboard** to send one static color. Use **Start** for a take and **Play a color gradient** for multiple stops. |
| **Screen Sync** | Select an application window or drag out a region. Set brightness, saturation, smoothing half-life, threshold, and capture frequency. |
| **Director Mode** | Add timestamped keyframes with color, brightness, hold, and outgoing easing. Start from zero for each take or enable Repeat. |
| **Music Reactive** | Choose the base color and brightness. AMBIENT. responds to the energy and longer changes in the default Windows playback device. |

Expand the tray overflow if AMBIENT. is hidden. Double-click its icon to open the window. Default hotkeys are **Ctrl+Alt+F9** for start, **Ctrl+Alt+F10** for stop, and **Ctrl+Alt+F11** for emergency stop. Change them under **Global hotkeys**. The recording card contains the countdown, tray mode, and keyboard frequency. Named recording presets and the last setup are stored in `%LOCALAPPDATA%\AMBIENT\settings.json`.

On normal stop, AMBIENT. can restore its last acknowledged color prior to the take. The driver path has no verified readback for a pre-existing hardware effect, so the optional fallback field accepts a known restore color. Emergency stop cancels queued writes and leaves the last color active. A driver call already in progress can finish.

## Hardware and performance

The FX506LH operator confirmed the physical keyboard displayed steady red, green, blue and custom amber (`#C87842`). Each color used the primary endpoint `0x00100056` with command `0xB4` and reported result `1`. This verifies static color compatibility on that laptop with the test driver. The [keyboard probe ZIP](https://raw.githubusercontent.com/taccoblade0410/Keyboard-lights/downloads/AMBIENT-Keyboard-Probe-win-x64.zip) remains available for diagnostics.

Windows Graphics Capture samples application windows on a separate worker. Window pixels are downsampled on the GPU to a texture at most 112 pixels on its longer edge before CPU readback. Desktop regions are downsampled to a reusable buffer with GDI. Color selection weights the strongest neighborhood of chromatic pixels, rejects dark and neutral areas, and uses OKLab for smoothing and interpolation. Window capture requires an available Direct3D adapter. Protected content may yield no usable color. Region capture follows what is visible in the selected area, including overlapping windows.

Sustained write stability and recording overhead on the laptop are pending. AMBIENT. starts at **1 Hz** keyboard writes and **5 Hz** capture polls. The 2–4 Hz keyboard settings are experimental. **Last run** shows acknowledged writes, capture polls, mean and maximum write time, mean capture-poll time, process CPU use as a fraction of one core, and end-of-run working set. These do not measure GPU load or visible flicker. Test at the default rate before raising it. USB keyboards and other ASUS chassis are outside this build's hardware scope.

AMBIENT. stores preferences locally. Capture and audio samples are processed in memory. It changes keyboard RGB through the scoped ASUS driver commands and does not access CPU, GPU, fan, firmware, or BIOS controls.

## Build and check

Use the .NET 10 SDK to build the WPF app and run the offline checks.

```powershell
dotnet build src/Ambient.Desktop -c Release
dotnet run --project tests/Ambient.KeyboardProbe.Tests -c Release
dotnet publish src/Ambient.Desktop -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o artifacts/ambient-win-x64
```

[GPL-3.0 license](LICENSE) · [Third-party notices](THIRD-PARTY-NOTICES.md)
