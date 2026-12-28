$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:exe /platform:x64 /optimize+ /r:System.Management.dll /out:HanboFix.exe HanboFix.cs
if ($LASTEXITCODE) {throw 'Build failed'}
& .\HanboFix.exe --self-test
if ($LASTEXITCODE) {throw 'Self-test failed'}
Get-FileHash .\HanboFix.exe
