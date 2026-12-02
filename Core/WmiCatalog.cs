using System.Globalization;
using System.Management;
using NtfsRescue.Util;

namespace NtfsRescue.Core;

/// <summary>
/// Náhradná enumerácia diskov cez WMI (root\Microsoft\Windows\Storage), keď je
/// Windows PowerShell zablokovaný alebo nedostupný. Nepoužíva powershell.exe.
/// </summary>
public static class WmiCatalog
{
    private const string StorageNamespace = @"\\.\root\Microsoft\Windows\Storage";
    private static readonly object Gate = new();
    private static int _available = -1; // -1 = nezistené, 0 = nie, 1 = áno
    private static string _lastError = "";

    public static string LastError => _lastError;
    public static bool IsAvailable => EnsureAvailable();

    public static bool EnsureAvailable()
    {
        int state = Volatile.Read(ref _available);
        if (state >= 0) return state == 1;

        lock (Gate)
        {
            state = Volatile.Read(ref _available);
            if (state >= 0) return state == 1;

            try
            {
                using var searcher = new ManagementObjectSearcher(StorageNamespace,
                    "SELECT Number FROM MSFT_Disk");
                using var records = searcher.Get();
                foreach (ManagementObject obj in records)
                {
                    using (obj) { _ = ToInt(obj, "Number"); }
                }
                _lastError = "";
                Volatile.Write(ref _available, 1);
                return true;
            }
            catch (Exception ex)
            {
                _lastError = ex.Message;
                Volatile.Write(ref _available, 0);
                return false;
            }
        }
    }

    public static Task<List<DiskPartition>> LoadPartitionsAsync(CancellationToken ct,
        bool includeHidden)
        => Task.Run(() => LoadPartitions(ct, includeHidden), ct);

    /// <summary>
    /// Po `diskpart create partition` vráti číslo najväčšej dátovej partície
    /// (na GPT sa pred ňu vytvorí 16 MB MSR, takže číslo 1 nie je dáta).
    /// </summary>
    public static int GetLargestDataPartitionNumber(int diskNumber)
    {
        if (!EnsureAvailable() || diskNumber < 0) return 0;
        try
        {
            using var searcher = new ManagementObjectSearcher(StorageNamespace,
                $"SELECT * FROM MSFT_Partition WHERE DiskNumber = {diskNumber}");
            using var records = searcher.Get();

            int best = 0;
            long bestSize = 0;
            foreach (ManagementObject obj in records)
            {
                using (obj)
                {
                    if (IsReservedPartition(ToStr(obj, "GptType"))) continue;
                    int number = ToInt(obj, "PartitionNumber");
                    long size = ToLong(obj, "Size");
                    if (number > 0 && size > bestSize)
                    {
                        best = number;
                        bestSize = size;
                    }
                }
            }
            return best;
        }
        catch
        {
            return 0;
        }
    }

    private static bool IsReservedPartition(string gptType)
    {
        var guid = gptType.Trim().Trim('{', '}').ToLowerInvariant();
        return guid == DiskPartition.EspGptType ||
               guid == DiskPartition.MsrGptType ||
               guid == DiskPartition.RecoveryGptType;
    }

    private static List<DiskPartition> LoadPartitions(CancellationToken ct, bool includeHidden)
    {
        var result = new List<DiskPartition>();
        if (!EnsureAvailable()) return result;

        var disks = LoadDisks(ct);
        if (disks.Count == 0) return result;
        var volumes = LoadVolumeLabels(ct);
        var byDisk = new Dictionary<int, List<DiskPartition>>();

        using (var searcher = new ManagementObjectSearcher(StorageNamespace,
                   "SELECT * FROM MSFT_Partition"))
        using (var records = searcher.Get())
        {
            foreach (ManagementObject obj in records)
            {
                using (obj)
                {
                    ct.ThrowIfCancellationRequested();
                    int diskNumber = ToInt(obj, "DiskNumber");
                    if (!disks.TryGetValue(diskNumber, out var disk)) continue;

                    int partNumber = ToInt(obj, "PartitionNumber");
                    long offset = ToLong(obj, "Offset");
                    long size = ToLong(obj, "Size");
                    if (partNumber <= 0 || size <= 0) continue;

                    char letter = ToLetter(obj, "DriveLetter");
                    string gpt = ToStr(obj, "GptType");
                    string mbr = ToStr(obj, "MbrType");
                    bool isSystem = ToBool(obj, "IsSystem");
                    bool isBoot = ToBool(obj, "IsBoot");

                    var part = new DiskPartition
                    {
                        DiskNumber = diskNumber,
                        PartitionNumber = partNumber,
                        Offset = offset,
                        Length = size,
                        SectorSize = disk.SectorSize,
                        DiskSize = disk.Size,
                        Model = disk.Model,
                        Serial = disk.Serial,
                        DriveLetter = letter == '\0' ? "" : letter.ToString(),
                        PartitionType = ClassifyPartition(gpt, mbr, isSystem, isBoot),
                        GptType = gpt,
                        MbrType = mbr,
                        IsGpt = !string.IsNullOrWhiteSpace(gpt),
                        IsActive = ToBool(obj, "IsActive"),
                        IsHidden = ToBool(obj, "IsHidden"),
                        IsOffline = ToBool(obj, "IsOffline"),
                        IsReadOnly = ToBool(obj, "IsReadOnly"),
                        PartitionStyle = disk.Style,
                        DiskGuid = disk.Guid,
                        DiskSignature = disk.Signature,
                        DiskIsBoot = disk.IsBoot,
                        DiskIsSystem = disk.IsSystem,
                        DiskIsOffline = disk.IsOffline,
                        DiskIsReadOnly = disk.IsReadOnly,
                        BusType = disk.BusType
                    };

                    if (letter != '\0' && volumes.TryGetValue(letter, out var label))
                        part.Label = label;

                    part.IsSystem |= part.HasLetter &&
                        (Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\")
                        .StartsWith($"{part.DriveLetter}:", StringComparison.OrdinalIgnoreCase);

                    if (!byDisk.TryGetValue(diskNumber, out var list))
                        byDisk[diskNumber] = list = new List<DiskPartition>();
                    list.Add(part);
                }
            }
        }

        // Disky bez partícií a skryté systémové/recovery partície.
        foreach (var (number, disk) in disks)
        {
            if (!byDisk.TryGetValue(number, out var list))
                byDisk[number] = list = new List<DiskPartition>();

            if (!includeHidden)
                list.RemoveAll(IsHiddenPartition);

            if (list.Count == 0)
                list.Add(WholeDisk(disk));
        }

        foreach (var (number, list) in byDisk)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                using var raw = new RawDisk(number, list[0].SectorSize, list[0].DiskSize);
                foreach (var part in list)
                    part.FileSystem = DiskCatalog.DetectFileSystem(raw, part);
            }
            catch (Exception ex)
            {
                Log.Warn($"WMI: nepodarilo sa prečítať boot sektory disku {number}: {ex.Message}");
                foreach (var part in list)
                    if (part.FileSystem == FileSystemKind.Unknown)
                        part.FileSystem = FileSystemKind.Raw;
            }
            result.AddRange(list);
        }

        result.Sort((a, b) => a.DiskNumber != b.DiskNumber
            ? a.DiskNumber.CompareTo(b.DiskNumber)
            : a.Offset.CompareTo(b.Offset));
        return result;
    }

    private static Dictionary<int, WmiDisk> LoadDisks(CancellationToken ct)
    {
        var result = new Dictionary<int, WmiDisk>();
        using var searcher = new ManagementObjectSearcher(StorageNamespace, "SELECT * FROM MSFT_Disk");
        using var records = searcher.Get();

        foreach (ManagementObject obj in records)
        {
            using (obj)
            {
                ct.ThrowIfCancellationRequested();
                int number = ToInt(obj, "Number");
                long size = ToLong(obj, "Size");
                if (number < 0 || size <= 0) continue;

                int sector = ToInt(obj, "LogicalSectorSize");
                if (sector is not (512 or 1024 or 2048 or 4096)) sector = 512;

                bool offline = ToBool(obj, "IsOffline");
                result[number] = new WmiDisk(
                    Number: number,
                    Model: ToStr(obj, "FriendlyName"),
                    Serial: ToStr(obj, "SerialNumber"),
                    Size: size,
                    SectorSize: sector,
                    Style: PartitionStyleName(ToInt(obj, "PartitionStyle")),
                    Guid: ToStr(obj, "Guid"),
                    Signature: ToStr(obj, "Signature"),
                    IsBoot: ToBool(obj, "IsBoot"),
                    IsSystem: ToBool(obj, "IsSystem"),
                    IsOffline: offline,
                    IsReadOnly: ToBool(obj, "IsReadOnly"),
                    BusType: BusTypeName(ToInt(obj, "BusType")));
            }
        }
        return result;
    }

    private static Dictionary<char, string> LoadVolumeLabels(CancellationToken ct)
    {
        var result = new Dictionary<char, string>();
        using var searcher = new ManagementObjectSearcher(StorageNamespace,
            "SELECT DriveLetter,FileSystemLabel FROM MSFT_Volume");
        using var records = searcher.Get();

        foreach (ManagementObject obj in records)
        {
            using (obj)
            {
                ct.ThrowIfCancellationRequested();
                char letter = ToLetter(obj, "DriveLetter");
                if (letter == '\0') continue;
                result[letter] = ToStr(obj, "FileSystemLabel");
            }
        }
        return result;
    }

    private static DiskPartition WholeDisk(WmiDisk disk) => new()
    {
        DiskNumber = disk.Number,
        PartitionNumber = 0,
        Offset = 0,
        Length = disk.Size,
        SectorSize = disk.SectorSize,
        DiskSize = disk.Size,
        Model = disk.Model,
        Serial = disk.Serial,
        PartitionType = disk.Style.Equals("RAW", StringComparison.OrdinalIgnoreCase)
            ? "Bez partícií"
            : "Bez použiteľnej partície",
        PartitionStyle = disk.Style,
        DiskGuid = disk.Guid,
        DiskSignature = disk.Signature,
        DiskIsBoot = disk.IsBoot,
        DiskIsSystem = disk.IsSystem,
        DiskIsOffline = disk.IsOffline,
        DiskIsReadOnly = disk.IsReadOnly,
        IsOffline = disk.IsOffline,
        IsReadOnly = disk.IsReadOnly,
        BusType = disk.BusType,
        IsWholeDisk = true
    };

    private static bool IsHiddenPartition(DiskPartition part)
        => !part.IsWholeDisk &&
           (part.IsHidden ||
            part.PartitionType.Contains("Reserved", StringComparison.OrdinalIgnoreCase) ||
            part.PartitionType.Contains("Recovery", StringComparison.OrdinalIgnoreCase) ||
            part.PartitionType.Contains("System", StringComparison.OrdinalIgnoreCase));

    private static string ClassifyPartition(string gpt, string mbr, bool isSystem, bool isBoot)
    {
        var guid = gpt.Trim().Trim('{', '}').ToLowerInvariant();
        if (guid == DiskPartition.EspGptType) return "System";
        if (guid == DiskPartition.MsrGptType) return "Reserved";
        if (guid == DiskPartition.RecoveryGptType) return "Recovery";
        if (!string.IsNullOrWhiteSpace(gpt)) return "Basic";
        if (isSystem || isBoot) return "System";
        return "Basic";
    }

    private static string BusTypeName(int value) => value switch
    {
        1 => "SCSI",
        2 => "ATAPI",
        3 => "ATA",
        4 => "IEEE1394",
        5 => "SSA",
        6 => "Fibre Channel",
        7 => "USB",
        8 => "RAID",
        9 => "iSCSI",
        10 => "SAS",
        11 => "SATA",
        12 => "SD",
        13 => "MMC",
        14 => "Virtual",
        15 => "File Backed Virtual",
        16 => "Storage Spaces",
        17 => "NVMe",
        18 => "SCM",
        19 => "UFS",
        _ => "Unknown"
    };

    private static string PartitionStyleName(int value) => value switch
    {
        1 => "MBR",
        2 => "GPT",
        _ => "RAW"
    };

    private static string ToStr(ManagementBaseObject obj, string name)
    {
        var value = obj.Properties[name]?.Value;
        if (value is null) return "";
        if (value is Array array)
            return string.Join(", ", array.Cast<object>()
                .Select(v => Convert.ToString(v, CultureInfo.InvariantCulture) ?? ""));
        return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
    }

    private static long ToLong(ManagementBaseObject obj, string name)
    {
        var value = obj.Properties[name]?.Value;
        if (value is null) return 0;
        try { return Convert.ToInt64(value, CultureInfo.InvariantCulture); }
        catch { return 0; }
    }

    private static int ToInt(ManagementBaseObject obj, string name)
    {
        long value = ToLong(obj, name);
        return value is > int.MaxValue or < int.MinValue ? 0 : (int)value;
    }

    private static bool ToBool(ManagementBaseObject obj, string name)
    {
        var value = obj.Properties[name]?.Value;
        if (value is null) return false;
        try { return Convert.ToBoolean(value, CultureInfo.InvariantCulture); }
        catch { return false; }
    }

    private static char ToLetter(ManagementBaseObject obj, string name)
    {
        var value = obj.Properties[name]?.Value;
        try
        {
            if (value is char c) return char.ToUpperInvariant(c);
            if (value is string s && s.Length > 0 && char.IsLetter(s[0]))
                return char.ToUpperInvariant(s[0]);
            if (value is not null)
            {
                int code = Convert.ToInt32(value, CultureInfo.InvariantCulture);
                if (code is >= 'A' and <= 'Z') return (char)code;
            }
        }
        catch { }
        return '\0';
    }

    private sealed record WmiDisk(
        int Number,
        string Model,
        string Serial,
        long Size,
        int SectorSize,
        string Style,
        string Guid,
        string Signature,
        bool IsBoot,
        bool IsSystem,
        bool IsOffline,
        bool IsReadOnly,
        string BusType);
}
