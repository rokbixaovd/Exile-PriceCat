param([string]$OutDir="$PSScriptRoot\bin")
$ErrorActionPreference='Stop'
$fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$meta="$env:WINDIR\System32\WinMetadata"
$ref=@('System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll','System.Runtime.dll','System.Runtime.WindowsRuntime.dll','System.Runtime.InteropServices.WindowsRuntime.dll','System.Runtime.Serialization.dll','System.Net.Http.dll') | ForEach-Object {"/r:$fx\$_"}
$ref+=@('Foundation','Graphics','Media','Storage','Globalization') | ForEach-Object {"/r:$meta\Windows.$_.winmd"}
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$files=Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' | ForEach-Object FullName
$opts=@('/nologo','/optimize+','/platform:x64','/codepage:65001','/unsafe','/target:winexe',"/out:$OutDir\Exile PriceCat.exe","/resource:$PSScriptRoot\market.tsv,market.tsv","/resource:$PSScriptRoot\tw.tsv,tw.tsv")
$opts+="/resource:$PSScriptRoot\catalog.tsv,catalog.tsv"
$opts+="/resource:$PSScriptRoot\pricecat.png,pricecat.png"
if (Test-Path -LiteralPath "$PSScriptRoot\app.ico") {$opts+="/win32icon:$PSScriptRoot\app.ico"}
if (Test-Path -LiteralPath "$PSScriptRoot\app.manifest") {$opts+="/win32manifest:$PSScriptRoot\app.manifest"}
& "$fx\csc.exe" $opts $ref $files
if($LASTEXITCODE -ne 0){throw 'Compilation failed'}
Write-Output "Built $OutDir\Exile PriceCat.exe"

