using System.Diagnostics;
using NtfsRescue.Core;
using NtfsRescue.Util;

namespace NtfsRescue.Repair;

public sealed record EraseProgress(long BytesDone, long BytesTotal, string Phase, double BytesPerSecond);

public sealed class EraseOptions
{
    public bool FullWipe;
    public bool CreatePartition = true;
    public string FileSystem = "NTFS";
    public string PartitionStyle = "GPT";
    public char? Letter;
    public string Label = "DATA";
}

public sealed class EraseResult
{
    public bool Success;
    public string Summary = "";
    public string DriveLetter = "";
}

public static class DiskEraser
{
    private const int BlockSize = 4 * 1024 * 1024;
    private const long TwoTeraBytes = 2_199_023_255_552;

    public static async Task<EraseResult> EraseAsync(DiskInfo disk, EraseOptions options,
        IProgress<EraseProgress>? progress, Action<string> log, CancellationToken ct)
    {
        var safety = await WriteSafety.CheckAsync(disk, WriteIntent.Erase, ct).ConfigureAwait(false);
        if (!safety.Allowed)
            throw new InvalidOperationException(safety.Reason);
        if (safety.NeedsExtraConfirmation)
            log(safety.Reason);

        if (disk.Size <= 0)
            throw new InvalidOperationException("Neznáma veľkosť disku.");

        if (options.PartitionStyle.Equals("MBR", StringComparison.OrdinalIgnoreCase) &&
            disk.Size > TwoTeraBytes)
            throw new InvalidOperationException("Disk nad 2 TB nie je možné inicializovať ako MBR.");

        if (options.Letter is { } letter && IsLetterUsed(letter, disk.Number))
            throw new InvalidOperationException($"Písmeno {letter}: je už použité.");

        if (options.FullWipe)
        {
            log($"=== ÚPLNÉ PREPÍSANIE NULAMI: Disk {disk.Number} · {disk.Model} · {Fmt.Bytes(disk.Size)} ===");
            await WipeRawAsync(disk, progress, log, ct).ConfigureAwait(false);
            log("Disk bol prepísaný nulami.");
        }
        else
        {
            log($"=== ODSTRÁNENIE PARTÍCIÍ: Disk {disk.Number} · {disk.Model} · {Fmt.Bytes(disk.Size)} ===");
        }

        // Vyčistenie a vytvorenie partície cez diskpart.exe (bez PowerShellu).
        await DiskPartRunner.ClearAndCreateAsync(disk.Number, options, log, ct).ConfigureAwait(false);
        if (!options.FullWipe)
            log("Partície a dátové štruktúry boli odstránené.");

        string drive = "";
        if (options.CreatePartition)
        {
            drive = await FindDriveLetterAsync(disk.Number, options.Letter, ct).ConfigureAwait(false);
            log($"Vytvorená partícia {options.FileSystem} " +
                $"{(string.IsNullOrWhiteSpace(drive) ? "(bez písmena)" : drive + ":")}");
        }

        return new EraseResult
        {
            Success = true,
            DriveLetter = drive,
            Summary = options.FullWipe
                ? "Disk bol prepísaný nulami."
                : "Partície boli odstránené."
        };
    }

    private static async Task WipeRawAsync(DiskInfo disk, IProgress<EraseProgress>? progress,
        Action<string> log, CancellationToken ct)
    {
        try
        {
            await DiskPartRunner.SetOfflineAsync(disk.Number, true, log, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            log("Disk sa nepodarilo odpojiť: " + ex.Message + " Pokračujem online.");
        }

        var device = $@"\\.\PhysicalDrive{disk.Number}";
        log($"Otváram {device} pre zápis");

        try
        {
            using var stream = new FileStream(device, FileMode.Open, FileAccess.Write,
                FileShare.ReadWrite, BlockSize, FileOptions.SequentialScan);
            var buffer = new byte[BlockSize];
            int sectorSize = disk.SectorSize is 512 or 1024 or 2048 or 4096 ? disk.SectorSize : 512;
            long total = disk.Size - disk.Size % sectorSize;
            if (total <= 0) throw new InvalidOperationException("Neznáma veľkosť disku.");
            log($"Veľkosť sektora: {sectorSize} B; prepíšem {Fmt.Bytes(total)}.");
            long done = 0;
            var stopwatch = Stopwatch.StartNew();
            var lastReport = 0L;

            try
            {
                while (done < total)
                {
                    ct.ThrowIfCancellationRequested();
                    int count = (int)Math.Min(BlockSize, total - done);
                    count -= count % sectorSize;
                    if (count <= 0) break;
                    await stream.WriteAsync(buffer.AsMemory(0, count), ct).ConfigureAwait(false);
                    done += count;

                    if (stopwatch.ElapsedMilliseconds - lastReport >= 500 || done == total)
                    {
                        lastReport = stopwatch.ElapsedMilliseconds;
                        var speed = stopwatch.Elapsed.TotalSeconds > 0
                            ? done / stopwatch.Elapsed.TotalSeconds
                            : 0;
                        progress?.Report(new EraseProgress(done, total,
                            $"Prepísané {Fmt.Bytes(done)} / {Fmt.Bytes(total)}", speed));
                    }
                }

                await stream.FlushAsync(ct).ConfigureAwait(false);
                stream.Flush(true);
            }
            finally
            {
                try
                {
                    await DiskPartRunner.SetOfflineAsync(disk.Number, false, log, CancellationToken.None)
                        .ConfigureAwait(false);
                }
                catch { }
            }

            log("Verifikujem prvý a posledný sektor");
            using var raw = new RawDisk(disk.Number, sectorSize, disk.Size);
            int verifySize = (int)Math.Min(Math.Max(4096, sectorSize), total);
            byte[]? first = null;
            byte[]? last = null;
            try { first = raw.ReadBytes(0, verifySize); }
            catch (Exception ex) { log("Začiatok disku sa nepodarilo overiť: " + ex.Message); }
            try { last = raw.ReadBytes(Math.Max(0, total - verifySize), verifySize); }
            catch (Exception ex) { log("Koniec disku sa nepodarilo overiť: " + ex.Message); }

            if ((first is not null && first.Any(b => b != 0)) ||
                (last is not null && last.Any(b => b != 0)))
                throw new InvalidOperationException("Verifikácia zlyhala: na disku zostali nenulové dáta.");

            log(first is not null && last is not null
                ? "Verifikácia: prvý aj posledný sektor sú nulové."
                : "Zápis prebehol; časť overenia nebola dostupná.");
        }
        catch (OperationCanceledException)
        {
            log("Prepísanie bolo zrušené. Disk je čiastočne prepísaný.");
            throw;
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new IOException(
                "Disk sa nepodarilo otvoriť na zápis. Je disk v poriadku a máte administrátorské práva?", ex);
        }
    }

    private static async Task<string> FindDriveLetterAsync(int diskNumber, char? requested,
        CancellationToken ct)
    {
        if (requested is { } letter)
            return char.ToUpperInvariant(letter).ToString();

        var deadline = DateTime.UtcNow.AddSeconds(8);
        while (DateTime.UtcNow < deadline)
        {
            ct.ThrowIfCancellationRequested();
            foreach (var drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (string.IsNullOrEmpty(drive.Name) || drive.Name.Length < 2) continue;
                    char candidate = char.ToUpperInvariant(drive.Name[0]);
                    if (candidate is < 'D' or > 'Z') continue;
                    var location = VolumeMapper.Locate(candidate);
                    if (location.IsValid && location.DiskNumber == diskNumber)
                        return candidate.ToString();
                }
                catch { }
            }
            await Task.Delay(300, ct).ConfigureAwait(false);
        }
        return "";
    }

    private static bool IsLetterUsed(char letter, int targetDisk)
    {
        try
        {
            letter = char.ToUpperInvariant(letter);
            foreach (var drive in DriveInfo.GetDrives())
            {
                if (string.IsNullOrEmpty(drive.Name)) continue;
                if (char.ToUpperInvariant(drive.Name[0]) != letter) continue;

                // Písmeno na cieľovom disku sa po vyčistení uvoľní, preto ho
                // môžeme pre novú partíciu znova použiť.
                var location = VolumeMapper.Locate(letter);
                if (location.IsValid && location.DiskNumber == targetDisk)
                    continue;
                return true;
            }
            return false;
        }
        catch
        {
            return true;
        }
    }
}
