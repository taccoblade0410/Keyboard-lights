# AMBIENT.

AMBIENT. is a local Windows desktop application for single-zone cinematic keyboard lighting on the ASUS TUF Gaming F15 `FX506LH_FX506LH`.

## Run on Windows

Download and extract [AMBIENT-win-x64.zip](https://raw.githubusercontent.com/taccoblade0410/Keyboard-lights/downloads/AMBIENT-win-x64.zip). Double-click **Ambient.exe** inside the extracted folder to open the desktop window. The app bundles .NET and targets 64-bit Windows 10 22H2 and Windows 11. It uses the existing ASUS System Control Interface driver.

Turn on the keyboard backlight and pause any lighting control in Armoury Crate or G-Helper. AMBIENT. reports known lighting processes as possible conflicts. If Windows returns access denied while opening the driver, use **Open as administrator** in the header. The app does not stop ASUS services or change system settings.

## Music Reactive

Play a song on the **default Windows playback device**, then click **Start music**. The status changes from waiting for music to reacting when AMBIENT. detects audio. It uses WASAPI loopback to hear system playback. If you switch playback devices while running, stop and restart the session.

Bass hits punch up the brightness and cycle the accent color. Midrange and treble change the color between hits. Quiet sections fade toward the base color. Start with **Intensity** at 100% and pick a base color for the palette. Older presets from the other modes remain in the settings file. The preset list shows music presets.

Expand the tray overflow if AMBIENT. is hidden. Double-click its icon to open the window. Default hotkeys are **Ctrl+Alt+F9** for start, **Ctrl+Alt+F10** for stop, and **Ctrl+Alt+F11** for emergency stop. Change them under **Global hotkeys**. The recording card contains the countdown, tray mode, and keyboard frequency. Named recording presets and the last setup are stored in `%LOCALAPPDATA%\AMBIENT\settings.json`.

On normal stop, AMBIENT. can restore its last acknowledged color prior to the take. The driver path has no verified readback for a pre-existing hardware effect, so the optional fallback field accepts a known restore color. Emergency stop cancels queued writes and leaves the last color active. A driver call already in progress can finish.

## Hardware and performance

The FX506LH operator confirmed the physical keyboard displayed steady red, green, blue and custom amber (`#C87842`). Each color used the primary endpoint `0x00100056` with command `0xB4` and reported result `1`. This verifies static color compatibility on that laptop with the test driver. The [keyboard probe ZIP](https://raw.githubusercontent.com/taccoblade0410/Keyboard-lights/downloads/AMBIENT-Keyboard-Probe-win-x64.zip) remains available for diagnostics.

The audio analyzer measures bass, midrange, and treble independently across the first two playback channels. It adapts to loud and quiet mixes, detects bass onsets, and holds a short pulse so the keyboard can show it at a bounded write rate.

New music setups default to **3 Hz** keyboard writes. Existing music presets keep their configured rate, and the available range is 1–4 Hz. Lower the rate if the keyboard flickers. Only the initial physical static-color test has been verified on the laptop. Sustained write stability and Windows audio capture still need a laptop test. **Last run** reports acknowledged writes, write timing, process CPU use, and working set.

AMBIENT. stores preferences locally. Capture and audio samples are processed in memory. It changes keyboard RGB through the scoped ASUS driver commands and does not access CPU, GPU, fan, firmware, or BIOS controls.

## Build and check

Use the .NET 10 SDK to build the WPF app and run the offline checks.

```powershell
dotnet build src/Ambient.Desktop -c Release
dotnet run --project tests/Ambient.KeyboardProbe.Tests -c Release
dotnet publish src/Ambient.Desktop -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o artifacts/ambient-win-x64
```

[GPL-3.0 license](LICENSE) · [Third-party notices](THIRD-PARTY-NOTICES.md)
