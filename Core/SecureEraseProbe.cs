using System.Text;

namespace NtfsRescue.Core;

/// <summary>
/// Zistené schopnosti secure erase pre jeden disk. Len čítanie – žiadny
/// deštruktívny príkaz sa tu nevykonáva.
/// </summary>
public sealed class SecureEraseCapabilities
{
    public int DiskNumber;
    public string Model = "";
    public string Serial = "";
    public string Firmware = "";
    public string BusType = "";
    public long Size;
    public int SectorSize;
    public bool IsNvme;
    public bool IsAta;
    public bool ProbeOk;
    public string ProbeError = "";

    public bool SecuritySupported;
    public bool SecurityEnabled;
    public bool SecurityLocked;
    public bool SecurityFrozen;
    public bool EnhancedEraseSupported;
    public bool EnhancedEraseEnabled;

    public bool NvmeFormatNvm;
    public bool NvmeCryptoErase;
    public bool NvmeBlockErase;
    public bool NvmeOverwrite;
    public uint NvmeFna;
    public uint NvmeSanicap;

    public bool CanAttempt;
    public string Reason = "";
    public string TransportWarning = "";

    public string Summary
    {
        get
        {
            if (!ProbeOk) return "nedostupné";
            if (IsNvme)
            {
                var parts = new List<string>();
                if (NvmeFormatNvm) parts.Add("Format NVM");
                if (NvmeCryptoErase) parts.Add("crypto erase");
                if (NvmeBlockErase) parts.Add("block erase");
                if (NvmeOverwrite) parts.Add("overwrite");
                return parts.Count == 0 ? "NVMe bez sanitize/format" : "NVMe " + string.Join(", ", parts);
            }
            if (IsAta)
            {
                if (!SecuritySupported) return "ATA bez Security feature set";
                if (SecurityLocked) return "ATA Security – zamknuté";
                if (SecurityFrozen) return "ATA Security – frozen";
                return EnhancedEraseSupported ? "ATA Security Erase (enhanced)" : "ATA Security Erase";
            }
            return "neznámy typ disku";
        }
    }

    public string ToMarkdown()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"## Disk {DiskNumber} – {Model}");
        sb.AppendLine();
        sb.AppendLine($"- Sériové číslo: `{Serial}`");
        sb.AppendLine($"- Firmware: `{Firmware}`");
        sb.AppendLine($"- Zbernica: {BusType}");
        sb.AppendLine($"- Veľkosť: {Size} B, sektor {SectorSize} B");
        sb.AppendLine($"- Typ: {(IsNvme ? "NVMe" : IsAta ? "ATA/SATA" : "neznámy")}");
        sb.AppendLine($"- Detekcia: {(ProbeOk ? "OK" : "zlyhala – " + ProbeError)}");
        if (IsAta)
        {
            sb.AppendLine($"- ATA Security: supported={SecuritySupported}, enabled={SecurityEnabled}, " +
                          $"locked={SecurityLocked}, frozen={SecurityFrozen}");
            sb.AppendLine($"- Enhanced erase: supported={EnhancedEraseSupported}, " +
                          $"enabled={EnhancedEraseEnabled}");
        }
        if (IsNvme)
        {
            sb.AppendLine($"- NVMe FNA=0x{NvmeFna:X2}, SANICAP=0x{NvmeSanicap:X8}");
            sb.AppendLine($"- Format NVM={NvmeFormatNvm}, crypto={NvmeCryptoErase}, " +
                          $"block={NvmeBlockErase}, overwrite={NvmeOverwrite}");
        }
        if (!string.IsNullOrWhiteSpace(TransportWarning))
            sb.AppendLine($"- Doprava: {TransportWarning}");
        sb.AppendLine($"- Možné testovať: {(CanAttempt ? "ÁNO" : "NIE")}" +
                      (string.IsNullOrWhiteSpace(Reason) ? "" : " – " + Reason));
        sb.AppendLine();
        return sb.ToString();
    }
}

public static class SecureEraseProbe
{
    public static SecureEraseCapabilities Query(DiskInfo disk, CancellationToken ct)
    {
        var result = new SecureEraseCapabilities
        {
            DiskNumber = disk.Number,
            Model = disk.Model,
            Serial = disk.Serial,
            BusType = disk.BusType,
            Size = disk.Size,
            SectorSize = disk.SectorSize
        };

        try
        {
            if (disk.IsCurrentSystem)
            {
                result.CanAttempt = false;
                result.Reason = "Systémový disk sa neprobeuje a nesmie byť cieľom secure erase.";
                return result;
            }

            var write = WriteSafety.CheckAsync(disk, WriteIntent.Erase, ct)
                .GetAwaiter().GetResult();
            result.CanAttempt = write.Allowed;
            if (!write.Allowed) result.Reason = write.Reason;

            if (disk.BusType.Contains("USB", StringComparison.OrdinalIgnoreCase))
                result.TransportWarning =
                    "USB mostík môže blokovať ATA Secure Erase; ideálne je priame SATA.";

            bool nvme = disk.BusType.Contains("NVMe", StringComparison.OrdinalIgnoreCase) ||
                        disk.Model.Contains("NVME", StringComparison.OrdinalIgnoreCase);
            if (nvme)
            {
                result.IsNvme = true;
                var id = NvmeSmart.QueryIdentify(disk.Number);
                if (id is not { Available: true })
                {
                    result.ProbeError = NvmeSmart.LastError;
                    result.CanAttempt = false;
                    result.Reason = "NVMe Identify Controller nie je dostupný.";
                    return result;
                }

                result.ProbeOk = true;
                result.Serial = id.Serial;
                result.Model = id.Model;
                result.Firmware = id.Firmware;
                result.NvmeFna = id.FormatNvmAttributes;
                result.NvmeSanicap = id.SanitizeCapabilities;
                result.NvmeFormatNvm = id.FormatNvmSupported;
                result.NvmeCryptoErase = id.CryptoEraseSupported;
                result.NvmeBlockErase = id.BlockEraseSupported;
                result.NvmeOverwrite = id.OverwriteSupported;

                if (!result.NvmeFormatNvm && !result.NvmeCryptoErase &&
                    !result.NvmeBlockErase && !result.NvmeOverwrite)
                {
                    result.CanAttempt = false;
                    result.Reason = "NVMe nehlási Format NVM ani Sanitize.";
                }
            }
            else
            {
                result.IsAta = true;
                var id = AtaSmart.ReadIdentifyInfo(disk.Number, 5000, disk.Model);
                if (id is null)
                {
                    result.ProbeError = AtaSmart.LastError;
                    result.CanAttempt = false;
                    result.Reason = "ATA IDENTIFY DEVICE nie je dostupné.";
                    return result;
                }

                result.ProbeOk = true;
                result.Serial = id.Serial;
                result.Model = id.Model;
                result.Firmware = id.Firmware;
                result.SecuritySupported = id.SecuritySupported;
                result.SecurityEnabled = id.SecurityEnabled;
                result.SecurityLocked = id.SecurityLocked;
                result.SecurityFrozen = id.SecurityFrozen;
                result.EnhancedEraseSupported = id.EnhancedEraseSupported;
                result.EnhancedEraseEnabled = id.EnhancedEraseEnabled;

                if (!result.SecuritySupported)
                {
                    result.CanAttempt = false;
                    result.Reason = "Disk nepodporuje ATA Security feature set.";
                }
                else if (result.SecurityLocked)
                {
                    result.CanAttempt = false;
                    result.Reason = "ATA Security je zamknuté – najprv ho odomknite.";
                }
                else if (result.SecurityFrozen)
                {
                    result.CanAttempt = false;
                    result.Reason = "ATA Security je frozen – po reštarte alebo odpojení/napojení to skúste znova.";
                }
            }
        }
        catch (Exception ex)
        {
            result.ProbeOk = false;
            result.ProbeError = ex.Message;
            result.CanAttempt = false;
            result.Reason = "Detekcia zlyhala: " + ex.Message;
        }

        return result;
    }
}
