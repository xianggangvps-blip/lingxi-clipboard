# PowerShell 7 on Windows. Uses synthetic data and the LAB loopback transport.
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
& "$PSScriptRoot\RunRegression.ps1"
if ($LASTEXITCODE -ne 0 -or (Get-Content QA-STATUS.json -Raw | ConvertFrom-Json).overall -ne 'PASS') {
    throw 'History or encrypted transport test failed. Inspect QA-STATUS.md.'
}
$csc = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$tests = [ordered]@{
    ImageRegression = @('tests\ImageRegression.cs')
    Tests = @('tests\RoutingTests.cs','tests\TestPhone.cs')
}
foreach ($case in $tests.Keys) {
    $extra = $tests[$case]
    $exe = "build\$case.exe"
    & $csc /nologo /codepage:65001 /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Security.dll /r:System.Management.dll /define:LAB "/main:JinTie.$case" "/out:$exe" pc\Core.cs pc\Theme.cs pc\Library.cs pc\App.cs @extra
    if ($LASTEXITCODE -ne 0) {throw "Could not compile $case"}
    & ".\$exe"
    if ($LASTEXITCODE -ne 0) {throw "$case failed"}
}
