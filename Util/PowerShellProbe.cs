using System.Diagnostics;

namespace NtfsRescue.Util;

/// <summary>
/// Zistí, či je Windows PowerShell na tomto PC spustiteľný. Pri GPO/AppLocker
/// blokovaní sa výsledok zapamätá, aby každá operácia nečakala na timeout.
/// </summary>
public static class PowerShellProbe
{
    private static readonly object Gate = new();
    private static int _state; // 0 = nezistené, 1 = dostupný, 2 = nedostupný
    private static string _reason = "";

    public static string PowerShellPath =>
        Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");

    public static string Reason => _reason;
    public static bool IsAvailable => EnsureChecked();
    public static bool IsUnavailable => !EnsureChecked();

    public static bool EnsureChecked(int timeoutMs = 8000)
    {
        int state = Volatile.Read(ref _state);
        if (state != 0) return state == 1;

        lock (Gate)
        {
            state = Volatile.Read(ref _state);
            if (state != 0) return state == 1;

            if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ZDENKO_NO_POWERSHELL")))
            {
                _reason = "Vypnuté premennou ZDENKO_NO_POWERSHELL.";
                Volatile.Write(ref _state, 2);
                return false;
            }

            if (!File.Exists(PowerShellPath))
            {
                _reason = "powershell.exe sa nenašiel.";
                Volatile.Write(ref _state, 2);
                return false;
            }

            try
            {
                var psi = new ProcessStartInfo(PowerShellPath,
                    "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"exit 0\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };

                using var process = Process.Start(psi);
                if (process is null)
                {
                    _reason = "PowerShell sa nepodarilo spustiť.";
                    Volatile.Write(ref _state, 2);
                    return false;
                }

                if (!process.WaitForExit(timeoutMs))
                {
                    try { process.Kill(entireProcessTree: true); } catch { }
                    _reason = $"PowerShell neodpovedal do {timeoutMs / 1000} s.";
                    Volatile.Write(ref _state, 2);
                    return false;
                }

                if (process.ExitCode != 0)
                {
                    _reason = $"PowerShell skončil s kódom {process.ExitCode}.";
                    Volatile.Write(ref _state, 2);
                    return false;
                }

                _reason = "";
                Volatile.Write(ref _state, 1);
                return true;
            }
            catch (Exception ex)
            {
                _reason = "PowerShell sa nedá spustiť: " + ex.Message;
                Volatile.Write(ref _state, 2);
                return false;
            }
        }
    }

    /// <summary>Vyžaduje PowerShell; inak vyhodí zrozumiteľnú výnimku.</summary>
    public static void Require(string operation)
    {
        if (EnsureChecked()) return;
        throw new InvalidOperationException(
            $"Operácia „{operation}“ vyžaduje Windows PowerShell, ktorý je na tomto PC " +
            $"zablokovaný alebo nedostupný ({_reason}). Čítanie, skenovanie a záchrana súborov " +
            "fungujú aj bez neho; opravy zápisom a vymazanie disku nie sú v tomto režime dostupné.");
    }

    public static void ResetForTests()
    {
        lock (Gate)
        {
            _state = 0;
            _reason = "";
        }
    }
}
