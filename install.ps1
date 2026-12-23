# install.ps1 : puts the mount into s&box's mounts folder. -Uninstall takes it out again. Install.bat and Uninstall.bat run it.
#   -Sbox  the s&box folder, if it can't be found through Steam
param( [switch]$Uninstall, [string]$Sbox )
$ErrorActionPreference = 'Stop'

function Stop-Install( [string]$Why ) { Write-Host $Why -ForegroundColor Red; exit 1 }

# Every Steam library on this computer, on any drive.
$steam = @( (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath, "${env:ProgramFiles(x86)}\Steam" ) | Where-Object { $_ }
$libraries = @( $steam )
foreach ( $folder in $steam ) {
	$list = "$folder\steamapps\libraryfolders.vdf"
	if ( Test-Path -LiteralPath $list ) {
		$libraries += [regex]::Matches( (Get-Content -LiteralPath $list -Raw -Encoding UTF8), '"path"\s+"([^"]+)"' ) | ForEach-Object { $_.Groups[1].Value.Replace( '\\', '\' ) }
	}
}

if ( -not $Sbox ) { $Sbox = $libraries | ForEach-Object { "$_\steamapps\common\sbox" } | Where-Object { Test-Path -LiteralPath "$_\mounts" } | Select-Object -First 1 }
if ( -not $Sbox -or -not (Test-Path -LiteralPath "$Sbox\mounts") ) {
	Stop-Install "s&box wasn't found. Install it through Steam and start it once, or name its folder:`n  powershell -ExecutionPolicy Bypass -File install.ps1 -Sbox `"D:\SteamLibrary\steamapps\common\sbox`""
}

if ( Get-Process -Name 'sbox', 'sbox-dev', 'sbox-cli', 'sbox-server' -ErrorAction SilentlyContinue ) { Stop-Install 's&box is running. Close it and try again.' }

$to = Join-Path $Sbox 'mounts\Marathon'
if ( $Uninstall ) {
	if ( Test-Path -LiteralPath $to ) { Remove-Item -LiteralPath $to -Recurse -Force; Write-Host 'The Marathon mount is removed.' -ForegroundColor Green } else { Write-Host "The Marathon mount wasn't installed." }
	exit 0
}

# A release has the mount next to this script, the repository in build.
$from = @( "$PSScriptRoot\Marathon", "$PSScriptRoot\build\Marathon" ) | Where-Object { Test-Path -LiteralPath "$_\package.local.marathon.dll" } | Select-Object -First 1
if ( -not $from ) { Stop-Install "The mount's files aren't next to this script. Extract the whole zip first, then run Install.bat from the extracted folder." }

$files = Get-ChildItem -LiteralPath $from -Recurse -File
foreach ( $file in $files ) {
	$target = $to + $file.FullName.Substring( $from.Length )
	New-Item -ItemType Directory -Force -Path (Split-Path $target) | Out-Null
	Copy-Item -LiteralPath $file.FullName -Destination $target -Force
	Unblock-File -LiteralPath $target # Windows marks what came from the internet
	if ( (Get-FileHash -LiteralPath $target).Hash -ne (Get-FileHash -LiteralPath $file.FullName).Hash ) { Stop-Install "$target wasn't copied properly." }
}
Write-Host "The Marathon mount is installed in $to" -ForegroundColor Green

if ( -not ($libraries | Where-Object { Test-Path -LiteralPath "$_\steamapps\appmanifest_3065800.acf" }) ) {
	Write-Host "Marathon itself wasn't found. The mount reads everything from it, so install Marathon through Steam too." -ForegroundColor Yellow
}
Write-Host 'Start s&box and open Sandbox. The first start takes some seconds longer.'
