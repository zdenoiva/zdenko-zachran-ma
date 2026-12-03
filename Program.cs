using System.Security.Principal;
using System.Text;
using System.Text.Json;
using NtfsRescue.Core;
using NtfsRescue.Repair;
using NtfsRescue.Ui;
using NtfsRescue.Util;

namespace NtfsRescue;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        if (args.Any(a => a.Equals("--nopowershell", StringComparison.OrdinalIgnoreCase)))
            Environment.SetEnvironmentVariable("ZDENKO_NO_POWERSHELL", "1");

        try
        {
            Directory.CreateDirectory(AppPaths.Logs);
            Log.FilePath = Path.Combine(AppPaths.Logs,
                $"session-{DateTime.Now:yyyyMMdd-HHmmss}.log");
            Log.Write($"{AppInfo.Name} start, verzia {AppInfo.VersionDisplay} " +
                      $"({string.Join(" ", args)})");
        }
        catch { }

        if (args.Any(a => a.Equals("--selftest", StringComparison.OrdinalIgnoreCase)))
        {
            return SelfTest.Run();
        }

        if (args.Any(a => a.Equals("--catalog", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                var parts = DiskCatalog.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
                var lines = parts.Select(p =>
                    $"{p.Display} | disk={p.DiskNumber} part={p.PartitionNumber} " +
                    $"offset={p.Offset} length={p.Length} letter={p.DriveLetter} " +
                    $"type={p.PartitionType} system={p.IsSystem} model={p.Model} serial={p.Serial}");
                var path = Path.Combine(Path.GetTempPath(), "ZdenkoZachranMa-catalog.log");
                File.WriteAllLines(path, lines);
                return 0;
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(Path.GetTempPath(), "ZdenkoZachranMa-catalog.log"),
                    "CATALOG FAIL: " + ex);
                return 1;
            }
        }

        if (args.Any(a => a.Equals("--fixaccess", StringComparison.OrdinalIgnoreCase)))
        {
            var logPath = Path.Combine(Path.GetTempPath(), "ZdenkoZachranMa-fixaccess.log");
            try
            {
                if (!IsAdministrator())
                {
                    File.WriteAllText(logPath, "FIXACCESS FAIL: nie je administrátor");
                    return 2;
                }

                char letter = 'D';
                var letterArg = args.SkipWhile(a => !a.Equals("--fixaccess", StringComparison.OrdinalIgnoreCase)).Skip(1).FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(letterArg) && char.IsLetter(letterArg[0]))
                    letter = char.ToUpperInvariant(letterArg[0]);

                var parts = DiskCatalog.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
                var partition = parts.FirstOrDefault(p => !p.IsImage && p.HasLetter && p.Letter == letter);
                if (partition is null)
                {
                    File.WriteAllText(logPath, $"FIXACCESS FAIL: partícia {letter}: sa nenašla");
                    return 3;
                }

                void LogLine(string line)
                {
                    File.AppendAllText(logPath, line + Environment.NewLine);
                }

                File.WriteAllText(logPath, $"FIXACCESS {letter}: {partition.Display}\n");
                var result = VolumeAccessFixer.FixAsync(partition, false, LogLine,
                    null, CancellationToken.None).GetAwaiter().GetResult();
                File.AppendAllText(logPath, "\n" + result.Message + "\n" +
                    $"Mounted={result.Mounted} Accessible={result.Accessible}\n");
                return result.Accessible ? 0 : 1;
            }
            catch (Exception ex)
            {
                File.WriteAllText(logPath, "FIXACCESS FAIL: " + ex);
                return 1;
            }
        }

        if (args.Any(a => a.Equals("--checkaccess", StringComparison.OrdinalIgnoreCase)))
        {
            var logPath = Path.Combine(Path.GetTempPath(), "ZdenkoZachranMa-checkaccess.log");
            try
            {
                char letter = 'D';
                var letterArg = args.SkipWhile(a => !a.Equals("--checkaccess", StringComparison.OrdinalIgnoreCase)).Skip(1).FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(letterArg) && char.IsLetter(letterArg[0]))
                    letter = char.ToUpperInvariant(letterArg[0]);

                var parts = DiskCatalog.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
                var p = parts.FirstOrDefault(x => !x.IsImage && x.HasLetter && x.Letter == letter);
                var ok = VolumeAccessFixer.HasUserAccess(letter);
                File.WriteAllText(logPath,
                    $"CHECKACCESS {letter}: found={p is not null} userAccess={ok}\n" +
                    (p is null ? "" : p.Display + "\n"));
                return ok ? 0 : 1;
            }
            catch (Exception ex)
            {
                File.WriteAllText(logPath, "CHECKACCESS FAIL: " + ex);
                return 1;
            }
        }

        if (args.Any(a => a.Equals("--smart", StringComparison.OrdinalIgnoreCase)))
        {
            var logPath = Path.Combine(Path.GetTempPath(), "ZdenkoZachranMa-smart-check.log");
            try
            {
                char letter = 'D';
                var letterArg = args.SkipWhile(a => !a.Equals("--smart", StringComparison.OrdinalIgnoreCase)).Skip(1).FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(letterArg) && char.IsLetter(letterArg[0]))
                    letter = char.ToUpperInvariant(letterArg[0]);

                var parts = DiskCatalog.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
                var p = parts.FirstOrDefault(x => !x.IsImage && x.HasLetter && x.Letter == letter);
                if (p is null)
                {
                    File.WriteAllText(logPath, "SMART FAIL: partícia sa nenašla");
                    return 3;
                }
                var smart = SmartInfoService.Query(p.DiskNumber, CancellationToken.None,
                    expectedModel: p.Model);
                File.WriteAllText(logPath,
                    $"SMART {letter}: {smart.DisplayText}\n" +
                    $"Available={smart.Available} Nvme={smart.Nvme} Alert={smart.HasAlert} " +
                    $"Hours={smart.PowerOnHours} Temp={smart.Temperature} Wear={smart.Wear} " +
                    $"Model={smart.Model}\n" +
                    $"Rating={smart.Rating} Score={smart.HealthScore} Life={smart.RemainingLife} " +
                    $"Label={smart.HealthLabel}\n" +
                    $"Critical={smart.CriticalWarning} Spare={smart.AvailableSpare} " +
                    $"SpareThreshold={smart.SpareThreshold} Cycles={smart.PowerCycles} " +
                    $"Unsafe={smart.UnsafeShutdowns} MediaErrors={smart.MediaErrors} " +
                    $"LogEntries={smart.ErrorLogEntries}\n" +
                    $"HostRead={smart.HostReadBytes} HostWrite={smart.HostWriteBytes} " +
                    $"Realloc={smart.ReallocatedSectors} Pending={smart.PendingSectors} " +
                    $"Uncorrectable={smart.UncorrectableSectors} Crc={smart.CrcErrors}\n" +
                    "NvmeError=" + NvmeSmart.LastError + "\n" +
                    "Attributes=" + string.Join(", ", smart.Attributes.Select(a => $"{a.Id}:{a.Name}={a.Raw}")));
                return 0;
            }
            catch (Exception ex)
            {
                File.WriteAllText(logPath, "SMART FAIL: " + ex);
                return 1;
            }
        }

        if (args.Any(a => a.Equals("--checkenv", StringComparison.OrdinalIgnoreCase)))
        {
            var logPath = Path.Combine(Path.GetTempPath(), "ZdenkoZachranMa-checkenv.log");
            try
            {
                var lines = new List<string>();
                var items = PrerequisiteChecker.CheckAsync(lines.Add, CancellationToken.None)
                    .GetAwaiter().GetResult();
                foreach (var item in items)
                {
                    lines.Add($"[{(item.Ok ? "OK" : "CHYBA")}] {item.Title}: {item.Detail}");
                }
                lines.Add("REQUIRED_MISSING=" + items.Count(i => i.Required && !i.Ok));
                File.WriteAllLines(logPath, lines);
                return items.All(i => i.Ok || !i.Required) ? 0 : 1;
            }
            catch (Exception ex)
            {
                File.WriteAllText(logPath, "CHECKENV FAIL: " + ex);
                return 2;
            }
        }

        if (args.Any(a => a.Equals("--diskparttest", StringComparison.OrdinalIgnoreCase)))
        {
            var log = Path.Combine(Path.GetTempPath(), "ZdenkoZachranMa-diskparttest.log");
            try
            {
                var value = args.SkipWhile(a => !a.Equals("--diskparttest",
                        StringComparison.OrdinalIgnoreCase)).Skip(1).FirstOrDefault();
                if (!int.TryParse(value, out int diskNumber))
                {
                    File.WriteAllText(log, "FAIL: chýba číslo disku");
                    return 3;
                }

                var disks = DiskInfoCatalog.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
                var disk = disks.FirstOrDefault(d => d.Number == diskNumber);
                if (disk is null)
                {
                    File.WriteAllText(log, "FAIL: disk sa nenašiel");
                    return 4;
                }

                // Testovací nástroj smie formátovať len virtuálny disk (VHD/VHDX).
                if (!disk.BusType.Contains("Virtual", StringComparison.OrdinalIgnoreCase))
                {
                    File.WriteAllText(log,
                        $"FAIL: disk {diskNumber} nie je virtuálny (BusType={disk.BusType})");
                    return 5;
                }

                var lines = new List<string>();
                var options = new EraseOptions
                {
                    CreatePartition = true,
                    FileSystem = "NTFS",
                    PartitionStyle = "GPT",
                    Letter = null,
                    Label = "ZDENKO TEST"
                };
                DiskPartRunner.ClearAndCreateAsync(diskNumber, options, lines.Add,
                    CancellationToken.None).GetAwaiter().GetResult();
                lines.Add("DISKPARTTEST OK");
                File.WriteAllLines(log, lines);
                return 0;
            }
            catch (Exception ex)
            {
                File.WriteAllText(log, "DISKPARTTEST FAIL: " + ex);
                return 1;
            }
        }

        if (args.Any(a => a.Equals("--erase-probe", StringComparison.OrdinalIgnoreCase)))
        {
            var jsonPath = Path.Combine(Path.GetTempPath(),
                "ZdenkoZachranMa-erase-probe.json");
            var mdPath = Path.Combine(Path.GetTempPath(),
                "ZdenkoZachranMa-erase-probe.md");
            try
            {
                var value = args.SkipWhile(a => !a.Equals("--erase-probe",
                        StringComparison.OrdinalIgnoreCase)).Skip(1).FirstOrDefault();
                int? only = int.TryParse(value, out int n) ? n : null;

                var disks = DiskInfoCatalog.LoadAsync(CancellationToken.None)
                    .GetAwaiter().GetResult();
                if (only.HasValue) disks = disks.Where(d => d.Number == only.Value).ToList();

                var capabilities = new List<SecureEraseCapabilities>();
                var md = new StringBuilder();
                md.AppendLine("# Secure erase probe – Zdenko, zachráň ma!");
                md.AppendLine();
                md.AppendLine($"Dátum: {DateTime.Now:yyyy-MM-dd HH:mm}");
                md.AppendLine($"Počet diskov: {disks.Count}");
                md.AppendLine();

                foreach (var disk in disks)
                {
                    var cap = SecureEraseProbe.Query(disk, CancellationToken.None);
                    capabilities.Add(cap);
                    md.Append(cap.ToMarkdown());
                }

                File.WriteAllText(jsonPath,
                    JsonSerializer.Serialize(capabilities, new JsonSerializerOptions
                    {
                        WriteIndented = true,
                        IncludeFields = true
                    }), Encoding.UTF8);
                File.WriteAllText(mdPath, md.ToString(), Encoding.UTF8);
                return 0;
            }
            catch (Exception ex)
            {
                File.WriteAllText(mdPath, "ERASE PROBE FAIL: " + ex, Encoding.UTF8);
                File.WriteAllText(jsonPath,
                    JsonSerializer.Serialize(new { error = ex.Message },
                        new JsonSerializerOptions { WriteIndented = true }),
                    Encoding.UTF8);
                return 1;
            }
        }

        if (args.Any(a => a.Equals("--ata-secure-erase", StringComparison.OrdinalIgnoreCase)))
        {
            var mdPath = Path.Combine(Path.GetTempPath(),
                "ZdenkoZachranMa-ata-secure-erase.md");
            var logPath = Path.Combine(Path.GetTempPath(),
                "ZdenkoZachranMa-ata-secure-erase.log");
            try
            {
                var rest = args.SkipWhile(a => !a.Equals("--ata-secure-erase",
                    StringComparison.OrdinalIgnoreCase)).Skip(1).ToList();
                if (rest.Count < 1 || !int.TryParse(rest[0], out int diskNumber))
                {
                    File.WriteAllText(mdPath,
                        "Použitie: --ata-secure-erase <disk> --serial <SN> --confirm <SN> [--enhanced]",
                        Encoding.UTF8);
                    return 3;
                }

                string? serial = null;
                string? confirm = null;
                bool enhanced = false;
                for (int i = 1; i < rest.Count; i++)
                {
                    if (rest[i].Equals("--serial", StringComparison.OrdinalIgnoreCase) &&
                        i + 1 < rest.Count)
                        serial = rest[++i];
                    else if (rest[i].Equals("--confirm", StringComparison.OrdinalIgnoreCase) &&
                             i + 1 < rest.Count)
                        confirm = rest[++i];
                    else if (rest[i].Equals("--enhanced", StringComparison.OrdinalIgnoreCase))
                        enhanced = true;
                }

                if (string.IsNullOrWhiteSpace(serial) ||
                    string.IsNullOrWhiteSpace(confirm))
                {
                    File.WriteAllText(mdPath,
                        "Použitie: --ata-secure-erase <disk> --serial <SN> --confirm <SN> [--enhanced]",
                        Encoding.UTF8);
                    return 3;
                }

                var disks = DiskInfoCatalog.LoadAsync(CancellationToken.None)
                    .GetAwaiter().GetResult();
                var disk = disks.FirstOrDefault(d => d.Number == diskNumber);
                if (disk is null)
                {
                    File.WriteAllText(mdPath, "Disk sa nenašiel.", Encoding.UTF8);
                    return 4;
                }

                var cap = SecureEraseProbe.Query(disk, CancellationToken.None);
                var md = new StringBuilder();
                md.AppendLine("# ATA Secure Erase");
                md.AppendLine();
                md.Append(cap.ToMarkdown());

                if (!cap.CanAttempt || !cap.IsAta)
                {
                    md.AppendLine("## Výsledok: ZABLOKOVANÉ");
                    md.AppendLine(cap.Reason);
                    File.WriteAllText(mdPath, md.ToString(), Encoding.UTF8);
                    return 5;
                }

                if (!string.Equals(cap.Serial.Trim(), serial.Trim(),
                        StringComparison.OrdinalIgnoreCase))
                {
                    md.AppendLine("## Výsledok: NESPRÁVNE SÉRIOVÉ ČÍSLO");
                    md.AppendLine($"Disk hlási `{cap.Serial}`, zadané `{serial}`.");
                    File.WriteAllText(mdPath, md.ToString(), Encoding.UTF8);
                    return 6;
                }

                if (!string.Equals(cap.Serial.Trim(), confirm.Trim(),
                        StringComparison.OrdinalIgnoreCase))
                {
                    md.AppendLine("## Výsledok: POTVRDENIE NESEDÍ");
                    md.AppendLine("Parameter --confirm musí presne zodpovedať sériovému číslu.");
                    File.WriteAllText(mdPath, md.ToString(), Encoding.UTF8);
                    return 7;
                }

                File.WriteAllText(logPath,
                    "ATA SECURE ERASE START " + DateTime.Now + Environment.NewLine);
                void LogLine(string line)
                {
                    try
                    {
                        File.AppendAllText(logPath, line + Environment.NewLine);
                    }
                    catch { }
                }

                var result = AtaSmart.TrySecurityErase(disk.Number, cap.Serial,
                    enhanced, LogLine);
                md.AppendLine("## Výsledok: " + (result.Success ? "DOKONČENÉ" : "ZLYHALO"));
                md.AppendLine(result.Summary);
                md.AppendLine(result.Detail);
                File.WriteAllText(mdPath, md.ToString(), Encoding.UTF8);
                return result.Success ? 0 : 9;
            }
            catch (Exception ex)
            {
                File.WriteAllText(mdPath, "ATA SECURE ERASE FAIL: " + ex, Encoding.UTF8);
                return 1;
            }
        }

        if (args.Any(a => a.Equals("--erase-test", StringComparison.OrdinalIgnoreCase)))
        {
            var mdPath = Path.Combine(Path.GetTempPath(),
                "ZdenkoZachranMa-erase-test.md");
            var jsonPath = Path.Combine(Path.GetTempPath(),
                "ZdenkoZachranMa-erase-test.json");
            try
            {
                var rest = args.SkipWhile(a => !a.Equals("--erase-test",
                    StringComparison.OrdinalIgnoreCase)).Skip(1).ToList();
                if (rest.Count < 1 || !int.TryParse(rest[0], out int diskNumber))
                {
                    File.WriteAllText(mdPath,
                        "Použitie: --erase-test <disk> --serial <SN> --confirm <SN> " +
                        "[--execute] [--full] [--no-partition]",
                        Encoding.UTF8);
                    return 3;
                }

                bool execute = rest.Any(x => x.Equals("--execute",
                    StringComparison.OrdinalIgnoreCase));
                bool full = rest.Any(x => x.Equals("--full",
                    StringComparison.OrdinalIgnoreCase));
                bool noPartition = rest.Any(x => x.Equals("--no-partition",
                    StringComparison.OrdinalIgnoreCase));

                string? serial = null;
                string? confirm = null;
                for (int i = 1; i < rest.Count; i++)
                {
                    if (rest[i].Equals("--serial", StringComparison.OrdinalIgnoreCase) &&
                        i + 1 < rest.Count)
                        serial = rest[++i];
                    else if (rest[i].Equals("--confirm", StringComparison.OrdinalIgnoreCase) &&
                             i + 1 < rest.Count)
                        confirm = rest[++i];
                }

                if (string.IsNullOrWhiteSpace(serial) ||
                    string.IsNullOrWhiteSpace(confirm))
                {
                    File.WriteAllText(mdPath,
                        "Použitie: --erase-test <disk> --serial <SN> --confirm <SN> " +
                        "[--execute] [--full] [--no-partition]",
                        Encoding.UTF8);
                    return 3;
                }

                var disks = DiskInfoCatalog.LoadAsync(CancellationToken.None)
                    .GetAwaiter().GetResult();
                var disk = disks.FirstOrDefault(d => d.Number == diskNumber);
                if (disk is null)
                {
                    File.WriteAllText(mdPath, "Disk sa nenašiel.", Encoding.UTF8);
                    return 4;
                }

                var cap = SecureEraseProbe.Query(disk, CancellationToken.None);
                var md = new StringBuilder();
                md.AppendLine(execute ? "# Secure erase test – EXECUTE" : "# Secure erase test – DRY RUN");
                md.AppendLine();
                if (execute)
                {
                    md.AppendLine("**Deštruktívne vykonanie je povolené.** Disk bude vymazaný.");
                    md.AppendLine();
                    md.AppendLine("Toto je štandardné vymazanie aplikácie (diskpart clean/format " +
                                  "alebo zápis núl), **nie ATA Secure Erase**.");
                    md.AppendLine("ATA Secure Erase sa zatiaľ len deteguje cez `--erase-probe`.");
                }
                else
                {
                    md.AppendLine("**Ostré vykonanie nie je v tomto builde povolené.**");
                    md.AppendLine("Tento beh len overí cieľový disk a pripraví plán.");
                }
                md.AppendLine();
                md.Append(cap.ToMarkdown());

                int exit = 0;
                if (!cap.CanAttempt)
                {
                    md.AppendLine("## Výsledok: ZABLOKOVANÉ");
                    md.AppendLine(cap.Reason);
                    exit = 5;
                }
                else if (!string.Equals(cap.Serial.Trim(), serial.Trim(),
                             StringComparison.OrdinalIgnoreCase))
                {
                    md.AppendLine("## Výsledok: NESPRÁVNE SÉRIOVÉ ČÍSLO");
                    md.AppendLine($"Disk hlási `{cap.Serial}`, zadané `{serial}`.");
                    exit = 6;
                }
                else if (!string.Equals(confirm.Trim(), cap.Serial.Trim(),
                             StringComparison.OrdinalIgnoreCase))
                {
                    md.AppendLine("## Výsledok: POTVRDENIE NESEDÍ");
                    md.AppendLine("Parameter --confirm musí presne zodpovedať sériovému číslu.");
                    exit = 7;
                }
                else if (!execute)
                {
                    md.AppendLine("## Výsledok: PLÁN JE PLATNÝ");
                    md.AppendLine("Cieľ je overený. Pre deštruktívne vykonanie pridajte `--execute`.");
                }
                else
                {
                    var eraseLogPath = Path.Combine(Path.GetTempPath(),
                        "ZdenkoZachranMa-erase-test.log");
                    File.WriteAllText(eraseLogPath,
                        "ERASE TEST START " + DateTime.Now + Environment.NewLine);
                    void LogLine(string line)
                    {
                        try
                        {
                            File.AppendAllText(eraseLogPath, line + Environment.NewLine);
                        }
                        catch { }
                    }

                    var options = new EraseOptions
                    {
                        FullWipe = full,
                        CreatePartition = !noPartition,
                        FileSystem = "NTFS",
                        PartitionStyle = "GPT",
                        Letter = null,
                        Label = "ZDENKO TEST"
                    };

                    try
                    {
                        var result = DiskEraser.EraseAsync(disk, options, null,
                            LogLine, CancellationToken.None).GetAwaiter().GetResult();
                        md.AppendLine("## Výsledok: DOKONČENÉ");
                        md.AppendLine(result.Summary);
                        md.AppendLine($"Písmeno: " +
                            (string.IsNullOrWhiteSpace(result.DriveLetter)
                                ? "(bez písmena)"
                                : result.DriveLetter + ":"));
                    }
                    catch (Exception ex)
                    {
                        LogLine("FAIL: " + ex);
                        md.AppendLine("## Výsledok: ZLYHALO");
                        md.AppendLine(ex.Message);
                        exit = 8;
                    }
                }

                File.WriteAllText(mdPath, md.ToString(), Encoding.UTF8);
                File.WriteAllText(jsonPath,
                    JsonSerializer.Serialize(new { result = exit, capabilities = cap },
                        new JsonSerializerOptions
                        {
                            WriteIndented = true,
                            IncludeFields = true
                        }), Encoding.UTF8);
                return exit;
            }
            catch (Exception ex)
            {
                File.WriteAllText(mdPath, "ERASE TEST FAIL: " + ex, Encoding.UTF8);
                return 1;
            }
        }

        if (args.Any(a => a.Equals("--surfacetest", StringComparison.OrdinalIgnoreCase)))
        {
            var log = Path.Combine(Path.GetTempPath(), "ZdenkoZachranMa-surfacetest.log");
            try
            {
                var nums = args.SkipWhile(a => !a.Equals("--surfacetest", StringComparison.OrdinalIgnoreCase))
                    .Skip(1).Take(3).ToArray();
                if (nums.Length == 0 || !int.TryParse(nums[0], out int diskNumber))
                {
                    File.WriteAllText(log, "FAIL: chýba číslo disku");
                    return 3;
                }
                int first = nums.Length > 1 && int.TryParse(nums[1], out int f) ? f : 0;
                int last = nums.Length > 2 && int.TryParse(nums[2], out int l) ? l : first + 9;

                var disks = DiskInfoCatalog.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
                var disk = disks.FirstOrDefault(d => d.Number == diskNumber);
                if (disk is null)
                {
                    File.WriteAllText(log, "FAIL: disk sa nenašiel");
                    return 3;
                }

                var result = SurfaceScanner.Scan(disk, first, last, null, null,
                    CancellationToken.None);
                File.WriteAllText(log, "OK\n" + result.Summary +
                                       $"\nBadSectors={result.BadSectors.Count}");
                return 0;
            }
            catch (Exception ex)
            {
                File.WriteAllText(log, "FAIL: " + ex.Message);
                return 1;
            }
        }

        if (args.Any(a => a.Equals("--surfacecard", StringComparison.OrdinalIgnoreCase)))
        {
            ApplicationConfiguration.Initialize();
            var log = Path.Combine(Path.GetTempPath(), "ZdenkoZachranMa-surfacecard.log");
            DiskLock? testLock = null;
            try
            {
                var disk = new DiskInfo
                {
                    Number = 99,
                    Model = "TEST DISK",
                    Size = 100L * 1024 * 1024 * 1024,
                    BusType = "SATA"
                };
                testLock = DiskLock.TryAcquire(99, "test", out _);
                var job = new SurfaceJob(disk, 0, 100, testLock);
                using var form = new Form
                {
                    Width = 1280,
                    Height = 900,
                    Opacity = 0,
                    ShowInTaskbar = false,
                    WindowState = FormWindowState.Minimized
                };
                using var card = new SurfaceJobCard(job) { Width = 1180 };
                form.Controls.Add(card);
                form.Show();
                Application.DoEvents();
                int dpi = card.DeviceDpi;
                card.SetExpanded(false);
                int compact = card.Height;
                card.SetExpanded(true);
                card.RefreshFromJob();
                int expanded = card.Height;
                card.SetExpanded(false);
                form.Close();
                File.WriteAllText(log,
                    $"SURFACECARD OK dpi={dpi} compact={compact} expanded={expanded}");
                return 0;
            }
            catch (Exception ex)
            {
                File.WriteAllText(log, "SURFACECARD FAIL: " + ex);
                return 1;
            }
            finally
            {
                try { testLock?.Dispose(); } catch { }
            }
        }

        if (args.Any(a => a.Equals("--usbdiag", StringComparison.OrdinalIgnoreCase)))
        {
            var path = Path.Combine(Path.GetTempPath(), "ZdenkoZachranMa-usbdiag.txt");
            try
            {
                var text = UsbDiagnostics.BuildAsync(CancellationToken.None)
                    .GetAwaiter().GetResult();
                File.WriteAllText(path, text, new UTF8Encoding(false));
                return 0;
            }
            catch (Exception ex)
            {
                File.WriteAllText(path, "USBDIAG FAIL: " + ex);
                return 1;
            }
        }

        if (args.Any(a => a.Equals("--locktest", StringComparison.OrdinalIgnoreCase)))
        {
            var logPath = Path.Combine(Path.GetTempPath(),
                $"ZdenkoZachranMa-locktest-{Environment.ProcessId}.log");
            var numberArg = args.SkipWhile(a => !a.Equals("--locktest", StringComparison.OrdinalIgnoreCase))
                .Skip(1).FirstOrDefault();
            if (!int.TryParse(numberArg, out int diskNumber))
            {
                File.WriteAllText(logPath, "LOCKTEST FAIL: chýba číslo disku");
                return 3;
            }
            using var diskLock = DiskLock.TryAcquire(diskNumber, "test", out string owner);
            File.WriteAllText(logPath,
                $"acquired={diskLock.Acquired} owner={owner} pid={Environment.ProcessId}");
            if (diskLock.Acquired) Thread.Sleep(8000);
            return diskLock.Acquired ? 0 : 2;
        }

        if (args.Any(a => a.Equals("--probe", StringComparison.OrdinalIgnoreCase)))
        {
            var logPath = Path.Combine(Path.GetTempPath(), "ZdenkoZachranMa-probe.log");
            try
            {
                var numberArg = args.SkipWhile(a => !a.Equals("--probe", StringComparison.OrdinalIgnoreCase))
                    .Skip(1).FirstOrDefault();
                if (!int.TryParse(numberArg, out int diskNumber))
                {
                    File.WriteAllText(logPath, "PROBE FAIL: chýba číslo disku");
                    return 3;
                }

                var lines = new List<string> { $"PROBE disk {diskNumber}" };
                lines.AddRange(AtaSmart.ScsiInfo(diskNumber));
                foreach (var smart in new[] { false, true })
                {
                    var probe = AtaSmart.Probe(diskNumber, smart);
                    lines.Add($"--- {(smart ? "SMART" : "IDENTIFY")} ---");
                    lines.Add($"address={probe.Address} success={probe.Success} " +
                              $"directStruct={probe.DirectStructSize} " +
                              $"nonDirectStruct={probe.NonDirectStructSize} error={probe.Error}");
                    foreach (var line in probe.Lines)
                        lines.Add($"{line.Name} {line.Transport} {line.Cdb} {line.Ms}ms " +
                                  $"status={line.ScsiStatus} ioctl={line.IoctlOk} " +
                                  $"{line.Outcome} {line.Asc} sense={line.Sense}");
                }
                File.WriteAllLines(logPath, lines);
                return 0;
            }
            catch (Exception ex)
            {
                File.WriteAllText(logPath, "PROBE FAIL: " + ex);
                return 1;
            }
        }

        if (args.Any(a => a.Equals("--atasmart", StringComparison.OrdinalIgnoreCase)))
        {
            var logPath = Path.Combine(Path.GetTempPath(), "ZdenkoZachranMa-atasmart.log");
            try
            {
                var numberArg = args.SkipWhile(a => !a.Equals("--atasmart", StringComparison.OrdinalIgnoreCase))
                    .Skip(1).FirstOrDefault();
                if (!int.TryParse(numberArg, out int diskNumber))
                {
                    File.WriteAllText(logPath, "ATASMART FAIL: chýba číslo disku");
                    return 3;
                }

                var page = AtaSmart.ReadPage(diskNumber);
                if (page is null)
                {
                    File.WriteAllText(logPath, $"ATASMART disk {diskNumber}: nedostupné\n" +
                                               "address=" + AtaSmart.LastAddress + "\n" +
                                               "error=" + AtaSmart.LastError);
                    return 1;
                }

                var attributes = AtaSmart.ParseAttributes(page);
                var inquiry = AtaSmart.ReadInquiry(diskNumber);
                var lines = new List<string>
                {
                    $"ATASMART disk {diskNumber}: page={page.Length} attributes={attributes.Count} " +
                    $"address={AtaSmart.LastAddress} protocol={AtaSmart.LastProtocol}",
                    $"INQUIRY serial={inquiry?.Serial} model={inquiry?.Model}"
                };
                foreach (var a in attributes)
                    lines.Add($"{a.Id}:{a.Name} value={a.Value} worst={a.Worst} raw={a.Raw}");
                File.WriteAllLines(logPath, lines);
                return 0;
            }
            catch (Exception ex)
            {
                File.WriteAllText(logPath, "ATASMART FAIL: " + ex);
                return 1;
            }
        }

        if (args.Any(a => a.Equals("--diagnosedisk", StringComparison.OrdinalIgnoreCase)))
        {
            var logPath = Path.Combine(Path.GetTempPath(), "ZdenkoZachranMa-diagnosedisk.log");
            try
            {
                var numberArg = args.SkipWhile(a => !a.Equals("--diagnosedisk", StringComparison.OrdinalIgnoreCase))
                    .Skip(1).FirstOrDefault();
                if (!int.TryParse(numberArg, out int diskNumber))
                {
                    File.WriteAllText(logPath, "DIAGNOSEDISK FAIL: chýba číslo disku");
                    return 3;
                }

                var parts = DiskCatalog.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
                var p = parts.FirstOrDefault(x => x.DiskNumber == diskNumber && x.IsWholeDisk) ??
                        parts.FirstOrDefault(x => x.DiskNumber == diskNumber);
                if (p is null)
                {
                    File.WriteAllText(logPath, $"DIAGNOSEDISK FAIL: disk {diskNumber} sa nenašiel");
                    return 3;
                }

                var watch = System.Diagnostics.Stopwatch.StartNew();
                var report = QuickDiagnosisService.RunAsync(p, CancellationToken.None)
                    .GetAwaiter().GetResult();
                watch.Stop();
                File.WriteAllText(logPath,
                    $"disk={diskNumber} display={p.Display} whole={p.IsWholeDisk} " +
                    $"fs={p.FileSystem} elapsedMs={watch.ElapsedMilliseconds}\n" +
                    $"title={report.Title}\n" +
                    $"details={report.Details.Replace("\r", "").Replace("\n", " | ")}\n" +
                    $"actions={string.Join(",", report.Actions)} " +
                    $"disabled={string.Join(",", report.DisabledActions)}\n" +
                    $"smartAvailable={report.SmartAvailable} smartText={report.SmartText}\n" +
                    $"smartAttrs={report.Smart?.Attributes.Count} score={report.Smart?.HealthScore} " +
                    $"rating={report.Smart?.Rating} hours={report.Smart?.PowerOnHours} " +
                    $"temp={report.Smart?.Temperature} life={report.Smart?.RemainingLife}\n" +
                    $"readRan={report.ReadTest?.Ran} readRating={report.ReadTest?.Rating}");
                return 0;
            }
            catch (Exception ex)
            {
                File.WriteAllText(logPath, "DIAGNOSEDISK FAIL: " + ex);
                return 1;
            }
        }

        if (args.Any(a => a.Equals("--diagnose", StringComparison.OrdinalIgnoreCase)))
        {
            var logPath = Path.Combine(Path.GetTempPath(), "ZdenkoZachranMa-diagnose.log");
            try
            {
                char letter = 'D';
                var letterArg = args.SkipWhile(a => !a.Equals("--diagnose", StringComparison.OrdinalIgnoreCase))
                    .Skip(1).FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(letterArg) && char.IsLetter(letterArg[0]))
                    letter = char.ToUpperInvariant(letterArg[0]);

                var parts = DiskCatalog.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
                var p = parts.FirstOrDefault(x => !x.IsImage && x.HasLetter && x.Letter == letter);
                if (p is null)
                {
                    File.WriteAllText(logPath, $"DIAGNOSE {letter}: partícia sa nenašla");
                    return 3;
                }
                var report = QuickDiagnosisService.RunAsync(p, CancellationToken.None)
                    .GetAwaiter().GetResult();
                var text = new StringBuilder();
                text.AppendLine($"DIAGNOSE {letter}: {p.Display}");
                text.AppendLine($"severity={report.Severity} title={report.Title}");
                text.AppendLine("details=" + report.Details.Replace("\r", "").Replace("\n", " | "));
                text.AppendLine("actions=" + string.Join(",", report.Actions));
                text.AppendLine($"readRan={report.ReadTest?.Ran} readRating={report.ReadTest?.Rating} " +
                                $"readMBps={report.ReadTest?.MbPerSecond:0.0} " +
                                $"readErrors={report.ReadTest?.Errors} readTimeout={report.ReadTest?.TimedOut} " +
                                $"readWorstMs={report.ReadTest?.WorstMs:0} readDirect={report.ReadTest?.Direct}");
                text.AppendLine($"health={report.Smart?.HealthScore} life={report.Smart?.RemainingLife} " +
                                $"smartRating={report.Smart?.Rating} hours={report.Smart?.PowerOnHours} " +
                                $"smartText={report.SmartText}");
                File.WriteAllText(logPath, text.ToString());
                return 0;
            }
            catch (Exception ex)
            {
                File.WriteAllText(logPath, "DIAGNOSE FAIL: " + ex);
                return 1;
            }
        }

        if (args.Any(a => a.Equals("--recoverycancel", StringComparison.OrdinalIgnoreCase)))
        {
            ApplicationConfiguration.Initialize();
            var logPath = Path.Combine(Path.GetTempPath(), "ZdenkoZachranMa-recoverycancel.log");
            try
            {
                using var form = new MainForm(smoke: true) { ShowInTaskbar = false };
                form.Show();
                var task = form.TestRecoveryCancelAsync(new SlowRecoverySource());
                var deadline = DateTime.UtcNow.AddSeconds(20);
                while (!task.IsCompleted && DateTime.UtcNow < deadline)
                {
                    Application.DoEvents();
                    Thread.Sleep(20);
                }
                var text = task.IsCompleted
                    ? task.GetAwaiter().GetResult()
                    : "TIMEOUT (načítanie sa nepodarilo zrušiť včas)";
                File.WriteAllText(logPath, text);
                form.Close();
                return text.Contains("closed=True", StringComparison.Ordinal) &&
                       text.Contains("busyAfter=False", StringComparison.Ordinal) ? 0 : 1;
            }
            catch (Exception ex)
            {
                File.WriteAllText(logPath, "RECOVERYCANCEL FAIL: " + ex);
                return 1;
            }
        }

        if (args.Any(a => a.Equals("--uishot", StringComparison.OrdinalIgnoreCase)))
        {
            ApplicationConfiguration.Initialize();
            SynchronizationContext.SetSynchronizationContext(
                new WindowsFormsSynchronizationContext());
            var path = args.SkipWhile(a => !a.Equals("--uishot", StringComparison.OrdinalIgnoreCase))
                .Skip(1).FirstOrDefault();
            if (string.IsNullOrWhiteSpace(path))
                path = Path.Combine(Path.GetTempPath(), "ZdenkoZachranMa-ui.png");
            try
            {
                var loadDisks = args.Any(a => a.Equals("--loaddisks", StringComparison.OrdinalIgnoreCase));
                using var form = new MainForm(smoke: !loadDisks)
                {
                    Opacity = 1,
                    ShowInTaskbar = false
                };
                var sizeText = args.SkipWhile(a => !a.Equals("--uishotsize", StringComparison.OrdinalIgnoreCase))
                    .Skip(1).FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(sizeText))
                {
                    var parts = sizeText.Split('x');
                    if (parts.Length == 2 && int.TryParse(parts[0], out int width) &&
                        int.TryParse(parts[1], out int height))
                        form.ClientSize = new Size(width, height);
                }
                form.Show();
                if (args.Any(a => a.Equals("--diagtab", StringComparison.OrdinalIgnoreCase)))
                    form.SelectTabForTest(1);
                if (args.Any(a => a.Equals("--boottab", StringComparison.OrdinalIgnoreCase)))
                    form.SelectTabForTest(2);
                if (args.Any(a => a.Equals("--disktab", StringComparison.OrdinalIgnoreCase)))
                    form.SelectTabForTest(3);
                if (args.Any(a => a.Equals("--surfacetab", StringComparison.OrdinalIgnoreCase)))
                    form.SelectTabForTest(4);
                var tabArg = args.SkipWhile(a => !a.Equals("--tab", StringComparison.OrdinalIgnoreCase))
                    .Skip(1).FirstOrDefault();
                if (int.TryParse(tabArg, out int tabIndex))
                    form.SelectTabForTest(tabIndex);
                if (args.Any(a => a.Equals("--updatebanner", StringComparison.OrdinalIgnoreCase)))
                {
                    if (loadDisks &&
                        !args.Any(a => a.Equals("--bannerearly", StringComparison.OrdinalIgnoreCase)))
                    {
                        for (int i = 0; i < 90; i++)
                        {
                            Application.DoEvents();
                            Thread.Sleep(50);
                        }
                    }
                    form.ShowUpdateBannerForTest("9.9");
                }
                var progressArg = args.SkipWhile(a => !a.Equals("--updateprogress", StringComparison.OrdinalIgnoreCase))
                    .Skip(1).FirstOrDefault();
                if (int.TryParse(progressArg, out int updatePercent))
                {
                    form.ShowUpdateProgressForTest(updatePercent);
                    for (int i = 0; i < 4; i++)
                    {
                        Application.DoEvents();
                        Thread.Sleep(50);
                    }
                }
                var wizardArg = args.SkipWhile(a => !a.Equals("--wizardletter", StringComparison.OrdinalIgnoreCase))
                    .Skip(1).FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(wizardArg) && char.IsLetter(wizardArg[0]))
                {
                    for (int i = 0; i < 120; i++)
                    {
                        Application.DoEvents();
                        Thread.Sleep(50);
                    }
                    form.SelectVolumeForTest(char.ToUpperInvariant(wizardArg[0]));
                    for (int i = 0; i < 240; i++)
                    {
                        Application.DoEvents();
                        Thread.Sleep(50);
                    }
                }
                var wizardDiskArg = args.SkipWhile(a => !a.Equals("--wizarddisk", StringComparison.OrdinalIgnoreCase))
                    .Skip(1).FirstOrDefault();
                if (int.TryParse(wizardDiskArg, out int wizardDisk))
                {
                    for (int i = 0; i < 120; i++)
                    {
                        Application.DoEvents();
                        Thread.Sleep(50);
                    }
                    form.SelectDiskForTest(wizardDisk);
                    for (int i = 0; i < 240; i++)
                    {
                        Application.DoEvents();
                        Thread.Sleep(50);
                    }
                }
                var actionArg = args.SkipWhile(a => !a.Equals("--wizardaction", StringComparison.OrdinalIgnoreCase))
                    .Skip(1).FirstOrDefault();
                if (Enum.TryParse<RecommendedAction>(actionArg, true, out var wizardAction))
                {
                    var task = form.RunWizardActionForTestAsync(wizardAction);
                    while (!task.IsCompleted)
                    {
                        Application.DoEvents();
                        Thread.Sleep(20);
                    }
                    for (int i = 0; i < 40; i++)
                    {
                        Application.DoEvents();
                        Thread.Sleep(50);
                    }
                }
                var loops = args.Any(a => a.Equals("--boottab", StringComparison.OrdinalIgnoreCase)) ? 140
                    : args.Any(a => a.Equals("--disktab", StringComparison.OrdinalIgnoreCase)) ? 140
                    : args.Any(a => a.Equals("--surfacetab", StringComparison.OrdinalIgnoreCase)) ? 140
                    : loadDisks ? 200 : 40;
                for (int i = 0; i < loops; i++)
                {
                    Application.DoEvents();
                    Thread.Sleep(50);
                }
                using var bitmap = new Bitmap(form.Width, form.Height);
                form.DrawToBitmap(bitmap, new Rectangle(0, 0, form.Width, form.Height));
                bitmap.Save(path);
                form.Close();
                return 0;
            }
            catch (Exception ex)
            {
                File.WriteAllText(path + ".error.txt", ex.ToString());
                return 1;
            }
        }

        if (args.Any(a => a.Equals("--uishotpre", StringComparison.OrdinalIgnoreCase)))
        {
            ApplicationConfiguration.Initialize();
            var path = args.SkipWhile(a => !a.Equals("--uishotpre", StringComparison.OrdinalIgnoreCase))
                .Skip(1).FirstOrDefault();
            if (string.IsNullOrWhiteSpace(path))
                path = Path.Combine(Path.GetTempPath(), "ZdenkoZachranMa-prereq.png");
            try
            {
                using var form = new PrerequisitesForm(firstRun: true);
                form.Show();
                for (int i = 0; i < 100; i++)
                {
                    Application.DoEvents();
                    Thread.Sleep(50);
                }
                using var bitmap = new Bitmap(form.Width, form.Height);
                form.DrawToBitmap(bitmap, new Rectangle(0, 0, form.Width, form.Height));
                bitmap.Save(path);
                var tree = new List<string>();
                Walk(form, 0, tree);
                File.WriteAllLines(path + ".tree.txt", tree);
                form.Close();
                return 0;
            }
            catch (Exception ex)
            {
                File.WriteAllText(path + ".error.txt", ex.ToString());
                return 1;
            }
        }

        if (args.Any(a => a.Equals("--bootcheck", StringComparison.OrdinalIgnoreCase)))
        {
            var logPath = Path.Combine(Path.GetTempPath(), "ZdenkoZachranMa-bootcheck.log");
            try
            {
                char letter = 'D';
                var letterArg = args.SkipWhile(a => !a.Equals("--bootcheck", StringComparison.OrdinalIgnoreCase)).Skip(1).FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(letterArg) && char.IsLetter(letterArg[0]))
                    letter = char.ToUpperInvariant(letterArg[0]);

                var parts = DiskCatalog.LoadAllAsync(CancellationToken.None).GetAwaiter().GetResult();
                var p = parts.FirstOrDefault(x => !x.IsImage && x.HasLetter && x.Letter == letter) ??
                        parts.FirstOrDefault(x => !x.IsImage && x.IsSystem);
                if (p is null)
                {
                    File.WriteAllText(logPath, "BOOTCHECK FAIL: partícia sa nenašla");
                    return 3;
                }

                var lines = new List<string>();
                var a = BootAnalysisService.AnalyzeDiskAsync(p, parts, lines.Add, null,
                    CancellationToken.None).GetAwaiter().GetResult();
                lines.Add($"Disk={a.Target.DiskNumber} style={a.Target.PartitionStyle} firmware={a.Firmware} " +
                          $"secureboot={a.SecureBoot} bootMode={a.BootMode} system={a.Target.DiskIsSystem} " +
                          $"canRepair={a.CanRepair} canConvert={a.CanConvert} windows={a.WindowsPartitions.Count} " +
                          $"esp={a.Esp?.PartitionNumber} active={a.ActivePartition?.PartitionNumber} " +
                          $"summary={a.Summary}");
                foreach (var c in a.Checks)
                    lines.Add($"[{c.Level}] {c.Name}: {c.Detail}");
                File.WriteAllLines(logPath, lines);
                return 0;
            }
            catch (Exception ex)
            {
                File.WriteAllText(logPath, "BOOTCHECK FAIL: " + ex);
                return 1;
            }
        }

        if (args.Any(a => a.Equals("--bootrepair", StringComparison.OrdinalIgnoreCase)))
        {
            var logPath = Path.Combine(Path.GetTempPath(), "ZdenkoZachranMa-bootrepair.log");
            try
            {
                char letter = 'D';
                var letterArg = args.SkipWhile(a => !a.Equals("--bootrepair", StringComparison.OrdinalIgnoreCase)).Skip(1).FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(letterArg) && char.IsLetter(letterArg[0]))
                    letter = char.ToUpperInvariant(letterArg[0]);
                var parts = DiskCatalog.LoadAllAsync(CancellationToken.None).GetAwaiter().GetResult();
                var p = parts.FirstOrDefault(x => !x.IsImage && x.HasLetter && x.Letter == letter);
                if (p is null) { File.WriteAllText(logPath, "BOOTREPAIR FAIL: partícia sa nenašla"); return 3; }
                var lines = new List<string>();
                var analysis = BootAnalysisService.AnalyzeDiskAsync(p, parts, lines.Add, null,
                    CancellationToken.None).GetAwaiter().GetResult();
                var renew = args.Any(a => a.Equals("--renew-signature", StringComparison.OrdinalIgnoreCase));
                var result = BootRepairService.RepairAsync(analysis, renew, lines.Add, null,
                    CancellationToken.None).GetAwaiter().GetResult();
                lines.Add($"Success={result.Success} Backup={result.BackupFolder}");
                lines.Add(result.Summary);
                File.WriteAllLines(logPath, lines);
                return result.Success ? 0 : 1;
            }
            catch (Exception ex)
            {
                File.WriteAllText(logPath, "BOOTREPAIR FAIL: " + ex);
                return 1;
            }
        }

        if (args.Any(a => a.Equals("--bootconvert", StringComparison.OrdinalIgnoreCase)))
        {
            var logPath = Path.Combine(Path.GetTempPath(), "ZdenkoZachranMa-bootconvert.log");
            try
            {
                char letter = 'D';
                var letterArg = args.SkipWhile(a => !a.Equals("--bootconvert", StringComparison.OrdinalIgnoreCase)).Skip(1).FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(letterArg) && char.IsLetter(letterArg[0]))
                    letter = char.ToUpperInvariant(letterArg[0]);
                var parts = DiskCatalog.LoadAllAsync(CancellationToken.None).GetAwaiter().GetResult();
                var p = parts.FirstOrDefault(x => !x.IsImage && x.HasLetter && x.Letter == letter);
                if (p is null) { File.WriteAllText(logPath, "BOOTCONVERT FAIL: partícia sa nenašla"); return 3; }
                var lines = new List<string>();
                var analysis = BootAnalysisService.AnalyzeDiskAsync(p, parts, lines.Add, null,
                    CancellationToken.None).GetAwaiter().GetResult();
                var result = BootRepairService.ConvertMbrToGptAsync(analysis, lines.Add, null,
                    CancellationToken.None).GetAwaiter().GetResult();
                lines.Add($"Success={result.Success} Backup={result.BackupFolder}");
                lines.Add(result.Summary);
                File.WriteAllLines(logPath, lines);
                return result.Success ? 0 : 1;
            }
            catch (Exception ex)
            {
                File.WriteAllText(logPath, "BOOTCONVERT FAIL: " + ex);
                return 1;
            }
        }

        if (args.Any(a => a.Equals("--bootrecovery", StringComparison.OrdinalIgnoreCase)) ||
            args.Any(a => a.Equals("--bootoem", StringComparison.OrdinalIgnoreCase)))
        {
            var oem = args.Any(a => a.Equals("--bootoem", StringComparison.OrdinalIgnoreCase));
            var switchName = oem ? "--bootoem" : "--bootrecovery";
            var logPath = Path.Combine(Path.GetTempPath(), oem
                ? "ZdenkoZachranMa-bootoem.log"
                : "ZdenkoZachranMa-bootrecovery.log");
            try
            {
                char letter = 'D';
                var letterArg = args.SkipWhile(a => !a.Equals(switchName, StringComparison.OrdinalIgnoreCase)).Skip(1).FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(letterArg) && char.IsLetter(letterArg[0]))
                    letter = char.ToUpperInvariant(letterArg[0]);
                var parts = DiskCatalog.LoadAllAsync(CancellationToken.None).GetAwaiter().GetResult();
                var p = parts.FirstOrDefault(x => !x.IsImage && x.HasLetter && x.Letter == letter);
                if (p is null) { File.WriteAllText(logPath, "BOOTRECOVERY FAIL: partícia sa nenašla"); return 3; }
                var lines = new List<string>();
                var analysis = BootAnalysisService.AnalyzeDiskAsync(p, parts, lines.Add, null,
                    CancellationToken.None).GetAwaiter().GetResult();
                var image = oem ? analysis.OemImage : analysis.WinReImage;
                if (image is null) { File.WriteAllText(logPath, "BOOTRECOVERY FAIL: obraz sa nenašiel"); return 4; }
                var result = BootRepairService.AddRecoveryAsync(analysis, image, lines.Add, null,
                    CancellationToken.None).GetAwaiter().GetResult();
                lines.Add($"Success={result.Success} Backup={result.BackupFolder} Guid={result.EntryGuid}");
                lines.Add(result.Summary);
                File.WriteAllLines(logPath, lines);
                return result.Success ? 0 : 1;
            }
            catch (Exception ex)
            {
                File.WriteAllText(logPath, "BOOTRECOVERY FAIL: " + ex);
                return 1;
            }
        }

        if (args.Any(a => a.Equals("--surfacescan", StringComparison.OrdinalIgnoreCase)))
        {
            var logPath = Path.Combine(Path.GetTempPath(), "ZdenkoZachranMa-surfacescan.log");
            try
            {
                var rest = args.SkipWhile(a => !a.Equals("--surfacescan", StringComparison.OrdinalIgnoreCase))
                    .Skip(1).ToList();
                if (rest.Count < 1 || !int.TryParse(rest[0], out int diskNumber))
                {
                    File.WriteAllText(logPath, "SURFACESCAN FAIL: chýba číslo disku");
                    return 3;
                }
                var disks = DiskInfoCatalog.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
                var disk = disks.FirstOrDefault(d => d.Number == diskNumber);
                if (disk is null) { File.WriteAllText(logPath, "SURFACESCAN FAIL: disk sa nenašiel"); return 4; }
                int fullBlocks = SurfaceScanner.BlockCount(disk.Size);
                int firstBlock = rest.Count > 1 && int.TryParse(rest[1], out int f) ? f : 0;
                int lastBlock = rest.Count > 2 && int.TryParse(rest[2], out int l) ? l : fullBlocks - 1;
                var lines = new List<string>();
                var result = SurfaceScanner.Scan(disk, firstBlock, lastBlock,
                    null, lines.Add, CancellationToken.None);
                var report = Path.Combine(Path.GetTempPath(),
                    $"povrch-disk-{diskNumber}-{result.FirstBlock}-{result.LastBlock}.csv");
                result.SaveReport(report);
                lines.Add($"Success=True Report={report}");
                File.WriteAllLines(logPath, lines);
                return 0;
            }
            catch (Exception ex)
            {
                File.WriteAllText(logPath, "SURFACESCAN FAIL: " + ex);
                return 1;
            }
        }

        if (args.Any(a => a.Equals("--surfacerepair", StringComparison.OrdinalIgnoreCase)))
        {
            var logPath = Path.Combine(Path.GetTempPath(), "ZdenkoZachranMa-surfacerepair.log");
            try
            {
                var rest = args.SkipWhile(a => !a.Equals("--surfacerepair", StringComparison.OrdinalIgnoreCase))
                    .Skip(1).ToList();
                if (rest.Count < 2 || !int.TryParse(rest[0], out int diskNumber) ||
                    !long.TryParse(rest[1], out long offset))
                {
                    File.WriteAllText(logPath, "SURFACEREPAIR FAIL: chýba disk/offset");
                    return 3;
                }
                var disks = DiskInfoCatalog.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
                var disk = disks.FirstOrDefault(d => d.Number == diskNumber);
                if (disk is null) { File.WriteAllText(logPath, "SURFACEREPAIR FAIL: disk sa nenašiel"); return 4; }
                var lines = new List<string>();
                var result = SurfaceRepairService.RepairAsync(disk, new[] { offset }, null,
                    lines.Add, CancellationToken.None).GetAwaiter().GetResult();
                lines.Add($"Repaired={result.Repaired} Failed={result.Failed} Backup={result.BackupPath}");
                lines.Add(result.Summary);
                File.WriteAllLines(logPath, lines);
                return result.Failed == 0 ? 0 : 1;
            }
            catch (Exception ex)
            {
                File.WriteAllText(logPath, "SURFACEREPAIR FAIL: " + ex);
                return 1;
            }
        }

        if (args.Any(a => a.Equals("--diskerase", StringComparison.OrdinalIgnoreCase)))
        {
            var logPath = Path.Combine(Path.GetTempPath(), "ZdenkoZachranMa-diskerase.log");
            try
            {
                var numberArg = args.SkipWhile(a => !a.Equals("--diskerase", StringComparison.OrdinalIgnoreCase))
                    .Skip(1).FirstOrDefault();
                if (!int.TryParse(numberArg, out int diskNumber))
                {
                    File.WriteAllText(logPath, "DISKERASE FAIL: chýba číslo disku");
                    return 3;
                }

                var disks = DiskInfoCatalog.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
                var disk = disks.FirstOrDefault(d => d.Number == diskNumber);
                if (disk is null)
                {
                    File.WriteAllText(logPath, "DISKERASE FAIL: disk sa nenašiel");
                    return 4;
                }

                var letterArg = args.SkipWhile(a => !a.Equals("--letter", StringComparison.OrdinalIgnoreCase))
                    .Skip(1).FirstOrDefault();
                var labelArg = args.SkipWhile(a => !a.Equals("--label", StringComparison.OrdinalIgnoreCase))
                    .Skip(1).FirstOrDefault();
                var options = new EraseOptions
                {
                    FullWipe = args.Any(a => a.Equals("--full", StringComparison.OrdinalIgnoreCase)),
                    CreatePartition = !args.Any(a => a.Equals("--no-partition", StringComparison.OrdinalIgnoreCase)),
                    FileSystem = args.Any(a => a.Equals("--fat32", StringComparison.OrdinalIgnoreCase)) ? "FAT32" : "NTFS",
                    PartitionStyle = args.Any(a => a.Equals("--mbr", StringComparison.OrdinalIgnoreCase)) ? "MBR" : "GPT",
                    Letter = !string.IsNullOrWhiteSpace(letterArg) && char.IsLetter(letterArg[0])
                        ? char.ToUpperInvariant(letterArg[0])
                        : null,
                    Label = string.IsNullOrWhiteSpace(labelArg) ? "DATA" : labelArg
                };

                var lines = new List<string>();
                var result = DiskEraser.EraseAsync(disk, options, null, lines.Add, CancellationToken.None)
                    .GetAwaiter().GetResult();
                lines.Add($"Success={result.Success} Drive={result.DriveLetter}");
                lines.Add(result.Summary);
                File.WriteAllLines(logPath, lines);
                return result.Success ? 0 : 1;
            }
            catch (Exception ex)
            {
                File.WriteAllText(logPath, "DISKERASE FAIL: " + ex);
                return 1;
            }
        }

        if (args.Any(a => a.Equals("--selfupdate", StringComparison.OrdinalIgnoreCase)))
        {
            var logPath = Path.Combine(Path.GetTempPath(), "ZdenkoZachranMa-selfupdate.log");
            try
            {
                var info = UpdateService.CheckAsync(CancellationToken.None).GetAwaiter().GetResult();
                if (info is null)
                {
                    File.WriteAllText(logPath, "SELFUPDATE FAIL: feed sa nenačítal");
                    return 2;
                }
                File.WriteAllText(logPath,
                    $"latest={info.Version} current={AppInfo.VersionDisplay} available={info.Available}\n");
                if (!info.Available)
                    return 0;

                var result = UpdateInstaller.ApplyAsync(info, null, CancellationToken.None)
                    .GetAwaiter().GetResult();
                File.AppendAllText(logPath,
                    $"method={result.Method} exitNow={result.ExitNow}\n{result.Message}\n");
                return result.ExitNow ? 0 : 1;
            }
            catch (Exception ex)
            {
                File.WriteAllText(logPath, "SELFUPDATE FAIL: " + ex);
                return 1;
            }
        }

        if (args.Any(a => a.Equals("--uismoke", StringComparison.OrdinalIgnoreCase)))
        {
            ApplicationConfiguration.Initialize();
            var log = Path.Combine(Path.GetTempPath(), "ZdenkoZachranMa-uismoke.log");
            try
            {
                using (var prerequisites = new PrerequisitesForm(firstRun: true))
                {
                    prerequisites.CreateControl();
                }

                using var form = new MainForm(smoke: true)
                {
                    Opacity = 0,
                    ShowInTaskbar = false,
                    WindowState = FormWindowState.Minimized
                };
                form.Show();
                Application.DoEvents();
                form.Close();
                File.WriteAllText(log, "UISMOKE OK");
                return 0;
            }
            catch (Exception ex)
            {
                File.WriteAllText(log, "UISMOKE FAIL: " + ex);
                return 1;
            }
        }

        Directory.CreateDirectory(AppPaths.Logs);
        Log.Write($"{AppInfo.Name} start, verzia {typeof(Program).Assembly.GetName().Version}");

        if (!IsAdministrator())
        {
            MessageBox.Show(
                AppInfo.Name + " potrebuje spravu ako administrátor.\n\n" +
                "Spustite ho pravým kliknutím -> Spustiť ako správca.",
                AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 2;
        }

        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
        {
            Log.Error("Neošetrená chyba: " + e.Exception);
            MessageBox.Show(e.Exception.Message, AppInfo.Name + " - chyba",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
                Log.Error("Fatálna chyba: " + ex);
        };

        try
        {
            AppSettings.Load();
            if (!string.Equals(AppSettings.EnvironmentCheckedFor, AppInfo.Version,
                    StringComparison.OrdinalIgnoreCase))
            {
                List<PrerequisiteItem>? items = null;
                try
                {
                    items = PrerequisiteChecker.CheckAsync(
                        message => Log.Write("Kontrola prostredia: " + message),
                        CancellationToken.None).GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    Log.Warn("Kontrola prostredia zlyhala: " + ex.Message);
                }

                var missing = items?.Where(i => i.Required && !i.Ok).ToList() ?? new List<PrerequisiteItem>();
                var environmentOk = items is not null && missing.Count == 0;
                if (environmentOk)
                {
                    Log.Info("Kontrola prostredia: všetko je v poriadku.");
                }
                else if (missing.Count > 0)
                {
                    Log.Warn($"Kontrola prostredia: chýba {missing.Count} povinných položiek, spúšťam automatickú opravu.");
                    using var check = new PrerequisitesForm(firstRun: true, autoInstall: true,
                        preloaded: items);
                    check.ShowDialog();
                    environmentOk = check.AllRequiredOk;
                }

                if (environmentOk)
                {
                    AppSettings.EnvironmentCheckedFor = AppInfo.Version;
                    AppSettings.Save();
                }
                else
                {
                    Log.Warn("Kontrola prostredia sa nedokončila úplne; pri ďalšom spustení sa skúsi znova.");
                }
            }

            AppState.SafeMode = !PowerShellProbe.EnsureChecked();
            AppState.SafeModeReason = PowerShellProbe.Reason;
            if (AppState.SafeMode)
                Log.Warn("PowerShell nie je dostupný; aplikácia beží v obmedzenom režime. " +
                         AppState.SafeModeReason);

            Application.Run(new MainForm());
            return 0;
        }
        catch (Exception ex)
        {
            Log.Error("Spustenie zlyhalo: " + ex);
            MessageBox.Show(ex.Message, AppInfo.Name + " - chyba",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    private static void Walk(Control parent, int depth, List<string> lines)
    {
        foreach (Control c in parent.Controls)
        {
            var text = c is Label or Button ? (c.Text ?? "").Replace("\n", " ") : "";
            lines.Add(new string(' ', depth * 2) +
                      $"{c.GetType().Name} bounds={c.Bounds} visible={c.Visible} text=\"{text}\"");
            if (depth < 8) Walk(c, depth + 1, lines);
        }
    }

    private static bool IsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Pomalý zdroj pre test zrušenia načítavania v zálohe Záchrana súborov.</summary>
    private sealed class SlowRecoverySource : IRecoverySource
    {
        public string FileSystemName => "TEST";
        public string SourceName => "testovací zdroj";
        public int DiskNumber => -1;
        public long TotalBytes => 0;
        public List<RecoveryEntry> Entries { get; } = new();

        public void Load(bool includeDeleted, IProgress<ScanProgress>? progress, CancellationToken ct)
        {
            for (int i = 0; i < 100; i++)
            {
                ct.ThrowIfCancellationRequested();
                Thread.Sleep(50);
                progress?.Report(new ScanProgress(i, 100, "Test"));
            }
        }

        public void CopyFile(RecoveryEntry entry, Stream output, Action<long>? progress,
            CancellationToken ct, Action<string>? warn) => throw new NotSupportedException();

        public void Dispose() { }
    }
}
