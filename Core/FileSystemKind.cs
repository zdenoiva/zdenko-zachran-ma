namespace NtfsRescue.Core;

public enum FileSystemKind
{
    Unknown,
    Raw,
    Ntfs,
    Fat32,
    ExFat,
    BitLocker,
    ReFs,
    Ext4,
    Apfs,
    Btrfs,
    Xfs,
    Luks,
    HfsPlus,
    Iso9660
}

public static class FileSystemKindText
{
    public static string ToSlovak(this FileSystemKind kind) => kind switch
    {
        FileSystemKind.Ntfs => "NTFS",
        FileSystemKind.Fat32 => "FAT32",
        FileSystemKind.ExFat => "exFAT",
        FileSystemKind.BitLocker => "BitLocker",
        FileSystemKind.ReFs => "ReFS",
        FileSystemKind.Ext4 => "ext4",
        FileSystemKind.Apfs => "APFS",
        FileSystemKind.Btrfs => "Btrfs",
        FileSystemKind.Xfs => "XFS",
        FileSystemKind.Luks => "LUKS",
        FileSystemKind.HfsPlus => "HFS+",
        FileSystemKind.Iso9660 => "ISO9660",
        FileSystemKind.Raw => "RAW",
        _ => "neznámy"
    };

    /// <summary>Filesystém, ktorý program vie opraviť alebo z neho zachrániť súbory.</summary>
    public static bool IsSupportedForRepair(this FileSystemKind kind)
        => kind is FileSystemKind.Ntfs or FileSystemKind.Fat32;

    /// <summary>Rozpoznaný, ale touto verziou nepodporovaný filesystém.</summary>
    public static bool IsUnsupported(this FileSystemKind kind)
        => kind is FileSystemKind.ReFs or FileSystemKind.Ext4 or FileSystemKind.Apfs or
            FileSystemKind.Btrfs or FileSystemKind.Xfs or FileSystemKind.HfsPlus or
            FileSystemKind.Iso9660;

    /// <summary>Šifrovaný zväzok, do ktorého sa nesmie zapisovať bez odomknutia.</summary>
    public static bool IsEncrypted(this FileSystemKind kind)
        => kind is FileSystemKind.BitLocker or FileSystemKind.Luks;

    /// <summary>Zápis do surových sektorov môže poškodiť tento typ zväzku.</summary>
    public static bool IsProtectedFromWrite(this FileSystemKind kind)
        => kind.IsEncrypted() || kind.IsUnsupported();
}
