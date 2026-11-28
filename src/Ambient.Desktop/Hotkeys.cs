using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace Ambient.Desktop;

internal sealed class Hotkeys(HwndSource source, Action<int> trigger) : IDisposable
{
    private const int First = 11950;
    private static readonly KeyGestureConverter Converter = new();
    private (uint Modifier, uint Key)[] active = [];
    private bool hooked;

    public void Apply(params string[] values)
    {
        var next = values.Select(Parse).ToArray();
        if (next.Distinct().Count() != next.Length)
            throw new ArgumentException("Use three distinct hotkeys.");

        if (!hooked)
        {
            source.AddHook(OnMessage);
            hooked = true;
        }

        var previous = active;
        Clear();
        try
        {
            for (int i = 0; i < next.Length; i++)
                Register(i, next[i]);
            active = next;
        }
        catch
        {
            Clear();
            for (int i = 0; i < previous.Length; i++)
                RegisterHotKey(source.Handle, First + i, previous[i].Modifier, previous[i].Key);
            active = previous;
            throw;
        }
    }

    private static (uint Modifier, uint Key) Parse(string value)
    {
        if (Converter.ConvertFromInvariantString(value.Trim()) is not KeyGesture gesture
            || gesture.Modifiers == ModifierKeys.None || gesture.Key is Key.F12)
            throw new ArgumentException("Use a modifier and a key, such as Ctrl+Alt+F9. Windows reserves F12.");
        return ((uint)gesture.Modifiers | 0x4000, (uint)KeyInterop.VirtualKeyFromKey(gesture.Key));
    }

    private void Register(int offset, (uint Modifier, uint Key) shortcut)
    {
        if (!RegisterHotKey(source.Handle, First + offset, shortcut.Modifier, shortcut.Key))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not register a hotkey. Choose a free combination.");
    }

    private void Clear()
    {
        for (int i = 0; i < 3; i++)
            UnregisterHotKey(source.Handle, First + i);
    }

    private nint OnMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        int index = (int)wParam - First;
        if (message == 0x0312 && index is >= 0 and < 3)
        {
            handled = true;
            trigger(index);
        }
        return 0;
    }

    public void Dispose()
    {
        if (!hooked)
            return;
        Clear();
        source.RemoveHook(OnMessage);
        hooked = false;
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint hwnd, int id);
}
