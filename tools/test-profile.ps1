# Creates the isolated profile "VanillaPlusTest", backs up the saves and starts the game with it.
param([switch]$Launch)
$ErrorActionPreference = 'Stop'
$root = "$env:APPDATA\Thunderstore Mod Manager\DataFolder\LethalCompany\profiles"
$src = "$root\BetterVanilla"
$dst = "$root\VanillaPlusTest"
if (Get-Process 'Lethal Company' -ErrorAction SilentlyContinue) { throw 'Lethal Company is already running.' }

$saves = "$env:USERPROFILE\AppData\LocalLow\ZeekerssRBLX\Lethal Company"
$backup = Join-Path $PSScriptRoot ('..\save-backup\' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Force $backup | Out-Null
Get-ChildItem $saves -File | Where-Object { $_.Name -like 'LC*' } | Copy-Item -Destination $backup
"Backup: $((Get-ChildItem $backup).Count) files"

New-Item -ItemType Directory -Force "$dst\BepInEx\core", "$dst\BepInEx\config", "$dst\BepInEx\patchers", "$dst\BepInEx\plugins\VanillaPlus" | Out-Null
Get-ChildItem "$src\BepInEx\core" -File | Copy-Item -Destination "$dst\BepInEx\core" -Force
Copy-Item "$src\BepInEx\config\BepInEx.cfg" "$dst\BepInEx\config\BepInEx.cfg" -Force
foreach ($f in '.doorstop_version', 'doorstop_config.ini', 'winhttp.dll') { Copy-Item "$src\$f" "$dst\$f" -Force }
if (-not (Test-Path "$dst\mods.yml")) {
    # Only the BepInExPack entry (first list item) of the existing profile.
    $keep = @(); $n = 0
    foreach ($l in Get-Content "$src\mods.yml" -Encoding UTF8) { if ($l -like '- *') { $n++ }; if ($n -gt 1) { break }; $keep += $l }
    [IO.File]::WriteAllLines("$dst\mods.yml", $keep)
}
if (Test-Path "$dst\BepInEx\plugins\VanillaPlusSuite") { Remove-Item "$dst\BepInEx\plugins\VanillaPlusSuite" -Recurse -Confirm:$false } # old name
Copy-Item (Join-Path $PSScriptRoot '..\dist\VanillaPlus.dll') "$dst\BepInEx\plugins\VanillaPlus" -Force
Copy-Item (Join-Path $PSScriptRoot '..\icon.png') "$dst\BepInEx\plugins\VanillaPlus" -Force
Remove-Item "$dst\BepInEx\LogOutput.log" -ErrorAction SilentlyContinue
"Profile: $dst"

if ($Launch) {
    $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam').SteamExe
    & $steam -applaunch 1966720 --doorstop-enabled true --doorstop-target-assembly "$dst\BepInEx\core\BepInEx.Preloader.dll"
    'Launched.'
}
