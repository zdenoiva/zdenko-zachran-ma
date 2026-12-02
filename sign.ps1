# Podpíše EXE a inštalátor, ak je dostupný certifikát a signtool.
# Certifikát sa vyberie v tomto poradí:
#   1. súbor z $env:ZDENKO_SIGN_PFX (+ $env:ZDENKO_SIGN_PFX_PASSWORD)
#   2. odtlačok z $env:ZDENKO_SIGN_THUMBPRINT
#   3. názov z $env:ZDENKO_SIGN_SUBJECT
#   4. prvý platný Code Signing certifikát v CurrentUser\My alebo LocalMachine\My
# Ak nič z toho nie je, podpis sa preskočí (exit 0), aby build nezlyhal.
param(
    [string[]]$Files
)

$ErrorActionPreference = "Stop"

if (-not $Files -or $Files.Count -eq 0) {
    throw "sign.ps1: chýba zoznam súborov na podpis."
}

function Find-SignTool {
    $cmd = Get-Command signtool.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }

    $roots = @()
    if (${env:ProgramFiles(x86)}) {
        $roots += (Join-Path ${env:ProgramFiles(x86)} "Windows Kits\10\bin")
    }
    if ($env:ProgramFiles) {
        $roots += (Join-Path $env:ProgramFiles "Windows Kits\10\bin")
    }
    $roots = $roots | Where-Object { Test-Path $_ }

    foreach ($root in $roots) {
        $found = Get-ChildItem $root -Recurse -Filter signtool.exe -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -match '\\x64\\signtool\.exe$' } |
            Sort-Object FullName -Descending |
            Select-Object -First 1
        if ($found) { return $found.FullName }
    }
    return $null
}

$signtool = Find-SignTool
if (-not $signtool) {
    Write-Host "Code signing: signtool.exe sa nenasiel - podpis preskoceny." -ForegroundColor Yellow
    exit 0
}

$certArgs = @()
$pfx = $env:ZDENKO_SIGN_PFX
$pfxPassword = $env:ZDENKO_SIGN_PFX_PASSWORD
$thumbprint = $env:ZDENKO_SIGN_THUMBPRINT
$subject = $env:ZDENKO_SIGN_SUBJECT

if ($pfx) {
    if (-not (Test-Path $pfx)) { throw "ZDENKO_SIGN_PFX neexistuje: $pfx" }
    $certArgs = @('/f', $pfx)
    if ($pfxPassword) { $certArgs += @('/p', $pfxPassword) }
}
elseif ($thumbprint) {
    $certArgs = @('/sha1', $thumbprint)
}
elseif ($subject) {
    $certArgs = @('/n', $subject)
}
else {
    $now = Get-Date
    $cert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert -ErrorAction SilentlyContinue |
        Where-Object { $_.NotAfter -gt $now } |
        Sort-Object NotAfter -Descending |
        Select-Object -First 1
    if (-not $cert) {
        $cert = Get-ChildItem Cert:\LocalMachine\My -CodeSigningCert -ErrorAction SilentlyContinue |
            Where-Object { $_.NotAfter -gt $now } |
            Sort-Object NotAfter -Descending |
            Select-Object -First 1
    }
    if (-not $cert) {
        Write-Host "Code signing: certifikat sa nenasiel - podpis preskoceny." -ForegroundColor Yellow
        exit 0
    }
    Write-Host "Code signing: pouzivam certifikat $($cert.Subject)" -ForegroundColor Cyan
    $certArgs = @('/sha1', $cert.Thumbprint)
}

foreach ($file in $Files) {
    if (-not (Test-Path $file)) { throw "sign.ps1: subor neexistuje: $file" }
    Write-Host "Podpisujem $([System.IO.Path]::GetFileName($file))..." -ForegroundColor Cyan

    $signed = $false
    foreach ($timestamp in @("http://timestamp.digicert.com", "http://timestamp.sectigo.com")) {
        & $signtool sign @certArgs /fd SHA256 /tr $timestamp /td SHA256 $file
        if ($LASTEXITCODE -eq 0) { $signed = $true; break }
        Write-Host "  Casova peciatka $timestamp zlyhala, skusam dalsiu..." -ForegroundColor Yellow
    }
    if (-not $signed) {
        # Bez siete skúsime aspoň podpis bez časovej pečiatky.
        & $signtool sign @certArgs /fd SHA256 $file
        if ($LASTEXITCODE -ne 0) { throw "Podpis zlyhal: $file" }
        Write-Host "  Podpis bez casovej peciatky." -ForegroundColor Yellow
    }

    & $signtool verify /pa /q $file
    if ($LASTEXITCODE -ne 0) { throw "Overenie podpisu zlyhalo: $file" }
    Write-Host "  Podpis OK." -ForegroundColor Green
}
