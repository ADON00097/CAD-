param([string]$Cad= "$env:ProgramFiles\Autodesk\AutoCAD 2024")
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
New-Item -ItemType Directory -Force DDBatch.bundle\Contents\Win64 | Out-Null
Copy-Item PackageContents.xml DDBatch.bundle -Force
if (!(Test-Path "$Cad\acmgd.dll")) { throw 'Specify the AutoCAD 2024 directory with -Cad' }
$fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
& "$fx\csc.exe" /nologo /target:library /platform:x64 /optimize+ /codepage:65001 /out:DDBatch.bundle\Contents\Win64\DDBatch.dll "/reference:$Cad\acmgd.dll" "/reference:$Cad\acdbmgd.dll" "/reference:$Cad\accoremgd.dll" "/reference:$fx\WPF\WindowsBase.dll" /reference:System.Windows.Forms.dll Engine.cs Batch.cs Support.cs
if($LASTEXITCODE){throw 'Build failed'}



