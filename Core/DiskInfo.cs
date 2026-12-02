using NtfsRescue.Util;

namespace NtfsRescue.Core;

public sealed class DiskInfo
{
    public int Number;
    public string Model = "";
    public string Serial = "";
    public string BusType = "";
    public string PartitionStyle = "";
    public string Guid = "";
    public string Signature = "";
    public string Health = "";
    public string Status = "";
    public long Size;
    public int SectorSize = 512;
    public bool IsBoot;
    public bool IsSystem;
    public bool IsOffline;
    public bool IsReadOnly;
    public bool AtaSecurityEnabled;
    public bool AtaSecurityLocked;
    public string AtaSecurityState = "";

    /// <summary>Filesystémy rozpoznané na partíciách tohto disku.</summary>
    public readonly List<FileSystemKind> FileSystems = new();

    public bool IsCurrentSystem => IsSystem || IsBoot;
    public bool IsVirtualOrRaid => IsVirtualBusType(BusType);
    public bool HasBitLocker => FileSystems.Contains(FileSystemKind.BitLocker);
    public bool HasEncryptedVolume => FileSystems.Any(f => f.IsEncrypted());
    public bool HasUnsupportedFileSystem => FileSystems.Any(f => f.IsUnsupported());

    public string EncryptedVolumes => string.Join(", ", FileSystems
        .Where(f => f.IsEncrypted())
        .Select(f => f.ToSlovak())
        .Distinct());

    public string UnsupportedFileSystems => string.Join(", ", FileSystems
        .Where(f => f.IsUnsupported())
        .Select(f => f.ToSlovak())
        .Distinct());

    /// <summary>Oprava povrchu zápisom je pri tomto disku nebezpečná alebo nemožná.</summary>
    public bool IsWriteProtectedForSurface =>
        AppState.SafeMode || IsCurrentSystem || IsVirtualOrRaid || IsReadOnly ||
        AtaSecurityEnabled || AtaSecurityLocked ||
        FileSystems.Any(f => f.IsProtectedFromWrite());

    public static bool IsVirtualBusType(string busType)
        => !string.IsNullOrWhiteSpace(busType) &&
           (busType.Contains("Virtual", StringComparison.OrdinalIgnoreCase) ||
            busType.Contains("RAID", StringComparison.OrdinalIgnoreCase) ||
            busType.Contains("Spaces", StringComparison.OrdinalIgnoreCase) ||
            busType.Contains("Storage", StringComparison.OrdinalIgnoreCase) ||
            busType.Contains("File Backed", StringComparison.OrdinalIgnoreCase) ||
            busType.Contains("iSCSI", StringComparison.OrdinalIgnoreCase));

    public string Display
    {
        get
        {
            var extra = new List<string>();
            if (SectorSize == 4096) extra.Add("4Kn");
            if (IsVirtualOrRaid) extra.Add("virtuálny/RAID");
            if (EncryptedVolumes.Length > 0) extra.Add(EncryptedVolumes);
            if (AtaSecurityEnabled || AtaSecurityLocked) extra.Add("ATA Security");
            if (UnsupportedFileSystems.Length > 0) extra.Add(UnsupportedFileSystems);
            var suffix = extra.Count > 0 ? "  ·  " + string.Join("  ·  ", extra) : "";

            return
                $"Disk {Number} · {Model} · {Fmt.Bytes(Size)} · " +
                $"{(string.IsNullOrWhiteSpace(PartitionStyle) ? "?" : PartitionStyle)} · {BusType}" +
                (IsCurrentSystem ? " · SYSTÉMOVÝ" : "") + suffix;
        }
    }

    public override string ToString() => Display;
}

public static class DiskInfoCatalog
{
    public static async Task<List<DiskInfo>> LoadAsync(CancellationToken ct)
    {
        var doc = await Ps.RunJsonAsync(
            "Get-Disk -ErrorAction SilentlyContinue | Select-Object Number,FriendlyName,SerialNumber,BusType," +
            "PartitionStyle,Guid,Signature,HealthStatus,OperationalStatus,Size,LogicalSectorSize," +
            "IsBoot,IsSystem,IsOffline,IsReadOnly " +
            "| ConvertTo-Json -Compress",
            ct, 30000).ConfigureAwait(false);

        var list = new List<DiskInfo>();
        if (doc is not null)
        {
            foreach (var obj in Ps.Objects(doc))
            {
                int sector = Ps.Int(obj, "LogicalSectorSize");
                if (sector is not (512 or 1024 or 2048 or 4096)) sector = 512;

                var disk = new DiskInfo
                {
                    Number = Ps.Int(obj, "Number"),
                    Model = Ps.Str(obj, "FriendlyName"),
                    Serial = Ps.Str(obj, "SerialNumber"),
                    BusType = Ps.Str(obj, "BusType"),
                    PartitionStyle = Ps.Str(obj, "PartitionStyle"),
                    Guid = Ps.Str(obj, "Guid"),
                    Signature = Ps.Str(obj, "Signature"),
                    Health = Ps.Str(obj, "HealthStatus"),
                    Status = Ps.Str(obj, "OperationalStatus"),
                    Size = Ps.Long(obj, "Size"),
                    SectorSize = sector,
                    IsBoot = Ps.Bool(obj, "IsBoot"),
                    IsSystem = Ps.Bool(obj, "IsSystem"),
                    IsOffline = Ps.Bool(obj, "IsOffline"),
                    IsReadOnly = Ps.Bool(obj, "IsReadOnly")
                };
                if (disk.Number >= 0 && disk.Size > 0) list.Add(disk);
            }
        }

        if (list.Count == 0)
        {
            var partitions = await DiskCatalog.LoadAllAsync(ct, identifyUsb: false).ConfigureAwait(false);
            foreach (var group in partitions.GroupBy(p => p.DiskNumber))
            {
                var first = group.First();
                list.Add(new DiskInfo
                {
                    Number = first.DiskNumber,
                    Model = first.Model,
                    Serial = first.Serial,
                    BusType = first.BusType,
                    PartitionStyle = first.PartitionStyle,
                    Guid = first.DiskGuid,
                    Signature = first.DiskSignature,
                    Size = first.DiskSize,
                    SectorSize = first.SectorSize,
                    IsBoot = first.DiskIsBoot,
                    IsSystem = first.DiskIsSystem,
                    IsOffline = first.DiskIsOffline,
                    IsReadOnly = first.DiskIsReadOnly
                });
            }
        }

        // Get-Disk vie disk vynechať (prázdny, RAW, offline). Doplníme ho
        // z Win32_DiskDrive, aby sa dal vybrať a aby sa mu načítal SMART.
        var physical = await PhysicalDiskCatalog.LoadAsync(ct).ConfigureAwait(false);
        foreach (var p in physical.Values)
        {
            if (p.Size <= 0) continue;
            if (list.Any(d => d.Number == p.Number)) continue;
            list.Add(new DiskInfo
            {
                Number = p.Number,
                Model = p.Model,
                Serial = p.Serial,
                BusType = p.Bus,
                Size = p.Size,
                SectorSize = p.SectorSize
            });
        }

        list.Sort((a, b) => a.Number.CompareTo(b.Number));

        var identifyTasks = list
            .Where(d => d.BusType.Contains("USB", StringComparison.OrdinalIgnoreCase))
            .Select(d => Task.Run(() =>
            {
                var info = AtaSmart.ReadIdentifyInfo(d.Number, 3000, d.Model);
                if (info is not null)
                    return (Disk: d, Info: info, Inquiry: ((string Serial, string Model)?)null);
                return (Disk: d, Info: (AtaIdentifyInfo?)null,
                    Inquiry: AtaSmart.ReadInquiry(d.Number));
            }))
            .ToArray();
        if (identifyTasks.Length > 0)
        {
            await Task.WhenAny(Task.WhenAll(identifyTasks), Task.Delay(3500)).ConfigureAwait(false);
            foreach (var task in identifyTasks)
            {
                if (!task.IsCompletedSuccessfully) continue;
                var (disk, info, inquiry) = task.Result;
                if (info is not null)
                {
                    if (!string.IsNullOrWhiteSpace(info.Model)) disk.Model = info.Model;
                    if (!string.IsNullOrWhiteSpace(info.Serial)) disk.Serial = info.Serial;
                    disk.AtaSecurityEnabled = info.SecurityEnabled;
                    disk.AtaSecurityLocked = info.SecurityLocked;
                    disk.AtaSecurityState = info.SecurityText;
                    continue;
                }
                if (inquiry is not { } id) continue;
                if (!string.IsNullOrWhiteSpace(id.Model)) disk.Model = id.Model;
                if (!string.IsNullOrWhiteSpace(id.Serial)) disk.Serial = id.Serial;
            }
        }

        await AttachFileSystemsAsync(list, ct).ConfigureAwait(false);
        return list;
    }

    /// <summary>
    /// Doplní k diskom rozpoznané filesystémy, aby UI vedelo označiť
    /// BitLocker, ReFS a cudzie systémy ešte pred spustením zápisu.
    /// </summary>
    private static async Task AttachFileSystemsAsync(List<DiskInfo> list, CancellationToken ct)
    {
        if (list.Count == 0) return;
        try
        {
            var partitions = await DiskCatalog.LoadAllAsync(ct, identifyUsb: false)
                .ConfigureAwait(false);
            var byDisk = partitions
                .Where(p => !p.IsImage)
                .GroupBy(p => p.DiskNumber)
                .ToDictionary(g => g.Key, g => g.ToList());

            foreach (var disk in list)
            {
                if (!byDisk.TryGetValue(disk.Number, out var parts)) continue;
                foreach (var part in parts)
                {
                    if (part.FileSystem is FileSystemKind.Unknown or FileSystemKind.Raw)
                        continue;
                    if (!disk.FileSystems.Contains(part.FileSystem))
                        disk.FileSystems.Add(part.FileSystem);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn("Nepodarilo sa zistiť filesystémy diskov: " + ex.Message);
        }
    }
}
