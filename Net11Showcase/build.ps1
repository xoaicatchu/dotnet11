# Build + test + smoke run cho Net11Showcase. Log ghi vào .\logs\
# Dùng SDK .NET 11 có sẵn; nếu chưa có thì cài cục bộ vào .\.dotnet (không cần admin, xoá thư mục là gỡ).
param([switch]$SkipSmoke)
$ErrorActionPreference = 'Continue'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root
New-Item -ItemType Directory -Force -Path "$root\logs" | Out-Null
$log = "$root\logs\build.log"
Remove-Item $log -ErrorAction SilentlyContinue
function Log($m) { Write-Host $m; Add-Content -Path $log -Value $m -Encoding UTF8 }
function Run($title, [scriptblock]$cmd) {
  Log "===== $title ====="
  & $cmd 2>&1 | ForEach-Object { Log "$_" }
  $code = $LASTEXITCODE
  Log "EXIT($title)=$code"
  return [int]$code
}

Log "START $(Get-Date -Format o)"
# Dừng bản đang chạy (run.cmd) để không khoá DLL / cổng 5080
Get-Process -Name Net11Showcase -ErrorAction SilentlyContinue | Stop-Process -Force
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

$has11 = $false
try { $has11 = (& dotnet --list-sdks 2>$null) -match '^11\.' } catch {}
if (-not $has11) {
  $local = "$root\.dotnet"
  if (-not (Test-Path "$local\dotnet.exe")) {
    Log "SDK 11 not found -> installing to $local"
    Invoke-WebRequest https://dot.net/v1/dotnet-install.ps1 -OutFile "$root\logs\dotnet-install.ps1" -UseBasicParsing
    & "$root\logs\dotnet-install.ps1" -Channel 11.0 -InstallDir $local 2>&1 | ForEach-Object { Log "$_" }
  }
  $env:DOTNET_ROOT = $local
  $env:PATH = "$local;$env:PATH"
}

$null = Run 'dotnet --info' { dotnet --info }
Log "===== signature check (SDK do Microsoft ky) ====="
$dn = (Get-Command dotnet).Source
foreach ($f in @($dn, "$root\logs\dotnet-install.ps1")) {
  if (Test-Path $f) { $sig = Get-AuthenticodeSignature $f; Log ("{0} | {1} | {2}" -f $f, $sig.Status, $sig.SignerCertificate.Subject) }
}
$b = Run 'build' { dotnet build "$root\Net11Showcase.slnx" -c Debug -v minimal }
if ($b -eq 0) {
  $t = Run 'test' { dotnet test "$root\Net11Showcase.slnx" --no-build -v minimal }
}

if (-not $SkipSmoke -and $b -eq 0) {
  Log "===== smoke ====="
  $smoke = "$root\logs\smoke.log"; Remove-Item $smoke -ErrorAction SilentlyContinue
  $p = Start-Process dotnet -ArgumentList "run --no-build --project `"$root\src\Net11Showcase`" --urls http://localhost:5080" `
        -PassThru -WindowStyle Hidden -RedirectStandardOutput "$root\logs\app.out.log" -RedirectStandardError "$root\logs\app.err.log"
  $ok = $false
  for ($i = 0; $i -lt 60; $i++) { Start-Sleep 1; try { Invoke-WebRequest http://localhost:5080/health -UseBasicParsing -TimeoutSec 2 | Out-Null; $ok = $true; break } catch {} }
  Log "app started: $ok"
  if ($ok) { & "$root\smoke.ps1" *>&1 | Out-File -FilePath $smoke -Encoding UTF8 }
  Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
  Get-Process -Name Net11Showcase -ErrorAction SilentlyContinue | Stop-Process -Force
}
Log "END $(Get-Date -Format o)"
