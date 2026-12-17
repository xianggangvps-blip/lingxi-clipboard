param([string]$OutDir="release")
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$apk=(Get-FileHash -LiteralPath "$OutDir\JinTie.apk").Hash
$exe=(Get-FileHash -LiteralPath "$OutDir\JinTie.exe").Hash
$code='static class BuildHash { public const string Apk="'+$apk+'", Exe="'+$exe+'"; }'
[IO.File]::WriteAllText("$PSScriptRoot\build\Hashes.cs",$code)
$csc="$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /codepage:65001 /target:winexe /define:INSTALLER /r:System.Management.dll /r:System.Security.dll /win32icon:build\icon.ico /optimize+ "/out:$OutDir\安装到手机.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll /resource:res\drawable-nodpi\portrait.jpg,courier pc\Theme.cs pc\Core.cs pc\Wireless.cs pc\Install.cs build\Hashes.cs
if($LASTEXITCODE -ne 0){throw 'installer build failed'}
