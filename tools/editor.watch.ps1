# Closes the editor that tools/editor.sh started if it takes more memory than this, before the computer runs out.
# Also closes it when the whole computer has less than $Left MB of RAM free. Private memory includes what is on the graphics card.
param( [int]$Most = 18000, [int]$Left = 3000 )
$log = Join-Path $PSScriptRoot 'out/watch.txt'; 'watching' | Set-Content $log
$id = $null
while ( $true ) {
  Start-Sleep 2
  $p = if ( $id ) { Get-Process -Id $id -ErrorAction SilentlyContinue } else { Get-CimInstance Win32_Process -Filter "Name='sbox-dev.exe'" | Where-Object { $_.CommandLine -like '*marathon*' } | Select-Object -First 1 | ForEach-Object { Get-Process -Id $_.ProcessId } }
  if ( -not $p ) { if ( $id ) { 'gone' | Add-Content $log; exit } else { continue } }
  $id = $p.Id; $mb = [int]($p.PrivateMemorySize64 / 1MB)
  "$(Get-Date -Format HH:mm:ss) $mb" | Add-Content $log
  $free = [int]((Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1KB)
  if ( $free -lt $Left ) { "closed at $mb MB with $free MB of RAM free" | Add-Content $log; Stop-Process -Id $id -Force; exit }
  if ( $mb -gt $Most ) { "closed at $mb MB" | Add-Content $log; Stop-Process -Id $id -Force; exit }
}
