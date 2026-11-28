// SPDX-License-Identifier: GPL-3.0-only
// The ATKACPI transport and TUF RGB fallback are adapted from G-Helper.
// See THIRD-PARTY-NOTICES.md for the source and license.

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Ambient.KeyboardProbe;

internal sealed class AsusKeyboard : IDisposable
{
    public const string SessionMutex = @"Global\Ambient.FX506LH.KeyboardProbe";
    private const string DevicePath = @"\\.\ATKACPI";
    private const uint GenericReadWrite = 0xC0000000;
    private const uint ShareReadWrite = 0x00000003;
    private const uint OpenExisting = 3;
    private const uint FileAttributeNormal = 0x80;
    private readonly SafeFileHandle handle;
    private KeyboardWrite? activePath;
    private readonly Action<string>? log;

    private AsusKeyboard(SafeFileHandle handle, Action<string>? log)
    {
        this.handle = handle;
        this.log = log;
    }

    public static AsusKeyboard Open(Action<string>? log = null)
    {
        SafeFileHandle handle = CreateFile(
            DevicePath, GenericReadWrite, ShareReadWrite, IntPtr.Zero, OpenExisting, FileAttributeNormal, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new Win32Exception(error, $"Opening {DevicePath} failed. {new Win32Exception(error).Message}");
        }

        return new AsusKeyboard(handle, log);
    }

    public void SetStaticColor(Rgb color)
    {
        if (activePath != KeyboardWrite.LegacyApply)
        {
            int result = Send(KeyboardWrite.Primary, color);
            if (result == 1)
            {
                activePath = KeyboardWrite.Primary;
                return;
            }

            if (activePath == KeyboardWrite.Primary)
                throw new IOException($"The previously acknowledged primary RGB write was rejected ({result}).");
        }

        // G-Helper issues the apply command regardless of the staging device status.
        Send(KeyboardWrite.LegacyStage, color);
        int applied = Send(KeyboardWrite.LegacyApply, color);
        if (applied != 1)
            throw new IOException($"The legacy RGB apply command was rejected ({applied}).");

        activePath = KeyboardWrite.LegacyApply;
    }

    private int Send(KeyboardWrite write, Rgb color)
    {
        byte[] request = AsusKeyboardProtocol.BuildStaticColorPacket(write, color);
        var response = new byte[16];
        long started = Stopwatch.GetTimestamp();
        bool succeeded = DeviceIoControl(
            handle, AsusKeyboardProtocol.Ioctl, request, (uint)request.Length,
            response, (uint)response.Length, out uint bytesReturned, IntPtr.Zero);
        int error = succeeded ? 0 : Marshal.GetLastWin32Error();
        double elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        log?.Invoke(FormattableString.Invariant(
            $"  {write} | Win32 {(succeeded ? "OK" : $"error {error}")} | {bytesReturned} bytes | {elapsed:F2} ms"));

        if (!succeeded)
            throw new Win32Exception(error, $"ATKACPI {write} failed. {new Win32Exception(error).Message}");
        if (bytesReturned > response.Length)
            throw new IOException($"ATKACPI returned an invalid status length ({bytesReturned}).");

        int result = AsusKeyboardProtocol.ReadResult(response.AsSpan(0, (int)bytesReturned));
        log?.Invoke($"  {write} | device result {result} (0x{result:X8})");
        return result;
    }

    public void Dispose() => handle.Dispose();

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(
        string fileName, uint desiredAccess, uint shareMode, IntPtr securityAttributes,
        uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(
        SafeFileHandle device, uint controlCode, byte[] input, uint inputSize,
        [Out] byte[] output, uint outputSize, out uint bytesReturned, IntPtr overlapped);
}
