// SPDX-License-Identifier: GPL-3.0-only
// The command layout and endpoint sequence are adapted from G-Helper's AsusACPI.
// See THIRD-PARTY-NOTICES.md for the source and license.

using System.Buffers.Binary;

namespace Ambient.KeyboardProbe;

internal enum KeyboardWrite
{
    Primary,
    LegacyStage,
    LegacyApply
}

internal static class AsusKeyboardProtocol
{
    public const uint Ioctl = 0x0022240C;
    private const uint Devs = 0x53564544;
    private const uint PrimaryRgbEndpoint = 0x00100056;
    private const uint LegacyRgbEndpoint = 0x0010005A;

    public static byte[] BuildStaticColorPacket(KeyboardWrite write, Rgb color)
    {
        uint endpoint = write switch
        {
            KeyboardWrite.Primary => PrimaryRgbEndpoint,
            KeyboardWrite.LegacyStage or KeyboardWrite.LegacyApply => LegacyRgbEndpoint,
            _ => throw new ArgumentOutOfRangeException(nameof(write))
        };

        const int headerSize = 8;
        const int argumentSize = 10;
        var packet = new byte[headerSize + argumentSize];
        BinaryPrimitives.WriteUInt32LittleEndian(packet, Devs);
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(4), argumentSize);
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(8), endpoint);
        packet[12] = write == KeyboardWrite.LegacyStage ? (byte)0xB3 : (byte)0xB4;
        packet[13] = 0; // Static effect.
        packet[14] = color.Red;
        packet[15] = color.Green;
        packet[16] = color.Blue;
        packet[17] = 0; // Speed is unused for direct static color.
        return packet;
    }

    public static int ReadResult(ReadOnlySpan<byte> response)
    {
        if (response.Length < sizeof(int))
            throw new IOException($"ATKACPI returned only {response.Length} status bytes. At least 4 are required.");

        return BinaryPrimitives.ReadInt32LittleEndian(response);
    }
}
