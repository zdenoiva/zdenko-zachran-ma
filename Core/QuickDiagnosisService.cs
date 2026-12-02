using NtfsRescue.Core;
using NtfsRescue.Core.Fat32;
using NtfsRescue.Repair;
using NtfsRescue.Util;

namespace NtfsRescue.Core;

public enum DiagnosisSeverity
{
    Ok,
    Info,
    Warning,
    Critical
}

public enum RecommendedAction
{
    CopyFiles,
    Repair,
    DeepScan,
    RestoreBoot,
    RestoreFat,
    AssignLetter,
    TryNtfs,
    TryFat32,
    SurfaceScan,
    RecoverUnstable,
    CreatePartition
}

public sealed class QuickDiagnosisReport
{
    public DiskPartition Partition = null!;
    public FileSystemKind FileSystem;
    public DiagnosisSeverity Severity;
    public string Title = "";
    public string Details = "";
    public string SmartText = "";
    public bool SmartAlert;
    public bool SmartAvailable;
    public SmartInfo? Smart;
    public QuickReadResult? ReadTest;
    public readonly List<RecommendedAction> Actions = new();
    public readonly List<RecommendedAction> DisabledActions = new();
    public bool HasLetter;
    public bool BootFromBackup;
    public bool NtfsReadable;
    public bool FatBootValid;
    public bool FatBackupValid;
    public bool Fat1Valid;
    public bool Fat2Valid;
}

public static class QuickDiagnosisService
{
    public static async Task<QuickDiagnosisReport> RunAsync(DiskPartition partition, CancellationToken ct)
    {
        return await Task.Run(() => Diagnose(partition, ct), ct).ConfigureAwait(false);
    }

    private static QuickDiagnosisReport Diagnose(DiskPartition partition, CancellationToken ct)
    {
        var report = new QuickDiagnosisReport
        {
            Partition = partition,
            FileSystem = partition.FileSystem,
            HasLetter = partition.HasLetter
        };

        if (partition.IsImage)
        {
            report.SmartText = "S.M.A.R.T: obraz – nedostupné";
            report.SmartAvailable = false;
        }
        else if (partition.DiskNumber >= 0)
        {
            var smartWatch = System.Diagnostics.Stopwatch.StartNew();
            var smart = SmartInfoService.Query(partition.DiskNumber, ct,
                partition.IsWholeDisk ? 3000 : 8000, partition.Model);
            Log.Info($"Diagnostika {partition.Display}: S.M.A.R.T. {smartWatch.ElapsedMilliseconds} ms");
            bool virtualDisk = partition.BusType.Contains("Virtual", StringComparison.OrdinalIgnoreCase) ||
                               smart.Interface.Contains("Virtual", StringComparison.OrdinalIgnoreCase);
            bool hasFilesystem = partition.FileSystem
                is FileSystemKind.Ntfs or FileSystemKind.Fat32 or FileSystemKind.ExFat;
            // Pri celom disku bez partície nemá čítanie veľký zmysel a môže zdržať.
            bool skipRead = partition.IsWholeDisk && !hasFilesystem;
            if (partition.DiskSize > 0 && !virtualDisk && !skipRead)
            {
                var readWatch = System.Diagnostics.Stopwatch.StartNew();
                var quickRead = QuickReadTest.Run(partition.DiskNumber, partition.DiskSize,
                    smart.MediaType, smart.Interface, ct, partition.SectorSize);
                Log.Info($"Diagnostika {partition.Display}: rýchly test čítania " +
                         $"{readWatch.ElapsedMilliseconds} ms ({quickRead.Rating})");
                smart.ReadTestRan = quickRead.Ran;
                smart.ReadTestMbPerSecond = quickRead.MbPerSecond;
                smart.ReadTestWorstMs = quickRead.WorstMs;
                smart.ReadTestErrors = quickRead.Errors;
                smart.ReadTestTimedOut = quickRead.TimedOut;
                smart.ReadTestRating = quickRead.Rating;
                smart.ReadTestSummary = quickRead.Summary;
                report.ReadTest = quickRead;
                if (quickRead.Ran) SmartInfoService.ComposeDisplay(smart);
            }
            report.Smart = smart;
            report.SmartText = smart.DisplayText;
            report.SmartAlert = smart.HasAlert;
            report.SmartAvailable = smart.Available;
        }

        if (partition.FileSystem == FileSystemKind.BitLocker)
        {
            report.Severity = DiagnosisSeverity.Info;
            report.Title = "BitLocker — šifrovaný zväzok";
            report.Details =
                "Windows tento zväzok odomyká pri štarte, preto v ňom vidí NTFS. " +
                "Program čítaním surového disku vidí len zašifrované dáta — preto sa " +
                "zväzok nesprávne zobrazil ako RAW.\n\n" +
                "Neopravujte NTFS/FAT32: na zašifrovanom zväzku to nemá zmysel a mohlo by " +
                "poškodiť dáta. Ak potrebujete záchranu, odomknite BitLocker vo Windows " +
                "(heslom alebo recovery kľúčom) a pracujte s odomknutým zväzkom.";
            report.Actions.Add(RecommendedAction.SurfaceScan);
        }
        else if (partition.FileSystem.IsUnsupported())
        {
            DiagnoseUnsupported(partition, report);
        }
        else if (partition.IsWholeDisk &&
            partition.FileSystem is FileSystemKind.Raw or FileSystemKind.Unknown)
        {
            DiagnoseEmptyDisk(partition, report);
        }
        else
        {
            switch (partition.FileSystem)
            {
                case FileSystemKind.Ntfs:
                    DiagnoseNtfs(partition, report, ct);
                    break;
                case FileSystemKind.Fat32:
                    DiagnoseFat32(partition, report, ct);
                    break;
                case FileSystemKind.ExFat:
                    report.Severity = DiagnosisSeverity.Info;
                    report.Title = "exFAT – zatiaľ nepodporované";
                    report.Details = "Táto verzia vie čítať a opravovať NTFS a FAT32. " +
                                     "exFAT je rozpoznaný, ale záchrana preň zatiaľ nie je implementovaná.";
                    break;
                default:
                    DiagnoseRaw(report);
                    break;
            }
        }

        if (partition.FileSystem != FileSystemKind.BitLocker &&
            !partition.FileSystem.IsProtectedFromWrite() &&
            !WriteSafety.IsVirtualOrRaid(partition.BusType) &&
            report.Smart is { } recoverySmart &&
            (recoverySmart.PendingSectors > 0 || recoverySmart.UncorrectableSectors > 0) &&
            !recoverySmart.Nvme &&
            !recoverySmart.MediaType.Contains("SSD", StringComparison.OrdinalIgnoreCase))
        {
            int index = report.Actions.IndexOf(RecommendedAction.CopyFiles);
            if (index >= 0)
                report.Actions.Insert(index + 1, RecommendedAction.RecoverUnstable);
            else
                report.Actions.Add(RecommendedAction.RecoverUnstable);

            if (partition.IsSystem ||
                VolumeMapper.GetDiskNumberForPath(Environment.ProcessPath ?? "") ==
                partition.DiskNumber)
                report.DisabledActions.Add(RecommendedAction.RecoverUnstable);

            report.Details +=
                "\n\nZáchrana z nestabilných sektorov prejde celý disk (najprv len čítanie), " +
                "nájde nestabilné alebo nečitateľné sektory, čitateľné dáta uloží a zapíše " +
                "späť, aby ich disk preradil. Nečitateľné sektory prepíše nulami — ich dáta " +
                "sa nedajú zachrániť. Predtým skopírujte dôležité súbory.";
        }

        if (report.Smart is { } smartInfo)
        {
            var advice = SmartInfoService.BuildAdvice(smartInfo);
            if (advice.Count > 0)
                report.Details += "\n\n" + string.Join("\n", advice);
        }

        if (report.ReadTest is { Ran: true } read &&
            read.Rating is QuickReadRating.Bad or QuickReadRating.Caution)
        {
            report.Actions.Add(RecommendedAction.SurfaceScan);
            if (report.Severity == DiagnosisSeverity.Ok)
                report.Severity = DiagnosisSeverity.Warning;
        }

        if (!report.SmartAvailable &&
            (WriteSafety.IsVirtualOrRaid(partition.BusType) ||
             WriteSafety.IsVirtualOrRaid(report.Smart?.Interface ?? "")))
        {
            report.SmartText = "S.M.A.R.T: nedostupný – disk je za RAID/VMD/Storage Spaces radičom. " +
                               "Per-disk S.M.A.R.T. nie je dostupný.";
            report.Details +=
                "\n\nS.M.A.R.T. pre tento disk nie je dostupný, pretože je za RAID/VMD/Storage Spaces " +
                "radičom. Program preto neponúka falošnú opravu ani vymazanie; použite nástroj výrobcu " +
                "alebo správcu RAID radiča.";
        }

        if (!PowerShellProbe.IsAvailable)
        {
            void Disable(RecommendedAction action)
            {
                if (report.Actions.Contains(action) && !report.DisabledActions.Contains(action))
                    report.DisabledActions.Add(action);
            }

            Disable(RecommendedAction.RecoverUnstable);
            Disable(RecommendedAction.CreatePartition);
            Disable(RecommendedAction.AssignLetter);

            report.Details +=
                "\n\nObmedzený režim: Windows PowerShell je zablokovaný. Čítanie, diagnostika, " +
                "skenovanie a záchrana súborov fungujú; oprava zápisom, vymazanie disku a " +
                "vytvorenie partície nie sú dostupné.";
        }

        return report;
    }

    private static void DiagnoseNtfs(DiskPartition partition, QuickDiagnosisReport report,
        CancellationToken ct)
    {
        try
        {
            using var disk = partition.OpenDisk();
            var volume = NtfsVolume.Open(disk, partition.Offset, partition.Length);
            report.NtfsReadable = true;
            report.BootFromBackup = volume.BootFromBackup;

            var root = volume.ReadRecordCached(5);
            bool rootOk = root is { IsDirectory: true };

            string details = $"Boot sector: {(volume.PrimaryBoot?.IsValid == true ? "OK" : "poškodený")}\n" +
                             $"$MFT: {volume.TotalRecords:N0} záznamov\n" +
                             $"Koreňový adresár: {(rootOk ? "OK" : "poškodený")}";

            if (partition.IsImage)
            {
                report.Severity = DiagnosisSeverity.Ok;
                report.Title = "Obraz: NTFS je čitateľný";
                report.Details = details + "\n\nObraz je len na čítanie. Môžete rovno záchranu súborov alebo hĺbkový sken.";
                report.Actions.Add(RecommendedAction.CopyFiles);
                report.Actions.Add(RecommendedAction.DeepScan);
                return;
            }

            VolumeEntry? fresh = null;
            bool? dirty = null;
            if (partition.HasLetter)
            {
                fresh = VolumeCatalog.GetOneAsync(partition.Letter, ct).GetAwaiter().GetResult();
                dirty = DiagnosticsService.QueryDirtyAsync(partition.Letter, null, ct).GetAwaiter().GetResult();
                if (fresh is not null)
                    details += $"\nWindows: {fresh.Health} / {fresh.Status}" +
                               (string.IsNullOrWhiteSpace(fresh.FileSystem) ? " / nenamontovaný" : "");
                if (dirty.HasValue)
                    details += $"\nDirty bit: {(dirty.Value ? "Dirty" : "čistý")}";
            }

            if (report.BootFromBackup)
            {
                report.Severity = DiagnosisSeverity.Warning;
                report.Title = "NTFS boot sector je poškodený, záloha je v poriadku";
                report.Details = details + "\n\nNajprv obnovte boot sector zo zálohy.";
                report.Actions.Add(RecommendedAction.RestoreBoot);
                report.Actions.Add(RecommendedAction.CopyFiles);
                report.Actions.Add(RecommendedAction.Repair);
                return;
            }

            if (!partition.HasLetter)
            {
                report.Severity = DiagnosisSeverity.Warning;
                report.Title = "NTFS je čitateľné, ale chýba mu písmeno";
                report.Details = details + "\n\nOprava sa pokúsi priradiť dočasné písmeno.";
                report.Actions.Add(RecommendedAction.CopyFiles);
                report.Actions.Add(RecommendedAction.Repair);
                report.Actions.Add(RecommendedAction.DeepScan);
                return;
            }

            bool mounted = fresh is not null &&
                           !string.IsNullOrWhiteSpace(fresh.FileSystem) &&
                           fresh.Size > 0;
            bool accessible = Directory.Exists($"{partition.DriveLetter}:\\");

            if (!mounted || !accessible)
            {
                report.Severity = DiagnosisSeverity.Warning;
                report.Title = mounted
                    ? "NTFS je namontované, ale prístup je zamietnutý"
                    : "NTFS je čitateľné, ale Windows volume nenamontoval";
                report.Details = details +
                    "\n\nchkdsk môže byť čistý, ale Windows stále hlási Access Denied. " +
                    "Oprava automaticky skúsi volume odpojiť a znova pripojiť; ak treba, obnoví ACL na koreni.";
                report.Actions.Add(RecommendedAction.CopyFiles);
                report.Actions.Add(RecommendedAction.Repair);
                return;
            }

            if (!VolumeAccessFixer.HasUserAccess(partition.Letter))
            {
                report.Severity = DiagnosisSeverity.Warning;
                report.Title = "NTFS je namontované, ale ACL blokuje bežného používateľa";
                report.Details = details +
                    "\n\nKoreň disku má oprávnenia len pre SYSTEM a Administrators. " +
                    "Oprava ich automaticky obnoví (takeown + icacls).";
                report.Actions.Add(RecommendedAction.CopyFiles);
                report.Actions.Add(RecommendedAction.Repair);
                return;
            }

            if (dirty == true)
            {
                report.Severity = DiagnosisSeverity.Warning;
                report.Title = "NTFS je čitateľné, ale volume je označený ako dirty";
                report.Details = details +
                    "\n\nWindows hlási, že volume potrebuje opravu (dirty bit). " +
                    "Obsah je stále čitateľný, preto najprv skopírujte dôležité súbory a potom spustite opravu (chkdsk).";
                report.Actions.Add(RecommendedAction.CopyFiles);
                report.Actions.Add(RecommendedAction.Repair);
                report.Actions.Add(RecommendedAction.DeepScan);
                return;
            }

            if (fresh?.IsProblem == true)
            {
                report.Severity = DiagnosisSeverity.Warning;
                report.Title = "NTFS je čitateľné, ale Windows hlási problém";
                var state = string.Join(" / ", new[] { fresh.Health, fresh.Status }
                    .Where(s => !string.IsNullOrWhiteSpace(s) && s != "Healthy"));
                report.Details = details +
                    (string.IsNullOrWhiteSpace(state) ? "" : "\n\nStav Windows: " + state) +
                    "\n\nNajprv skopírujte dôležité súbory a potom spustite opravu.";
                report.Actions.Add(RecommendedAction.CopyFiles);
                report.Actions.Add(RecommendedAction.Repair);
                report.Actions.Add(RecommendedAction.DeepScan);
                return;
            }

            report.Severity = DiagnosisSeverity.Ok;
            report.Title = "NTFS vyzerá čitateľne";
            report.Details = details + "\n\nAk Windows napriek tomu nevidí obsah, skúste opravu.";
            report.Actions.Add(RecommendedAction.CopyFiles);
            report.Actions.Add(RecommendedAction.Repair);
            report.Actions.Add(RecommendedAction.DeepScan);
        }
        catch (Exception ex)
        {
            report.NtfsReadable = false;
            report.Severity = DiagnosisSeverity.Critical;
            report.Title = "NTFS štruktúru sa nepodarilo prečítať";
            report.Details = "Windows volume je zablokovaný alebo je poškodené $MFT.\n\n" + ex.Message;
            report.Actions.Add(RecommendedAction.CopyFiles);
            report.Actions.Add(RecommendedAction.DeepScan);
            report.Actions.Add(RecommendedAction.Repair);
        }
    }

    private static void DiagnoseFat32(DiskPartition partition, QuickDiagnosisReport report,
        CancellationToken ct)
    {
        try
        {
            var diag = Fat32RepairService.Diagnose(partition, ct);
            report.FatBootValid = diag.BootValid;
            report.FatBackupValid = diag.BackupValid;
            report.Fat1Valid = diag.Fat1Valid;
            report.Fat2Valid = diag.Fat2Valid;

            string details = $"Boot sector: {(diag.BootValid ? "OK" : diag.PrimaryError)}\n" +
                             $"Záložný boot: {(diag.BackupValid ? "OK" : diag.BackupError)}\n" +
                             $"FAT1: {(diag.Fat1Valid ? "OK" : "poškodená")}\n" +
                             $"FAT2: {(diag.Fat2Valid ? "OK" : "poškodená")}\n" +
                             $"Root: {(diag.RootReadable ? "čitateľný" : "nečitateľný")}";

            if (partition.IsImage)
            {
                report.Severity = diag.RootReadable ? DiagnosisSeverity.Ok : DiagnosisSeverity.Warning;
                report.Title = "Obraz: FAT32 je čitateľná";
                report.Details = details + "\n\nObraz je len na čítanie. Môžete rovno záchranu súborov.";
                report.Actions.Add(RecommendedAction.CopyFiles);
                return;
            }

            if (!diag.BootValid && diag.BackupValid)
            {
                report.Severity = DiagnosisSeverity.Warning;
                report.Title = "FAT32 boot sector je poškodený, záloha je v poriadku";
                report.Details = details + "\n\nOdporúčam obnoviť boot sector zo zálohy (sektor 6).";
                report.Actions.Add(RecommendedAction.RestoreBoot);
                report.Actions.Add(RecommendedAction.CopyFiles);
                report.Actions.Add(RecommendedAction.Repair);
                return;
            }

            if (diag.Fat1Valid == false && diag.Fat2Valid)
            {
                report.Severity = DiagnosisSeverity.Warning;
                report.Title = "FAT1 je poškodená, FAT2 vyzerá použiteľne";
                report.Details = details + "\n\nFAT1 sa dá obnoviť z FAT2. Predtým sa uloží záloha.";
                report.Actions.Add(RecommendedAction.RestoreFat);
                report.Actions.Add(RecommendedAction.CopyFiles);
                report.Actions.Add(RecommendedAction.Repair);
                return;
            }

            if (!diag.BootValid && !diag.BackupValid)
            {
                report.Severity = DiagnosisSeverity.Critical;
                report.Title = "FAT32 boot sector je poškodený";
                report.Details = details + "\n\nBez boot sectoru treba hĺbkovú záchranu alebo obnovu zálohy.";
                report.Actions.Add(RecommendedAction.CopyFiles);
                report.Actions.Add(RecommendedAction.Repair);
                return;
            }

            if (!partition.HasLetter)
            {
                report.Severity = DiagnosisSeverity.Warning;
                report.Title = "FAT32 je čitateľná, ale chýba jej písmeno";
                report.Details = details + "\n\nProgram môže priradiť dočasné písmeno a obnoviť prístup.";

            }

            var fresh = VolumeCatalog.GetOneAsync(partition.Letter, ct).GetAwaiter().GetResult();
            bool mounted = fresh is not null &&
                           !string.IsNullOrWhiteSpace(fresh.FileSystem) &&
                           fresh.Size > 0;
            bool accessible = Directory.Exists($"{partition.DriveLetter}:\\");
            if (!mounted || !accessible)
            {
                report.Severity = DiagnosisSeverity.Warning;
                report.Title = mounted
                    ? "FAT32 je namontovaná, ale prístup je zamietnutý"
                    : "FAT32 je čitateľná, ale Windows volume nenamontoval";
                report.Details = details + "\n\nWindows hlási Access Denied. Program skúsi volume odpojiť a znova pripojiť.";

            }

            report.Severity = diag.RootReadable ? DiagnosisSeverity.Ok : DiagnosisSeverity.Warning;
            report.Title = diag.RootReadable ? "FAT32 vyzerá čitateľne" : "FAT32 má problém s root adresárom";
            report.Details = details;
            report.Actions.Add(RecommendedAction.CopyFiles);
            report.Actions.Add(RecommendedAction.Repair);
        }
        catch (Exception ex)
        {
            report.Severity = DiagnosisSeverity.Critical;
            report.Title = "FAT32 sa nedá prečítať";
            report.Details = ex.Message;
            report.Actions.Add(RecommendedAction.CopyFiles);
            report.Actions.Add(RecommendedAction.Repair);
        }
    }

    private static void DiagnoseUnsupported(DiskPartition partition, QuickDiagnosisReport report)
    {
        var name = partition.FileSystem.ToSlovak();
        report.Severity = DiagnosisSeverity.Warning;
        report.Title = $"{name} – nepodporovaný súborový systém";
        report.Details =
            $"Na zväzku som rozpoznal {name}. Táto verzia vie opravovať a zachraňovať " +
            "súbory len z NTFS a FAT32.\n\n" +
            $"Oprava {name} ani zápis do neho nie je dostupný. Môžete spustiť kontrolu povrchu " +
            "len na čítanie; oprava vadných sektorov bude pri tomto filesystéme zablokovaná, " +
            "aby sa nepoškodili dáta.";

        if (partition.FileSystem == FileSystemKind.ReFs)
            report.Details += "\n\nReFS (napr. Dev Drive na Windows 11) sa nedá čítať ako NTFS. " +
                              "Ak potrebujete záchranu, použite nástroj, ktorý ReFS podporuje, " +
                              "alebo obnovte dáta zo zálohy.";
        else if (partition.FileSystem == FileSystemKind.Apfs)
            report.Details += "\n\nAPFS je filesystém macOS. Windows ho natívne nečíta; " +
                              "na záchranu použite Mac alebo špecializovaný nástroj.";
        else if (partition.FileSystem is FileSystemKind.Ext4 or FileSystemKind.Btrfs or
                 FileSystemKind.Xfs)
            report.Details += "\n\nIde o linuxový filesystém. Windows ho nečíta; " +
                              "na záchranu použite Linux alebo špecializovaný nástroj.";
        else if (partition.FileSystem == FileSystemKind.Luks)
            report.Details += "\n\nLUKS je šifrovaný linuxový zväzok. Bez odomknutia " +
                              "nie je možné čítať jeho obsah a zápis by ho poškodil.";
        else if (partition.FileSystem == FileSystemKind.HfsPlus)
            report.Details += "\n\nHFS+ je starší filesystém macOS. Windows ho nečíta; " +
                              "na záchranu použite Mac alebo špecializovaný nástroj.";
        else if (partition.FileSystem == FileSystemKind.Iso9660)
            report.Details += "\n\nISO9660 je obraz optického média. Záchrana súborov " +
                              "pre tento formát nie je implementovaná.";

        if (!partition.IsImage && partition.DiskNumber >= 0)
            report.Actions.Add(RecommendedAction.SurfaceScan);
    }

    private static void DiagnoseRaw(QuickDiagnosisReport report)
    {
        report.Severity = DiagnosisSeverity.Warning;
        report.Title = "Systém sa tvári ako RAW";
        report.Details = "Nepodarilo sa rozpoznať platný NTFS ani FAT32 boot sector.\n\n" +
                         "Ak viete, aký systém tam bol, vyberte ho. Pri „Neviem“ program vyskúša oba parsery len na čítanie.";
        report.Actions.Add(RecommendedAction.TryNtfs);
        report.Actions.Add(RecommendedAction.TryFat32);
        report.Actions.Add(RecommendedAction.SurfaceScan);
        report.Actions.Add(RecommendedAction.DeepScan);
    }

    private static void DiagnoseEmptyDisk(DiskPartition partition, QuickDiagnosisReport report)
    {
        bool offline = partition.IsOffline || partition.DiskIsOffline;
        bool readOnly = partition.IsReadOnly || partition.DiskIsReadOnly;

        report.Severity = offline || readOnly ? DiagnosisSeverity.Warning : DiagnosisSeverity.Info;
        report.Title = offline
            ? "Disk je offline"
            : readOnly
                ? "Disk je len na čítanie"
                : "Disk je prázdny alebo bez partície";

        var details = "Na disku sa nenašla použiteľná partícia, preto tu nie je čo kopírovať " +
                      "ani opravovať. Môžete spustiť kontrolu povrchu, vytvoriť novú partíciu " +
                      "alebo skúsiť záchranu súborov.";
        if (offline)
            details += "\n\nDisk je offline — najprv ho pripojte v Správe diskov.";
        else if (readOnly)
            details += "\n\nDisk je len na čítanie, vytvorenie partície bude zablokované.";
        report.Details = details;

        report.Actions.Add(RecommendedAction.SurfaceScan);
        report.Actions.Add(RecommendedAction.CreatePartition);
        report.Actions.Add(RecommendedAction.DeepScan);

        if (offline)
        {
            report.DisabledActions.Add(RecommendedAction.SurfaceScan);
            report.DisabledActions.Add(RecommendedAction.CreatePartition);
            report.DisabledActions.Add(RecommendedAction.DeepScan);
        }
        else if (readOnly)
        {
            report.DisabledActions.Add(RecommendedAction.CreatePartition);
        }
    }
}
