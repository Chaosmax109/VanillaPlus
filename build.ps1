# Builds VanillaPlus.dll and the Thunderstore zip with the C# compiler that ships with Windows.
param(
    [string]$Game = 'C:\Program Files (x86)\Steam\steamapps\common\Lethal Company',
    [string]$Core = "$env:APPDATA\Thunderstore Mod Manager\DataFolder\LethalCompany\profiles\BetterVanilla\BepInEx\core"
)
$ErrorActionPreference = 'Stop'
$managed = Join-Path $Game 'Lethal Company_Data\Managed'
$obj = Join-Path $PSScriptRoot 'obj'
$dist = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Force $obj, $dist | Out-Null

$pub = Join-Path $obj 'Assembly-CSharp.dll'
if (-not (Test-Path $pub) -or (Get-Item $pub).LastWriteTime -lt (Get-Item "$managed\Assembly-CSharp.dll").LastWriteTime) {
    & "$PSScriptRoot\tools\publicize.ps1" -Managed $managed -Core $Core -Out $pub
}

$refs = @($pub, "$Core\BepInEx.dll", "$Core\0Harmony.dll")
$refs += Get-ChildItem $managed -Filter *.dll | Where-Object {
    $_.Name -match '^(Assembly-CSharp-firstpass|mscorlib|netstandard|System|System\.Core|Unity\..*|UnityEngine.*|Facepunch\.Steamworks\.Win64)\.dll$'
} | ForEach-Object FullName

$dll = Join-Path $dist 'VanillaPlus.dll'
$rsp = Join-Path $obj 'build.rsp'
@('/nologo', '/noconfig', '/nostdlib+', '/target:library', '/optimize+', '/unsafe+', '/warn:3', '/nowarn:1701,1702', "/out:`"$dll`"") +
    ($refs | ForEach-Object { "/r:`"$_`"" }) +
    (Get-ChildItem "$PSScriptRoot\src" -Filter *.cs | ForEach-Object { "`"$($_.FullName)`"" }) | Set-Content $rsp -Encoding UTF8
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" "/noconfig" "@$rsp"
if ($LASTEXITCODE -ne 0) { throw 'Compile failed' }

$pack = @('manifest.json', 'README.md', 'CHANGELOG.md', 'icon.png') | ForEach-Object { Join-Path $PSScriptRoot $_ } | Where-Object { Test-Path $_ }
$zip = Join-Path $dist 'VanillaPlus.zip'
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path (@($dll) + $pack) -DestinationPath $zip
Write-Output "OK: $dll"
