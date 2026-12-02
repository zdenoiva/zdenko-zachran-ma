using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace NtfsRescue.Core;

/// <summary>
/// Čítanie NTFS dirty bitu priamo cez FSCTL_IS_VOLUME_DIRTY.
/// Nepoužíva fsutil ani localizovaný text, takže funguje na každom jazyku Windows.
/// </summary>
public static class VolumeDirty
{
    private const uint GenericRead = 0x80000000;
    private const uint FileShareRead = 0x00000001;
    private const uint FileShareWrite = 0x00000002;
    private const uint OpenExisting = 3;
    private const uint FsctlIsVolumeDirty = 0x00090078;
    private const uint VolumeIsDirty = 0x00000001;

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share,
        IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint code,
        IntPtr inBuffer, int inSize, byte[] outBuffer, int outSize,
        out int returned, IntPtr overlapped);

    /// <summary>True = dirty, False = čistý, null = nedá sa zistiť.</summary>
    public static bool? Query(char letter)
    {
        letter = char.ToUpperInvariant(letter);
        if (letter is < 'A' or > 'Z') return null;

        try
        {
            using var handle = CreateFileW($@"\\.\{letter}:", GenericRead,
                FileShareRead | FileShareWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
            if (handle.IsInvalid) return null;

            var buffer = new byte[4];
            if (!DeviceIoControl(handle, FsctlIsVolumeDirty, IntPtr.Zero, 0,
                    buffer, buffer.Length, out int returned, IntPtr.Zero))
                return null;
            if (returned < 4) return null;

            uint flags = BitConverter.ToUInt32(buffer, 0);
            return (flags & VolumeIsDirty) != 0;
        }
        catch
        {
            return null;
        }
    }
}
