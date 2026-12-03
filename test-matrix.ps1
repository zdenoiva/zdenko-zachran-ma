# Automatická testovacia matica pre Zdenko, zachráň ma!
# Použitie:
#   .\test-matrix.ps1                       # základné testy na disku 1
#   .\test-matrix.ps1 -Disk 1 -Letter D     # konkrétny disk a písmeno
#   .\test-matrix.ps1 -IncludeVhd           # aj dočasný VHDX test diskpartu (vyžaduje elevation)
#   .\test-matrix.ps1 -NoElevation          # bez RunAs (obmedzené testy)
param(
    [string]$Exe = "",
    [int]$Disk = 1,
    [string]$Letter = "D",
    [switch]$IncludeVhd,
    [switch]$NoElevation
)

$ErrorActionPreference = "Stop"
Push-Location $PSScriptRoot
try {
    if ([string]::IsNullOrWhiteSpace($Exe)) {
        $dist = Join-Path $PSScriptRoot "dist\ZachranaDisku.exe"
        $Exe = if (Test-Path $dist) { $dist } else {
            Join-Path $PSScriptRoot "bin\Debug\net10.0-windows\ZachranaDisku.exe"
        }
    }
    if (-not (Test-Path $Exe)) { throw "Nenašiel sa EXE: $Exe" }

    $appInfo = Get-Content (Join-Path $PSScriptRoot "Util\AppInfo.cs") -Raw
    $version = [regex]::Match($appInfo, 'VersionDisplay\s*=\s*"([^"]+)"').Groups[1].Value
    $reportPath = Join-Path $PSScriptRoot "dist\test-matrix-$(Get-Date -Format 'yyyyMMdd-HHmm').md"

    $results = New-Object System.Collections.Generic.List[object]
    function Add-Result([string]$name, [bool]$ok, [string]$detail = "", [bool]$critical = $true) {
        $results.Add([pscustomobject]@{ Name = $name; Ok = $ok; Detail = $detail; Critical = $critical })
    }

    function Invoke-App([string]$name, [string[]]$arguments) {
        Write-Host "Test: $name..."
        $argLine = ($arguments | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) -join ' '
        $params = @{
            FilePath = $Exe
            ArgumentList = $argLine
            Wait = $true
            PassThru = $true
        }
        # Aplikácia má v manifeste requireAdministrator, eleváciu si vyžiada sama.
        $process = Start-Process @params
        Write-Host "  exit=$($process.ExitCode)"
        return $process.ExitCode
    }

    function Read-Log([string]$name) {
        $path = Join-Path $env:TEMP ("ZdenkoZachranMa-" + $name + ".log")
        if (Test-Path $path) { return (Get-Content $path -Raw -Encoding UTF8) }
        return ""
    }

    function Reset-Log([string]$name) {
        $path = Join-Path $env:TEMP ("ZdenkoZachranMa-" + $name + ".log")
        Remove-Item $path -ErrorAction SilentlyContinue
        return $path
    }

    # --- základné testy ---
    $code = Invoke-App "selftest" @("--selftest")
    Add-Result "Selftest" ($code -eq 0) "exit=$code"

    $code = Invoke-App "uismoke" @("--uismoke")
    Add-Result "UI smoke" ($code -eq 0) "exit=$code"

    Reset-Log "checkenv" | Out-Null
    $code = Invoke-App "checkenv" @("--checkenv")
    $checkenv = Read-Log "checkenv"
    Add-Result "Kontrola prostredia" ($code -eq 0 -and $checkenv.Contains("REQUIRED_MISSING=0")) "exit=$code"

    Reset-Log "catalog" | Out-Null
    $code = Invoke-App "catalog" @("--catalog")
    $catalog = Read-Log "catalog"
    $catalogOk = $code -eq 0 -and $catalog.Length -gt 0 -and
        ($catalog -match "NTFS|FAT32|exFAT|BitLocker|ReFS|ext4|APFS|Btrfs|XFS|LUKS")
    Add-Result "Katalóg diskov" $catalogOk "exit=$code"

    Reset-Log "diagnosedisk" | Out-Null
    $code = Invoke-App "diagnosedisk" @("--diagnosedisk", "$Disk")
    $diag = Read-Log "diagnosedisk"
    Add-Result "Diagnostika disku $Disk" ($code -eq 0 -and $diag.Contains("actions=")) "exit=$code"

    Reset-Log "catalog" | Out-Null
    $code = Invoke-App "catalog-nops" @("--nopowershell", "--catalog")
    $catalogNops = Read-Log "catalog"
    $catalogNopsOk = $code -eq 0 -and $catalogNops.Length -gt 0 -and
        ($catalogNops -match "NTFS|FAT32|exFAT|BitLocker|ReFS|ext4|APFS|Btrfs|XFS|LUKS")
    Add-Result "Katalóg bez PowerShellu" $catalogNopsOk "exit=$code"

    Reset-Log "diagnosedisk" | Out-Null
    $code = Invoke-App "diagnose-nops" @("--nopowershell", "--diagnosedisk", "$Disk")
    $diagNops = Read-Log "diagnosedisk"
    Add-Result "Diagnostika bez PowerShellu" ($code -eq 0 -and $diagNops.Contains("actions=")) "exit=$code"

    Reset-Log "bootcheck" | Out-Null
    $code = Invoke-App "bootcheck" @("--bootcheck", $Letter)
    $boot = Read-Log "bootcheck"
    Add-Result "Boot analýza $Letter" ($code -eq 0 -and $boot.Contains("Disk=")) "exit=$code"

    $probeJson = Join-Path $env:TEMP "ZdenkoZachranMa-erase-probe.json"
    Remove-Item $probeJson -ErrorAction SilentlyContinue
    $code = Invoke-App "erase-probe" @("--erase-probe", "$Disk")
    Add-Result "Secure erase probe" ($code -eq 0 -and (Test-Path $probeJson)) "exit=$code"

    # --- voliteľný VHDX test diskpartu ---
    $vhdDetail = "preskočené (bez -IncludeVhd)"
    if ($IncludeVhd) {
        $isAdmin = ([Security.Principal.WindowsPrincipal]::new(
                [Security.Principal.WindowsIdentity]::GetCurrent())
            ).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
        if (-not $isAdmin) {
            $vhdDetail = "preskočené (test matrix nie je spustená ako administrátor)"
            Add-Result "VHDX diskpart" $vhdDetail
        }
        else {
            $vhd = Join-Path $env:TEMP ("zdenko-matrix-" + [guid]::NewGuid().ToString("N") + ".vhdx")
            try {
                $before = @(Get-Disk | Select-Object -ExpandProperty Number)
                $script1 = Join-Path $env:TEMP "zdenko-matrix-create.txt"
                Set-Content $script1 -Encoding ASCII -Value @(
                    "create vdisk file=`"$vhd`" maximum=1024 type=expandable",
                    "select vdisk file=`"$vhd`"",
                    "attach vdisk",
                    "exit")
                diskpart /s $script1 | Out-Null
                Start-Sleep -Seconds 2
                $after = @(Get-Disk | Select-Object -ExpandProperty Number)
                $newDisk = @($after | Where-Object { $_ -notin $before }) | Select-Object -First 1
                if ($null -eq $newDisk) { throw "Nový VHDX disk sa nenašiel" }

                Reset-Log "diskparttest" | Out-Null
                $code = Invoke-App "diskparttest" @("--diskparttest", "$newDisk")
                $dp = Read-Log "diskparttest"
                $d = Get-Disk -Number $newDisk
                $vol = Get-Volume | Where-Object FileSystemLabel -eq "ZDENKO TEST" |
                    Select-Object -First 1
                $ok = $code -eq 0 -and $dp.Contains("DISKPARTTEST OK") -and
                      $d.PartitionStyle -eq "GPT" -and $null -ne $vol
                $vhdDetail = "exit=$code style=$($d.PartitionStyle) volume=$($vol.DriveLetter):"
                Add-Result "VHDX diskpart" $ok $vhdDetail
            }
            catch {
                $vhdDetail = "FAIL: $($_.Exception.Message)"
                Add-Result "VHDX diskpart" $vhdDetail
            }
            finally {
                try {
                    $script2 = Join-Path $env:TEMP "zdenko-matrix-detach.txt"
                    Set-Content $script2 -Encoding ASCII -Value @(
                        "select vdisk file=`"$vhd`"",
                        "detach vdisk",
                        "exit")
                    diskpart /s $script2 | Out-Null
                    Start-Sleep -Seconds 2
                } catch { }
                Remove-Item $vhd -Force -ErrorAction SilentlyContinue
            }
        }
    }

    # --- prostredie ---
    $os = Get-CimInstance Win32_OperatingSystem -ErrorAction SilentlyContinue
    $isAdminNow = ([Security.Principal.WindowsPrincipal]::new(
            [Security.Principal.WindowsIdentity]::GetCurrent())
        ).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    $wmiOk = $false
    try {
        Get-CimInstance -Namespace root\Microsoft\Windows\Storage -ClassName MSFT_Disk `
            -ErrorAction Stop | Out-Null
        $wmiOk = $true
    } catch { }
    $diskpartOk = Test-Path (Join-Path $env:SystemRoot "System32\diskpart.exe")
    $powerShellOk = Test-Path (Join-Path $env:SystemRoot "System32\WindowsPowerShell\v1.0\powershell.exe")

    $envLines = @()
    $envLines += "- Počítač: $env:COMPUTERNAME"
    $envLines += "- Windows: $($os.Caption) $($os.Version) build $($os.BuildNumber) $($os.OSArchitecture)"
    $envLines += "- Jazyk: $([Globalization.CultureInfo]::CurrentCulture.Name)"
    $envLines += "- PowerShell: $($PSVersionTable.PSVersion) (dostupný: $powerShellOk)"
    $envLines += "- WMI Storage: $wmiOk"
    $envLines += "- diskpart.exe: $diskpartOk"
    $envLines += "- Administrátor: $isAdminNow"
    $envLines += "- EXE: $Exe"
    $envLines += "- Verzia: $version"

    $diskLines = @("| Disk | Model | Bus | Štýl | Sektor | Veľkosť | Systém |",
        "|---:|---|---|---|---:|---:|---|")
    try {
        foreach ($d in Get-Disk | Sort-Object Number) {
            $diskLines += "| $($d.Number) | $($d.FriendlyName) | $($d.BusType) | " +
                "$($d.PartitionStyle) | $($d.LogicalSectorSize) | " +
                "$([math]::Round($d.Size / 1GB, 1)) GB | $($d.IsSystem) |"
        }
    } catch { }

    $failed = @($results | Where-Object { $_.Critical -and -not $_.Ok })
    $passed = @($results | Where-Object { $_.Ok }).Count
    $summary = if ($failed.Count -eq 0) {
        "**VŠETKY TESTY PREŠLI** ($passed/$($results.Count))"
    } else {
        "**ZLYHALO: $($failed.Count)** ($passed/$($results.Count) prešlo)"
    }

    $md = New-Object System.Collections.Generic.List[string]
    $md.Add("# Test matrix — Zdenko, zachráň ma! $version")
    $md.Add("")
    $md.Add("Dátum: $(Get-Date -Format 'yyyy-MM-dd HH:mm')")
    $md.Add("")
    $md.Add($summary)
    $md.Add("")
    $md.Add("## Prostredie")
    $md.AddRange([string[]]$envLines)
    $md.Add("")
    $md.Add("## Disky")
    $md.AddRange([string[]]$diskLines)
    $md.Add("")
    $md.Add("## Testy")
    $md.Add("| Test | Výsledok | Detail |")
    $md.Add("|---|---|---|")
    foreach ($r in $results) {
        $state = if ($r.Ok) { "OK" } elseif ($r.Critical) { "CHYBA" } else { "preskočené" }
        $md.Add("| $($r.Name) | $state | $($r.Detail) |")
    }
    $md.Add("")
    $md.Add("## VHDX")
    $md.Add($vhdDetail)
    $md.Add("")
    $md.Add("## Poznámka")
    $md.Add("Táto matica je neinvazívna. VHDX test sa vykonáva len s parametrom ``-IncludeVhd``")
    $md.Add("a formátuje výhradne dočasný virtuálny disk, ktorý sa na konci odpojí a zmaže.")

    New-Item -ItemType Directory -Path (Split-Path $reportPath) -Force | Out-Null
    $md | Set-Content $reportPath -Encoding UTF8

    Write-Host $summary -ForegroundColor ($(if ($failed.Count -eq 0) { "Green" } else { "Red" }))
    Write-Host "Report: $reportPath"
    if ($failed.Count -gt 0) { exit 1 }
    exit 0
}
finally {
    Pop-Location
}
