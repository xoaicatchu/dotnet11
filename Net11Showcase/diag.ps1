$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$out = "$root\logs\diag.log"
& {
  "== SmartAppControl / Defender"
  try { Get-MpComputerStatus | Select-Object SmartAppControlState, SmartAppControlExpiration | Format-List | Out-String } catch { "MpStatus error: $_" }
  try { Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\CI\Policy' | Format-List | Out-String } catch { "CI policy reg: $_" }
  "== Active CI policies"
  try { & citool.exe -lp -json 2>&1 | Out-String } catch { "citool: $_" }
  "== CodeIntegrity events (last 15)"
  try {
    Get-WinEvent -LogName 'Microsoft-Windows-CodeIntegrity/Operational' -MaxEvents 60 |
      Where-Object { $_.Message -match 'Net11Showcase' } | Select-Object -First 15 |
      ForEach-Object { "[$($_.Id)] $($_.TimeCreated) $($_.Message)" }
  } catch { "events: $_" }
  "== Installed dotnet (system)"
  try { & "$env:ProgramFiles\dotnet\dotnet.exe" --list-sdks 2>&1 | Out-String } catch { "no system dotnet" }
  "== Zone.Identifier on built dll / sdk"
  Get-Item "$root\src\Net11Showcase\bin\Debug\net11.0\Net11Showcase.dll" -Stream * -ErrorAction SilentlyContinue | Select-Object Stream, Length | Out-String
  Get-Item "$root\.dotnet\dotnet.exe" -Stream * -ErrorAction SilentlyContinue | Select-Object Stream, Length | Out-String
  "== Dev Drive"
  try { & fsutil devdrv query D: 2>&1 | Out-String } catch { "fsutil: $_" }
} *>&1 | Out-File -FilePath $out -Encoding UTF8
