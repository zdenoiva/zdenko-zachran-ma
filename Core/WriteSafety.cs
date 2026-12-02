using NtfsRescue.Util;

namespace NtfsRescue.Core;

public enum WriteIntent
{
    SurfaceRepair,
    Erase
}

public sealed record WriteSafetyDecision(bool Allowed, bool NeedsExtraConfirmation, string Reason)
{
    public static readonly WriteSafetyDecision Ok = new(true, false, "");
}

/// <summary>
/// Posledná kontrola pred zápisom do surových sektorov. Chráni BitLocker,
/// LUKS, ReFS a cudzie filesystémy, virtuálne disky, RAID a Storage Spaces.
/// </summary>
public static class WriteSafety
{
    public static bool IsVirtualOrRaid(string busType) => DiskInfo.IsVirtualBusType(busType);

    public static async Task<WriteSafetyDecision> CheckAsync(DiskInfo disk, WriteIntent intent,
        CancellationToken ct)
    {
        if (AppState.SafeMode)
            return Block("PowerShell je na tomto PC zablokovaný. Aplikácia beží v obmedzenom " +
                         "režime len na čítanie; oprava zápisom a vymazanie disku nie sú dostupné.");

        if (disk.IsCurrentSystem)
            return Block("Toto je aktuálny systémový disk. Zápis do jeho sektorov je zablokovaný.");

        var appDisk = VolumeMapper.GetDiskNumberForPath(Environment.ProcessPath ?? "");
        if (appDisk >= 0 && appDisk == disk.Number)
            return Block("Program beží z tohto disku. Spustite ho z iného disku.");

        if (disk.IsVirtualOrRaid)
            return Block($"Disk {disk.Number} je virtuálny, RAID alebo Storage Spaces " +
                         $"({disk.BusType}). Zápis do neho je zablokovaný, aby sa nepoškodilo pole.");

        if (disk.IsReadOnly)
            return Block($"Disk {disk.Number} je len na čítanie. Najprv ho odomknite v Správe diskov.");

        if (intent == WriteIntent.SurfaceRepair &&
            (disk.AtaSecurityEnabled || disk.AtaSecurityLocked))
            return Block($"Disk má zapnuté ATA Security ({disk.AtaSecurityState}). " +
                         "Oprava povrchu zápisom je zablokovaná, aby sa nepoškodili dáta.");

        List<DiskPartition> parts;
        try
        {
            parts = (await DiskCatalog.LoadAllAsync(ct, identifyUsb: false).ConfigureAwait(false))
                .Where(p => p.DiskNumber == disk.Number && !p.IsImage)
                .ToList();
        }
        catch (Exception ex)
        {
            Log.Warn($"Kontrola filesystémov disku {disk.Number} zlyhala: {ex.Message}");
            return Block("Nepodarilo sa overiť filesystémy disku, preto je zápis z bezpečnostných " +
                         "dôvodov zablokovaný. Skúste načítať disky znova.");
        }

        var encrypted = parts.Select(p => p.FileSystem)
            .Where(f => f.IsEncrypted())
            .Distinct()
            .ToList();
        var unsupported = parts.Select(p => p.FileSystem)
            .Where(f => f.IsUnsupported())
            .Distinct()
            .ToList();

        if (intent == WriteIntent.SurfaceRepair)
        {
            if (encrypted.Count > 0)
                return Block($"Disk obsahuje šifrovaný zväzok ({Names(encrypted)}). " +
                             "Oprava povrchu zápisom je zablokovaná, aby sa nepoškodili dáta. " +
                             "Odomknite alebo odšifrujte zväzok a skúste znova.");

            if (unsupported.Count > 0)
                return Block($"Disk obsahuje nepodporovaný súborový systém ({Names(unsupported)}). " +
                             "Oprava povrchu zápisom je zablokovaná; program ho nevie bezpečne " +
                             "overiť. Môžete spustiť kontrolu povrchu len na čítanie.");
        }
        else if (encrypted.Count > 0 || unsupported.Count > 0)
        {
            var names = Names(encrypted.Concat(unsupported));
            return new WriteSafetyDecision(true, true,
                $"Disk obsahuje {names}. Vymazanie prepíše aj tento zväzok; " +
                "jeho dáta sa už nedajú obnoviť.");
        }
        else if (disk.AtaSecurityEnabled || disk.AtaSecurityLocked)
        {
            return new WriteSafetyDecision(true, true,
                $"Disk má zapnuté ATA Security ({disk.AtaSecurityState}). " +
                "Vymazanie môže zlyhať alebo poškodiť šifrovanie disku.");
        }

        return WriteSafetyDecision.Ok;
    }

    /// <summary>Text pre UI, keď je povrchová oprava zablokovaná.</summary>
    public static string DescribeSurfaceBlock(DiskInfo disk)
    {
        if (AppState.SafeMode)
            return "PowerShell je zablokovaný – obmedzený režim len na čítanie. " +
                   "Skenovanie funguje, oprava zápisom nie je dostupná.";
        if (disk.IsCurrentSystem)
            return "Aktuálny systémový disk: kontrola povrchu je povolená len na čítanie; oprava zápisom je zablokovaná.";
        if (disk.IsVirtualOrRaid)
            return $"Virtuálny disk / RAID / Storage Spaces ({disk.BusType}): oprava zápisom je zablokovaná.";
        if (disk.IsReadOnly)
            return "Disk je len na čítanie: oprava zápisom je zablokovaná.";
        if (disk.AtaSecurityEnabled || disk.AtaSecurityLocked)
            return $"Disk má zapnuté ATA Security ({disk.AtaSecurityState}): oprava zápisom je zablokovaná.";
        if (disk.HasEncryptedVolume)
            return $"Disk obsahuje šifrovaný zväzok ({disk.EncryptedVolumes}): oprava zápisom je zablokovaná.";
        if (disk.HasUnsupportedFileSystem)
            return $"Disk obsahuje nepodporovaný súborový systém ({disk.UnsupportedFileSystems}): " +
                   "oprava zápisom je zablokovaná, skenovanie je len na čítanie.";
        return "";
    }

    private static string Names(IEnumerable<FileSystemKind> kinds)
        => string.Join(", ", kinds.Select(f => f.ToSlovak()).Distinct());

    private static WriteSafetyDecision Block(string reason) => new(false, false, reason);
}
