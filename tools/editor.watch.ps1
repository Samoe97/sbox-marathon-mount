# Closes the editor that tools/editor.sh started if it takes more memory than this, before the computer runs out.
param( [int]$Most = 18000 )
$log = Join-Path $PSScriptRoot 'out/watch.txt'; 'watching' | Set-Content $log
$id = $null
while ( $true ) {
  Start-Sleep 2
  $p = if ( $id ) { Get-Process -Id $id -ErrorAction SilentlyContinue } else { Get-CimInstance Win32_Process -Filter "Name='sbox-dev.exe'" | Where-Object { $_.CommandLine -like '*marathon*' } | Select-Object -First 1 | ForEach-Object { Get-Process -Id $_.ProcessId } }
  if ( -not $p ) { if ( $id ) { 'gone' | Add-Content $log; exit } else { continue } }
  $id = $p.Id; $mb = [int]($p.PrivateMemorySize64 / 1MB)
  "$(Get-Date -Format HH:mm:ss) $mb" | Add-Content $log
  if ( $mb -gt $Most ) { "closed at $mb MB" | Add-Content $log; Stop-Process -Id $id -Force; exit }
}
