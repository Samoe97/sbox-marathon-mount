# install.ps1 : puts build\Marathon into s&box's mounts folder. -Uninstall takes it out again.
#   -Sbox  the s&box folder, if it isn't Steam's usual one
param( [switch]$Uninstall, [string]$Sbox )
$ErrorActionPreference = 'Stop'

if ( -not $Sbox ) {
	$steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
	$Sbox = @( "${env:ProgramFiles(x86)}\Steam", $steam ) | Where-Object { $_ } | ForEach-Object { "$_\steamapps\common\sbox" } |
		Where-Object { Test-Path -LiteralPath "$_\mounts" } | Select-Object -First 1
}
if ( -not $Sbox -or -not (Test-Path -LiteralPath "$Sbox\mounts") ) { Write-Host 'No s&box found. Name its folder with -Sbox "D:\...\steamapps\common\sbox".' -ForegroundColor Red; exit 1 }

$running = Get-Process | Where-Object { $_.Name -in 'sbox', 'sbox-dev', 'sbox-cli', 'sbox-server' }
if ( $running ) { Write-Host "Close s&box first (running: $(($running.Name | Sort-Object -Unique) -join ', '))." -ForegroundColor Red; exit 1 }

$from = Join-Path $PSScriptRoot 'build\Marathon'
$to = Join-Path $Sbox 'mounts\Marathon'

if ( $Uninstall ) {
	if ( Test-Path -LiteralPath $to ) { Remove-Item -LiteralPath $to -Recurse -Force; Write-Host "Removed $to" -ForegroundColor Green } else { Write-Host 'It was not installed.' }
	exit 0
}

if ( -not (Test-Path -LiteralPath "$from\package.local.marathon.dll") ) { Write-Host "Nothing built in $from." -ForegroundColor Red; exit 1 }
$files = Get-ChildItem -LiteralPath $from -Recurse -File
foreach ( $file in $files ) {
	$target = $to + $file.FullName.Substring( $from.Length )
	New-Item -ItemType Directory -Force -Path (Split-Path $target) | Out-Null
	Copy-Item -LiteralPath $file.FullName -Destination $target -Force
	if ( (Get-FileHash -LiteralPath $target).Hash -ne (Get-FileHash -LiteralPath $file.FullName).Hash ) { Write-Host "$target was not copied properly." -ForegroundColor Red; exit 1 }
}
Write-Host "Installed $($files.Count) files to $to" -ForegroundColor Green
Write-Host 'Start s&box. The first start searches all of Marathon''s packages and takes some seconds longer.'
