using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Ambient.Desktop;

public partial class MainWindow : Window
{
    private Settings settings = new();
    private ObservableCollection<Keyframe> gradientFrames = [];
    private ObservableCollection<Keyframe> directorFrames = [];
    private LightingMode mode;
    private ScreenRegion? region;
    private Rgb selectedColor = new(200, 120, 66);
    private AsusKeyboard? keyboard;
    private Playback? playback;
    private Mutex? keyboardLock;
    private Hotkeys? hotkeys;
    private Forms.NotifyIcon? tray;
    private Forms.ToolStripItem? trayStart;
    private Forms.ToolStripItem? trayStop;
    private Forms.ToolStripItem? trayEmergency;
    private CancellationTokenSource? sessionCancellation;
    private Task<string>? session;
    private int emergencyRequested;
    private bool initialized;
    private bool applying;
    private bool exiting;
    private bool closed;
    private bool hardwareFailed;
    private bool accessDenied;

    public MainWindow()
    {
        InitializeComponent();
        EasingColumn.ItemsSource = Keyframe.EasingOptions;
        Frames.CellEditEnding += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Background, ShowTarget);
        try { settings = SettingsStore.Load(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            SetStatus($"Could not read local settings. {error.Message}", error: true);
        }
        initialized = true;
        StartKey.Text = settings.StartKey;
        StopKey.Text = settings.StopKey;
        EmergencyKey.Text = settings.EmergencyKey;
        if (settings.Last.Mode != LightingMode.Music)
        {
            settings.Last.Mode = LightingMode.Music;
            settings.Last.HardwareHz = 3;
        }
        ApplyPreset(settings.Last);
        RefreshPresets();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var handle = new WindowInteropHelper(this).Handle;
        int dark = 1;
        if (DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int)) != 0)
            DwmSetWindowAttribute(handle, 19, ref dark, sizeof(int));
        hotkeys = new Hotkeys(HwndSource.FromHwnd(handle)!, TriggerHotkey);
        CreateTray();
        OpenKeyboard();
        RegisterShortcuts(save: false);
        UpdateLightingNotice();
    }

    private void OpenKeyboard()
    {
        ReleaseKeyboard();
        hardwareFailed = accessDenied = false;
        try
        {
            var model = KeyboardModel.Read();
            if (!KeyboardModel.IsTargetLaptop(model.Manufacturer, model.Product))
                throw new InvalidOperationException("Hardware output requires the ASUS FX506LH.");

            var mutex = new Mutex(false, AsusKeyboard.SessionMutex);
            try
            {
                bool owned;
                try { owned = mutex.WaitOne(0); }
                catch (AbandonedMutexException) { owned = true; }
                if (!owned)
                    throw new InvalidOperationException("Close the keyboard probe or another AMBIENT. window and reopen this app.");
                keyboardLock = mutex;
            }
            catch
            {
                mutex.Dispose();
                throw;
            }

            keyboard = AsusKeyboard.Open();
            playback = new Playback(keyboard);
            HardwareStatus.Text = "ASUS driver connected";
            HardwareDot.Fill = (Brush)FindResource("Accent");
            SetStatus("Ready");
        }
        catch (Exception error)
        {
            ReportKeyboardFailure(error);
        }
        UpdateActions();
    }

    private void ReportKeyboardFailure(Exception error)
    {
        ReleaseKeyboard();
        hardwareFailed = true;
        var cause = error.GetBaseException();
        accessDenied = cause is Win32Exception { NativeErrorCode: 5 } or UnauthorizedAccessException;
        HardwareStatus.Text = accessDenied ? "Driver access denied" : "Keyboard unavailable";
        HardwareDot.Fill = (Brush)FindResource("Error");
        SetStatus(cause is Win32Exception native
            ? $"Windows error {native.NativeErrorCode}. {native.Message}" : cause.Message, error: true);
    }

    private void ReconnectKeyboard(object sender, RoutedEventArgs e)
    {
        if (session != null)
            return;
        if (!accessDenied)
        {
            OpenKeyboard();
            return;
        }

        try
        {
            string executable = Environment.ProcessPath
                ?? throw new InvalidOperationException("Could not find Ambient.exe.");
            using Process? next = Process.Start(new ProcessStartInfo(executable)
            {
                UseShellExecute = true,
                Verb = "runas"
            });
            if (next is null)
                throw new InvalidOperationException("Windows did not open an elevated AMBIENT. process.");
            Close();
        }
        catch (Exception error)
        {
            SetStatus(error.Message, error: true);
        }
    }

    private void ReleaseKeyboard()
    {
        playback = null;
        keyboard?.Dispose();
        keyboard = null;
        if (keyboardLock != null)
        {
            keyboardLock.ReleaseMutex();
            keyboardLock.Dispose();
            keyboardLock = null;
        }
    }

    private void ApplyPreset(Preset preset)
    {
        applying = true;
        try
        {
            mode = Enum.IsDefined(preset.Mode) ? preset.Mode : LightingMode.Manual;
            (mode switch
            {
                LightingMode.Screen => ScreenMode,
                LightingMode.Director => DirectorMode,
                LightingMode.Music => MusicMode,
                _ => ManualMode
            }).IsChecked = true;

            HexColor.Text = preset.Hex ?? "#C87842";
            Brightness.Value = preset.Brightness;
            Intensity.Value = preset.Intensity;
            BassColorMode.SelectedIndex = preset.MultiColor ? 1 : 0;
            Saturation.Value = preset.Saturation;
            Smoothing.Value = preset.Smoothing;
            Threshold.Value = preset.Threshold;
            GradientEnabled.IsChecked = preset.Gradient;
            RepeatSequence.IsChecked = preset.Repeat;
            Countdown.Text = preset.Countdown.ToString(CultureInfo.InvariantCulture);
            HideOnStart.IsChecked = preset.TrayOnStart;
            RestoreOnStop.IsChecked = preset.Restore;
            RestoreColor.Text = preset.RestoreHex ?? "";
            HardwareRate.Value = preset.HardwareHz;
            SampleRate.Value = preset.SampleHz;
            CaptureSource.SelectedIndex = preset.CaptureKind == CaptureKind.Region ? 1 : 0;
            region = preset.Region;
            RegionLabel.Text = region?.ToString() ?? "No region selected";
            gradientFrames = new ObservableCollection<Keyframe>(preset.GradientFrames?.OfType<Keyframe>() ?? []);
            directorFrames = new ObservableCollection<Keyframe>(preset.DirectorFrames?.OfType<Keyframe>() ?? []);
            if (mode == LightingMode.Screen || preset.WindowTitle != null)
                UpdateWindowList(preset.WindowTitle);
        }
        finally { applying = false; }

        UpdateMode();
        UpdateColor();
    }

    private void OnModeChanged(object sender, RoutedEventArgs e)
    {
        if (!initialized || applying)
            return;
        mode = Enum.Parse<LightingMode>((string)((RadioButton)sender).Tag);
        if (mode == LightingMode.Screen)
            UpdateWindowList((CaptureWindows.SelectedItem as CaptureWindow)?.Title);
        UpdateMode();
        ShowTarget();
    }

    private void UpdateMode()
    {
        (ModeTitle.Text, ModeDescription.Text) = mode switch
        {
            LightingMode.Screen => ("Screen Sync", "Follow the dominant colors in a window or screen region."),
            LightingMode.Director => ("Director Mode", "Set cues by timestamp and repeat the same lighting on every take."),
            LightingMode.Music => ("Music Reactive", "Pulse to bass from your default Windows playback device."),
            _ => ("Manual Studio", "Set a color or play a custom gradient.")
        };
        bool manual = mode == LightingMode.Manual;
        bool gradient = manual && GradientEnabled.IsChecked == true;
        ColorCard.Visibility = Visible((manual && !gradient) || mode == LightingMode.Music);
        ApplyColorButton.Visibility = Visible(manual && !gradient);
        BrightnessCard.Visibility = Visible(mode != LightingMode.Director && !gradient);
        ScreenCard.Visibility = Visible(mode == LightingMode.Screen);
        GradientEnabled.Visibility = Visible(manual);
        SequenceCard.Visibility = Visible(mode == LightingMode.Director || gradient);
        TimelineTitle.Text = gradient ? "Gradient stops" : "Timeline";
        Frames.ItemsSource = mode == LightingMode.Director ? directorFrames : gradientFrames;
        UpdateCaptureSource();
    }

    private static Visibility Visible(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    private void OnGradientChanged(object sender, RoutedEventArgs e)
    {
        if (initialized && !applying)
        {
            UpdateMode();
            ShowTarget();
        }
    }

    private void OnSourceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (initialized && !applying)
        {
            UpdateCaptureSource();
            if (CaptureSource.SelectedIndex == 0)
                UpdateWindowList((CaptureWindows.SelectedItem as CaptureWindow)?.Title);
        }
    }

    private void UpdateCaptureSource()
    {
        WindowSource.Visibility = Visible(CaptureSource.SelectedIndex != 1);
        RegionSource.Visibility = Visible(CaptureSource.SelectedIndex == 1);
    }

    private void RefreshWindows(object sender, RoutedEventArgs e) =>
        UpdateWindowList((CaptureWindows.SelectedItem as CaptureWindow)?.Title);

    private void UpdateWindowList(string? title)
    {
        IReadOnlyList<CaptureWindow> windows = CaptureWindow.List();
        CaptureWindows.ItemsSource = windows;
        var sameTitle = windows.Where(window => window.Title.Equals(title, StringComparison.Ordinal)).Take(2).ToArray();
        CaptureWindows.SelectedItem = sameTitle.Length == 1 ? sameTitle[0] : null;
    }

    private void SelectRegion(object sender, RoutedEventArgs e)
    {
        Hide();
        try
        {
            var picker = new RegionPicker();
            if (picker.ShowDialog() == true)
            {
                region = picker.SelectedRegion;
                RegionLabel.Text = region?.ToString() ?? "No region selected";
            }
        }
        finally { ShowWindow(); }
    }

    private void ChooseColor(object sender, RoutedEventArgs e)
    {
        var picker = new ColorPickerWindow(this, selectedColor);
        if (picker.ShowDialog() == true)
            HexColor.Text = picker.Selected.ToString();
    }

    private void OnColorChanged(object sender, TextChangedEventArgs e)
    {
        if (initialized && !applying)
            UpdateColor();
    }

    private void UpdateColor()
    {
        bool valid = Rgb.TryParse(HexColor.Text, out Rgb color);
        HexError.Visibility = Visible(!valid);
        if (valid)
        {
            selectedColor = color;
            ColorChip.Background = new SolidColorBrush(UiColor.FromRgb(color));
            ShowTarget();
        }
    }

    private void OnBrightnessChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (initialized && !applying)
            ShowTarget();
    }

    private void ShowTarget()
    {
        if (session != null)
            return;
        if (SequenceCard.Visibility == Visibility.Visible
            && Frames.ItemsSource is ObservableCollection<Keyframe> sequence
            && sequence.MinBy(frame => frame.Time) is Keyframe first
            && Rgb.TryParse(first.Hex, out Rgb firstColor)
            && double.IsFinite(first.Brightness))
            SetPreview(Lab.FromRgb(firstColor).Dimmed(Math.Clamp(first.Brightness / 100, 0, 1)).ToRgb(), "First keyframe");
        else if (mode == LightingMode.Screen)
            SetPreview(playback?.LastColor ?? default, playback?.LastColor != null ? "Last keyboard color" : "Waiting for capture");
        else
            SetPreview(Lab.FromRgb(selectedColor).Dimmed(Brightness.Value / 100).ToRgb(), "Target color");
    }

    private void SetPreview(Rgb color, string label)
    {
        Preview.Color = UiColor.FromRgb(color);
        PreviewLabel.Text = label;
        PreviewHex.Text = color.ToString();
    }

    private void AddFrame(object sender, RoutedEventArgs e)
    {
        if (Frames.ItemsSource is not ObservableCollection<Keyframe> list || !CommitFrames())
            return;
        double end = list.Count == 0 ? 0 : Math.Min(86400, list.Max(frame => frame.Time) + 3);
        var frame = new Keyframe { Time = end, Hex = selectedColor.ToString(), Brightness = Brightness.Value };
        list.Add(frame);
        Frames.SelectedItem = frame;
        Frames.ScrollIntoView(frame);
        ShowTarget();
    }

    private void RemoveFrame(object sender, RoutedEventArgs e)
    {
        if (Frames.ItemsSource is ObservableCollection<Keyframe> list && Frames.SelectedItem is Keyframe frame)
        {
            Frames.CancelEdit(DataGridEditingUnit.Row);
            list.Remove(frame);
            ShowTarget();
        }
    }

    private bool CommitFrames()
    {
        if (SequenceCard.Visibility != Visibility.Visible)
            return true;

        bool ok = Frames.CommitEdit(DataGridEditingUnit.Cell, true) && Frames.CommitEdit(DataGridEditingUnit.Row, true);
        if (!ok)
            SetStatus("Correct the highlighted timeline value.", error: true);
        return ok;
    }

    private Preset ReadPreset()
    {
        if (!CommitFrames())
            throw new ArgumentException("Correct the highlighted timeline value.");
        if (!int.TryParse(Countdown.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int seconds) || seconds is < 0 or > 60)
            throw new ArgumentException("Enter a countdown from 0 to 60 seconds.");

        string restore = RestoreColor.Text.Trim();
        if (restore.Length > 0 && !Rgb.TryParse(restore, out _))
            throw new ArgumentException("Enter a six-digit fallback restore color or leave it empty.");
        string firstColor = HexColor.Text.Trim();
        if ((mode == LightingMode.Manual && GradientEnabled.IsChecked != true || mode == LightingMode.Music)
            && !Rgb.TryParse(firstColor, out _))
            throw new ArgumentException("Enter a six-digit hexadecimal color.");

        return new Preset
        {
            Mode = mode, Hex = firstColor, Brightness = Brightness.Value, Gradient = GradientEnabled.IsChecked == true,
            Saturation = Saturation.Value, Smoothing = Smoothing.Value, Threshold = Threshold.Value,
            Repeat = RepeatSequence.IsChecked == true, Countdown = seconds, TrayOnStart = HideOnStart.IsChecked == true,
            Restore = RestoreOnStop.IsChecked == true, RestoreHex = restore,
            HardwareHz = (int)HardwareRate.Value, Intensity = Intensity.Value, MultiColor = BassColorMode.SelectedIndex == 1, SampleHz = (int)SampleRate.Value, Region = region,
            CaptureKind = CaptureSource.SelectedIndex == 1 ? CaptureKind.Region : CaptureKind.Window,
            WindowTitle = (CaptureWindows.SelectedItem as CaptureWindow)?.Title,
            GradientFrames = gradientFrames.ToList(), DirectorFrames = directorFrames.ToList()
        };
    }

    private static Timeline? CreateTimeline(Preset preset)
    {
        IEnumerable<Keyframe>? frames = preset.Mode == LightingMode.Director ? preset.DirectorFrames
            : preset.Mode == LightingMode.Manual && preset.Gradient ? preset.GradientFrames : null;
        if (frames == null)
            return null;
        var timeline = new Timeline(frames.Select(frame => frame.Validate()), preset.Repeat);
        if (preset.Repeat && timeline.Duration <= 0)
            throw new ArgumentException("Add a timestamp or hold after zero for a repeating sequence.");
        return timeline;
    }

    private void RefreshPresets(string? selected = null)
    {
        applying = true;
        try
        {
            PresetList.ItemsSource = settings.Presets.Where(item => item.Value.Mode == LightingMode.Music).Select(item => item.Key).OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase).ToArray();
            PresetList.SelectedItem = selected;
        }
        finally { applying = false; }
    }

    private void LoadPreset(object sender, SelectionChangedEventArgs e)
    {
        if (!initialized || applying || PresetList.SelectedItem is not string name)
            return;
        PresetName.Text = name;
        ApplyPreset(SettingsStore.Copy(settings.Presets[name]));
        SetStatus($"Loaded {name}");
    }

    private void SavePreset(object sender, RoutedEventArgs e)
    {
        string name = PresetName.Text.Trim();
        if (name.Length == 0)
        {
            SetStatus("Type a preset name.", error: true);
            return;
        }

        settings.Presets.TryGetValue(name, out Preset? previous);
        try
        {
            Preset preset = SettingsStore.Copy(ReadPreset());
            CreateTimeline(preset);
            settings.Presets[name] = preset;
            SettingsStore.Save(settings);
            RefreshPresets(settings.Presets.Keys.First(key => key.Equals(name, StringComparison.OrdinalIgnoreCase)));
            SetStatus($"Saved {name}");
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
        {
            if (previous == null)
                settings.Presets.Remove(name);
            else
                settings.Presets[name] = previous;
            SetStatus(error.Message, error: true);
        }
    }

    private void DeletePreset(object sender, RoutedEventArgs e)
    {
        if (PresetList.SelectedItem is not string name || !settings.Presets.Remove(name, out Preset? preset))
            return;
        try
        {
            SettingsStore.Save(settings);
            RefreshPresets();
            PresetName.Clear();
            SetStatus($"Deleted {name}");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            settings.Presets[name] = preset;
            SetStatus(error.Message, error: true);
        }
    }

    private void ApplyHotkeys(object sender, RoutedEventArgs e) => RegisterShortcuts(save: true);

    private void RegisterShortcuts(bool save)
    {
        try
        {
            string first = StartKey.Text.Trim(), second = StopKey.Text.Trim(), third = EmergencyKey.Text.Trim();
            hotkeys?.Apply(first, second, third);
            if (save)
            {
                (settings.StartKey, settings.StopKey, settings.EmergencyKey) = (first, second, third);
                SettingsStore.Save(settings);
                SetStatus("Global hotkeys updated");
            }
        }
        catch (Exception error)
        {
            SetStatus(error.Message, error: true);
        }
    }

    private void TriggerHotkey(int index)
    {
        if (index == 0) StartSession();
        else StopSession(index == 2);
    }

    private void Start(object sender, RoutedEventArgs e) => StartSession();
    private void ApplyColor(object sender, RoutedEventArgs e) => StartSession(applyColor: true);

    private async void StartSession(bool applyColor = false)
    {
        if (closed || exiting || playback == null || hardwareFailed || session != null)
            return;

        PlaybackPlan plan;
        try
        {
            UpdateLightingNotice();
            Preset preset = applyColor ? new Preset
            {
                Hex = HexColor.Text.Trim(),
                Brightness = Brightness.Value,
                HardwareHz = (int)HardwareRate.Value
            } : SettingsStore.Copy(ReadPreset());
            if (applyColor && !Rgb.TryParse(preset.Hex, out _))
                throw new ArgumentException("Enter a six-digit hexadecimal color.");
            if (preset.Mode == LightingMode.Screen
                && (preset.CaptureKind == CaptureKind.Window ? CaptureWindows.SelectedItem == null : region is not { Valid: true }))
                throw new ArgumentException("Select a capture source before starting.");

            Timeline? timeline = CreateTimeline(preset);
            Rgb.TryParse(preset.Hex, out Rgb color);
            Rgb? restore = !applyColor && preset.Restore
                ? playback.LastColor ?? (Rgb.TryParse(preset.RestoreHex, out Rgb fallback) ? fallback : null)
                : null;
            plan = new PlaybackPlan(preset, color, timeline, CaptureWindows.SelectedItem as CaptureWindow, restore, applyColor);
            if (!applyColor)
            {
                settings.Last = preset;
                try { SettingsStore.Save(settings); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    Debug.WriteLine(error);
                }
            }
        }
        catch (Exception error)
        {
            ShowWindow();
            SetStatus(error.Message, error: true);
            return;
        }

        using var cancellation = new CancellationTokenSource();
        sessionCancellation = cancellation;
        Volatile.Write(ref emergencyRequested, 0);
        if (plan.Preset.TrayOnStart)
            Hide();
        SetStatus("Preparing playback");
        session = Task.Run(() => playback.Run(plan,
            status => Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                if (!cancellation.IsCancellationRequested)
                    SetStatus(status);
            }),
            preview => Dispatcher.BeginInvoke(DispatcherPriority.Background, () => SetPreview(preview, "Last acknowledged output")),
            () => Volatile.Read(ref emergencyRequested) != 0, cancellation.Token));
        UpdateActions();
        try
        {
            string result = await session;
            Diagnostics.Text = result;
            DiagnosticsCard.Visibility = Visible(result.Length > 0);
            if (Volatile.Read(ref emergencyRequested) != 0)
                SetStatus("Emergency stop. The last color remains active.", error: true);
            else
                SetStatus(cancellation.IsCancellationRequested ? "Stopped" : applyColor ? result : "Sequence complete");
        }
        catch (KeyboardOutputException error)
        {
            ReportKeyboardFailure(error);
        }
        catch (Exception error)
        {
            SetStatus(error.GetBaseException().Message, error: true);
        }
        finally
        {
            session = null;
            sessionCancellation = null;
            UpdateActions();
        }
    }

    private void UpdateLightingNotice()
    {
        string? controller = FindLightingController();
        LightingNotice.Visibility = Visible(controller != null);
        LightingNotice.Text = controller == null ? "" : $"{controller} is running. If a color changes back, pause its keyboard lighting.";
    }

    private static string? FindLightingController()
    {
        foreach (string name in new[] { "GHelper", "G-Helper", "ArmouryCrate", "LightingService" })
        {
            Process[] processes = Process.GetProcessesByName(name);
            foreach (Process process in processes)
                process.Dispose();
            if (processes.Length > 0)
                return name;
        }
        return null;
    }

    private void Stop(object sender, RoutedEventArgs e) => StopSession(emergency: false);
    private void EmergencyStop(object sender, RoutedEventArgs e) => StopSession(emergency: true);

    private void StopSession(bool emergency)
    {
        if (sessionCancellation == null)
            return;
        if (emergency)
            Volatile.Write(ref emergencyRequested, 1);
        sessionCancellation.Cancel();
        SetStatus(emergency ? "Stopping keyboard output" : "Stopping…");
    }

    private void UpdateActions()
    {
        bool running = session != null;
        ModeNavigation.IsEnabled = ModeEditor.IsEnabled = TakeEditor.IsEnabled = !running;
        StartButton.IsEnabled = ApplyColorButton.IsEnabled = playback != null && !hardwareFailed && !running;
        ReconnectButton.Visibility = Visible(hardwareFailed);
        ReconnectButton.IsEnabled = !running;
        ReconnectButton.Content = accessDenied ? "Open as administrator" : "Reconnect keyboard";
        EmergencyButton.IsEnabled = StopButton.IsEnabled = running;

        if (trayStart != null) trayStart.Enabled = StartButton.IsEnabled;
        if (trayStop != null) trayStop.Enabled = running;
        if (trayEmergency != null) trayEmergency.Enabled = running;
    }

    private void SetStatus(string message, bool error = false)
    {
        SessionStatus.Text = message;
        SessionStatus.Foreground = (Brush)FindResource(error ? "Error" : "Muted");
        if (tray != null)
        {
            string status = "AMBIENT. · " + message;
            tray.Text = status.Length > 63 ? status[..60] + "…" : status;
        }
    }

    private void CopyDiagnostics(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(Diagnostics.Text); }
        catch (ExternalException error) { SetStatus(error.Message, error: true); }
    }

    private void CreateTray()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open AMBIENT.", null, (_, _) => Dispatcher.Invoke(ShowWindow));
        trayStart = menu.Items.Add("Start", null, (_, _) => Dispatcher.Invoke(() => StartSession()));
        trayStop = menu.Items.Add("Stop", null, (_, _) => Dispatcher.Invoke(() => StopSession(false)));
        trayEmergency = menu.Items.Add("Emergency stop", null, (_, _) => Dispatcher.Invoke(() => StopSession(true)));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => Dispatcher.Invoke(Close));
        using Stream? iconData = Application.GetResourceStream(new Uri("Ambient.ico", UriKind.Relative))?.Stream;
        tray = new Forms.NotifyIcon
        {
            Text = "AMBIENT.",
            Icon = iconData == null ? System.Drawing.SystemIcons.Application : new System.Drawing.Icon(iconData),
            ContextMenuStrip = menu,
            Visible = true
        };
        tray.DoubleClick += (_, _) => Dispatcher.Invoke(ShowWindow);
    }

    private void HideToTray(object sender, RoutedEventArgs e) => Hide();

    private void ShowWindow()
    {
        if (closed || exiting)
            return;
        Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (WindowState == WindowState.Minimized && tray != null)
            Hide();
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        if (session is Task<string> running)
        {
            e.Cancel = true;
            if (!exiting)
            {
                exiting = true;
                StopSession(false);
                try { await running; }
                catch (Exception) { }
                _ = Dispatcher.BeginInvoke(DispatcherPriority.Background, Close);
            }
            return;
        }

        try
        {
            settings.Last = SettingsStore.Copy(ReadPreset());
            SettingsStore.Save(settings);
        }
        catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException) { }
        closed = true;
        hotkeys?.Dispose();
        if (tray != null)
        {
            tray.Visible = false;
            if (tray.Icon != System.Drawing.SystemIcons.Application) tray.Icon?.Dispose();
            tray.ContextMenuStrip?.Dispose();
            tray.Dispose();
        }
        ReleaseKeyboard();
        base.OnClosing(e);
    }

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
}
