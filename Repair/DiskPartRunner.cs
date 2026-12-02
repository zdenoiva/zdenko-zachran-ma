using System.Globalization;
using System.Text;
using NtfsRescue.Core;
using NtfsRescue.Util;

namespace NtfsRescue.Repair;

public sealed record DiskPartResult(int ExitCode, string Output)
{
    public bool Success => ExitCode == 0 && !DiskPartRunner.LooksLikeError(Output);
    public string LastLine => Output
        .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
        .LastOrDefault()?.Trim() ?? "";
}

/// <summary>
/// Bezpečné volanie diskpart.exe cez dočasný skript. Nepotrebuje PowerShell,
/// takže funguje aj v obmedzenom režime.
/// </summary>
public static class DiskPartRunner
{
    private static string Exe => Path.Combine(Environment.SystemDirectory, "diskpart.exe");

    public static async Task<DiskPartResult> RunAsync(string script, Action<string> log,
        CancellationToken ct)
    {
        if (!File.Exists(Exe))
            throw new InvalidOperationException("Na tomto systéme chýba diskpart.exe.");

        var path = Path.Combine(Path.GetTempPath(), $"zdenko-diskpart-{Guid.NewGuid():N}.txt");
        Encoding encoding;
        try
        {
            encoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.ANSICodePage);
        }
        catch
        {
            encoding = Encoding.ASCII;
        }

        try
        {
            await File.WriteAllTextAsync(path, script.TrimEnd() + "\r\nexit\r\n", encoding, ct)
                .ConfigureAwait(false);

            var result = await ProcessRunner.RunAsync(Exe, new[] { "/s", path }, log, ct,
                timeoutMs: 0).ConfigureAwait(false);
            var part = new DiskPartResult(result.ExitCode, result.Output);
            if (!part.Success)
                throw new InvalidOperationException(
                    "DiskPart zlyhal" +
                    (string.IsNullOrWhiteSpace(part.LastLine) ? "." : ": " + part.LastLine));
            return part;
        }
        finally
        {
            try { File.Delete(path); } catch { }
        }
    }

    public static async Task SetOfflineAsync(int diskNumber, bool offline, Action<string> log,
        CancellationToken ct)
    {
        try
        {
            await RunAsync($"select disk {diskNumber}\r\n{(offline ? "offline disk" : "online disk")}",
                log, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (IsAlreadyState(ex.Message, offline))
        {
            log(offline ? "Disk je už offline." : "Disk je už online.");
        }
    }

    public static async Task ClearAndCreateAsync(int diskNumber, EraseOptions options,
        Action<string> log, CancellationToken ct)
    {
        // DiskPart vráti chybu, ak je disk už online; to nie je problém.
        await SetOfflineAsync(diskNumber, false, log, ct).ConfigureAwait(false);

        var baseScript = new StringBuilder();
        baseScript.AppendLine($"select disk {diskNumber}");
        baseScript.AppendLine("attributes disk clear readonly");
        baseScript.AppendLine("clean");

        if (!options.CreatePartition)
        {
            await RunAsync(baseScript.ToString(), log, ct).ConfigureAwait(false);
            return;
        }

        baseScript.AppendLine(options.PartitionStyle.Equals("MBR", StringComparison.OrdinalIgnoreCase)
            ? "convert mbr"
            : "convert gpt");
        baseScript.AppendLine("create partition primary");
        await RunAsync(baseScript.ToString(), log, ct).ConfigureAwait(false);

        // Na GPT sa pred dátovú partíciu vytvorí 16 MB MSR, preto treba
        // vybrať najväčšiu dátovú partíciu, nie pevne číslo 1.
        int partition = WmiCatalog.GetLargestDataPartitionNumber(diskNumber);
        if (partition <= 0)
            partition = options.PartitionStyle.Equals("MBR", StringComparison.OrdinalIgnoreCase) ? 1 : 2;

        var fs = options.FileSystem.Equals("FAT32", StringComparison.OrdinalIgnoreCase)
            ? "fat32"
            : "ntfs";
        var label = SanitizeLabel(options.Label);
        var formatScript = new StringBuilder();
        formatScript.AppendLine($"select disk {diskNumber}");
        formatScript.AppendLine($"select partition {partition}");
        formatScript.AppendLine(string.IsNullOrWhiteSpace(label)
            ? $"format fs={fs} quick"
            : $"format fs={fs} quick label=\"{label}\"");
        await RunAsync(formatScript.ToString(), log, ct).ConfigureAwait(false);

        if (options.Letter is { } letter)
        {
            await RunAsync(
                $"select disk {diskNumber}\r\nselect partition {partition}\r\n" +
                $"assign letter={char.ToUpperInvariant(letter)}", log, ct).ConfigureAwait(false);
        }
        else
        {
            try
            {
                await RunAsync(
                    $"select disk {diskNumber}\r\nselect partition {partition}\r\nassign", log, ct)
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                log("Automatické priradenie písmena zlyhalo: " + ex.Message);
            }
        }
    }

    internal static bool LooksLikeError(string output)
    {
        if (string.IsNullOrWhiteSpace(output)) return false;
        return ContainsAny(output,
            "error", "chyba", "zlyhal", "failed", "invalid", "not selected", "nie je vybraný",
            "fehler", "ungültig", "ungultig", "nicht ausgewählt", "nicht ausgewahlt",
            "erreur", "non sélectionné", "non selectionne",
            "błąd", "blad", "nie wybrano",
            "hiba", "nincs kiválasztva",
            "errore", "non selezionato",
            "no seleccionado");
    }

    private static bool IsAlreadyState(string message, bool offline)
        => offline
            ? ContainsAny(message, "already offline", "bereits offline", "déjà hors ligne",
                "deja hors ligne", "już offline", "juz offline", "již offline", "jiz offline",
                "már offline", "mar offline")
            : ContainsAny(message, "already online", "bereits online", "déjà en ligne",
                "deja en ligne", "już online", "juz online", "již online", "jiz online",
                "már online", "mar online");

    private static bool ContainsAny(string text, params string[] values)
        => values.Any(v => text.Contains(v, StringComparison.OrdinalIgnoreCase));

    private static string SanitizeLabel(string label)
    {
        if (string.IsNullOrWhiteSpace(label)) return "";
        var clean = new string(label
            .Where(c => c is not ('"' or '\r' or '\n' or '\t'))
            .Take(32)
            .ToArray())
            .Trim();
        return clean;
    }
}
