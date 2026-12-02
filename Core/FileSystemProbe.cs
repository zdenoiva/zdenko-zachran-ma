using System.Text;

namespace NtfsRescue.Core;

/// <summary>
/// Rozpoznanie filesystémov podľa signatúr v boot sektore a na známych offsetoch.
/// Okrem NTFS/FAT32/exFAT/BitLocker vie pomenovať aj ReFS a bežné linuxové,
/// Apple a Unixové systémy, aby ich program nevyhodnotil ako RAW.
/// </summary>
public static class FileSystemProbe
{
    public const int BootBytes = 512;
    public const int ExtSuperOffset = 0x438;       // ext2/3/4 magic 0x53EF
    public const int HfsPlusOffset = 0x400;        // HFS+ 'H+' / 'HX'
    public const int BtrfsMagicOffset = 0x10040;   // Btrfs superblock magic
    public const int Iso9660Offset = 0x8001;       // ISO9660 'CD001'

    private static readonly byte[] BtrfsMagic = Encoding.ASCII.GetBytes("_BHRfS_M");
    private static readonly byte[] IsoMagic = Encoding.ASCII.GetBytes("CD001");

    /// <summary>Detekcia z bufferu; funguje aj s dlhším bufferom než 512 B.</summary>
    public static FileSystemKind Detect(byte[] boot)
    {
        if (boot.Length < BootBytes) return FileSystemKind.Unknown;

        // BitLocker metadata: "-FVE-FS-" na offsete 3.
        if (boot[3] == (byte)'-' && boot[4] == (byte)'F' && boot[5] == (byte)'V' &&
            boot[6] == (byte)'E' && boot[7] == (byte)'-' && boot[8] == (byte)'F' &&
            boot[9] == (byte)'S' && boot[10] == (byte)'-')
            return FileSystemKind.BitLocker;

        // ReFS používa na offsete 3 rovnaké miesto ako NTFS, ale iný text.
        if (boot[3] == (byte)'R' && boot[4] == (byte)'e' && boot[5] == (byte)'F' &&
            boot[6] == (byte)'S')
            return FileSystemKind.ReFs;

        if (boot[3] == (byte)'N' && boot[4] == (byte)'T' && boot[5] == (byte)'F' &&
            boot[6] == (byte)'S')
        {
            var ntfs = NtfsBootSector.Parse(boot);
            return ntfs.IsValid ? FileSystemKind.Ntfs : FileSystemKind.Unknown;
        }

        if (boot[3] == (byte)'E' && boot[4] == (byte)'X' && boot[5] == (byte)'F' &&
            boot[6] == (byte)'A' && boot[7] == (byte)'T')
            return FileSystemKind.ExFat;

        // LUKS1/LUKS2: "LUKS" + 0xBA 0xBE na začiatku.
        if (boot[0] == (byte)'L' && boot[1] == (byte)'U' && boot[2] == (byte)'K' &&
            boot[3] == (byte)'S' && boot[4] == 0xBA && boot[5] == 0xBE)
            return FileSystemKind.Luks;

        // XFS má "XFSB" na offsete 0.
        if (boot[0] == (byte)'X' && boot[1] == (byte)'F' && boot[2] == (byte)'S' &&
            boot[3] == (byte)'B')
            return FileSystemKind.Xfs;

        // APFS container superblock "NXSB" na offsete 0x20.
        if (boot[0x20] == (byte)'N' && boot[0x21] == (byte)'X' && boot[0x22] == (byte)'S' &&
            boot[0x23] == (byte)'B')
            return FileSystemKind.Apfs;

        var fat = Fat32BootSector.Parse(boot);
        if (fat.IsValid) return FileSystemKind.Fat32;

        // Signatúry mimo prvých 512 B, ak ich buffer obsahuje.
        if (boot.Length >= ExtSuperOffset + 2 &&
            boot[ExtSuperOffset] == 0x53 && boot[ExtSuperOffset + 1] == 0xEF)
            return FileSystemKind.Ext4;

        if (boot.Length >= BtrfsMagicOffset + BtrfsMagic.Length &&
            boot.AsSpan(BtrfsMagicOffset, BtrfsMagic.Length).SequenceEqual(BtrfsMagic))
            return FileSystemKind.Btrfs;

        if (boot.Length >= HfsPlusOffset + 2 &&
            boot[HfsPlusOffset] == (byte)'H' &&
            (boot[HfsPlusOffset + 1] == (byte)'+' || boot[HfsPlusOffset + 1] == (byte)'X'))
            return FileSystemKind.HfsPlus;

        if (boot.Length >= Iso9660Offset + IsoMagic.Length &&
            boot.AsSpan(Iso9660Offset, IsoMagic.Length).SequenceEqual(IsoMagic))
            return FileSystemKind.Iso9660;

        if (boot[510] == 0x55 && boot[511] == 0xAA)
            return FileSystemKind.Raw;

        return FileSystemKind.Unknown;
    }

    /// <summary>
    /// Detekcia priamo z disku. Ak prvý sektor neobsahuje známu signatúru,
    /// prečíta aj superbloky na offsetoch, ktoré sa do 512 B nezmestia.
    /// </summary>
    public static FileSystemKind Detect(RawDisk disk, long offset, long length)
    {
        if (length < BootBytes) return FileSystemKind.Unknown;

        var boot = disk.ReadBytes(offset, BootBytes);
        var fs = Detect(boot);
        if (fs is not (FileSystemKind.Raw or FileSystemKind.Unknown))
            return fs;

        // ext2/3/4 superblock.
        if (length >= ExtSuperOffset + 2)
        {
            var magic = disk.ReadBytes(offset + ExtSuperOffset, 2);
            if (magic[0] == 0x53 && magic[1] == 0xEF)
                return FileSystemKind.Ext4;
        }

        // Btrfs superblock.
        if (length >= BtrfsMagicOffset + BtrfsMagic.Length)
        {
            var magic = disk.ReadBytes(offset + BtrfsMagicOffset, BtrfsMagic.Length);
            if (magic.AsSpan().SequenceEqual(BtrfsMagic))
                return FileSystemKind.Btrfs;
        }

        // HFS+ volume header.
        if (length >= HfsPlusOffset + 2)
        {
            var magic = disk.ReadBytes(offset + HfsPlusOffset, 2);
            if (magic[0] == (byte)'H' && (magic[1] == (byte)'+' || magic[1] == (byte)'X'))
                return FileSystemKind.HfsPlus;
        }

        // ISO9660 primary volume descriptor.
        if (length >= Iso9660Offset + IsoMagic.Length)
        {
            var magic = disk.ReadBytes(offset + Iso9660Offset, IsoMagic.Length);
            if (magic.AsSpan().SequenceEqual(IsoMagic))
                return FileSystemKind.Iso9660;
        }

        return fs;
    }
}
