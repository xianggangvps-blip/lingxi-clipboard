#requires -Version 4.0
# QA Phase A repeatable local regression.
# Compiles pc sources with the in-box .NET Framework C# compiler into a fresh
# isolated run directory, runs VaultRegression and WireCheck sequentially,
# and writes QA-STATUS.md / QA-STATUS.json at the QA root.
# No real Windows clipboard access, no non-loopback network, no device / ADB.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$qa = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$cscPath = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'

$pcCore = Join-Path $qa 'pc\Core.cs'
$pcTheme = Join-Path $qa 'pc\Theme.cs'
$pcLibrary = Join-Path $qa 'pc\Library.cs'
$pcApp = Join-Path $qa 'pc\App.cs'
$vaultSrc = Join-Path $qa 'tests\VaultRegression.cs'
$wireSrc = Join-Path $qa 'tests\EncryptedWire.cs'

foreach ($f in @($pcCore, $pcTheme, $pcLibrary, $pcApp, $vaultSrc, $wireSrc)) {
    if (-not (Test-Path -LiteralPath $f)) { throw "Missing required source: $f" }
}
if (-not (Test-Path -LiteralPath $cscPath)) { throw "Compiler not found: $cscPath" }

function Invoke-Child {
    param(
        [string]$Exe,
        [string]$Arguments,
        [string]$WorkingDirectory,
        [int]$TimeoutMs = 120000
    )
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $Exe
    $psi.Arguments = $Arguments
    $psi.WorkingDirectory = $WorkingDirectory
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true
    $proc = New-Object System.Diagnostics.Process
    $proc.StartInfo = $psi
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    [void]$proc.Start()
    $outTask = $proc.StandardOutput.ReadToEndAsync()
    $errTask = $proc.StandardError.ReadToEndAsync()
    $timedOut = $false
    # Only this process object (started here) is ever stopped.
    if (-not $proc.WaitForExit($TimeoutMs)) {
        $timedOut = $true
        try { $proc.Kill() } catch { }
        try { [void]$proc.WaitForExit(5000) } catch { }
    }
    $sw.Stop()
    $stdout = ''
    $stderr = ''
    if ($outTask.Wait(5000)) { $stdout = [string]$outTask.Result }
    if ($errTask.Wait(5000)) { $stderr = [string]$errTask.Result }
    $code = if ($timedOut) { -999 } else { $proc.ExitCode }
    $proc.Dispose()
    return [pscustomobject]@{
        ExitCode = $code
        TimedOut = $timedOut
        Output = $stdout
        Error = $stderr
        ElapsedMs = $sw.ElapsedMilliseconds
    }
}

$runsRoot = Join-Path $qa 'build\runs'
if (-not (Test-Path -LiteralPath $runsRoot)) { New-Item -ItemType Directory -Force -Path $runsRoot | Out-Null }
$runId = (Get-Date).ToUniversalTime().ToString('yyyyMMddTHHmmssfffZ') + '-' + $PID
$run = Join-Path $runsRoot $runId
if (Test-Path -LiteralPath $run) { throw "Fresh run directory already exists: $run" }
$binDir = Join-Path $run 'bin'
$candidateDir = Join-Path $binDir 'candidate'
$dataDir = Join-Path $run 'data'
foreach ($d in @($run, $binDir, $candidateDir, $dataDir)) { New-Item -ItemType Directory -Force -Path $d | Out-Null }
Set-Content -LiteralPath (Join-Path $run '.qa-run-owner') -Value $runId -Encoding ASCII

$vaultExe = Join-Path $binDir 'VaultRegression.exe'
$candidateExe = Join-Path $candidateDir 'JinTie.exe'
$wireExe = Join-Path $binDir 'WireCheck.exe'

$steps = @()
function Add-Step {
    param([string]$Step, [int]$ExitCode, [bool]$TimedOut, [int]$PassCount, [int]$FailCount, [long]$ElapsedMs, [string]$Status)
    $script:steps += [pscustomobject]@{
        step = $Step
        exit_code = $ExitCode
        timed_out = $TimedOut
        pass_assertions = $PassCount
        fail_assertions = $FailCount
        elapsed_ms = $ElapsedMs
        status = $Status
    }
}
function Show-Lines {
    param([string]$Text)
    if ([string]::IsNullOrEmpty($Text)) { return }
    foreach ($line in ($Text -split "`r?`n")) {
        if ($line.Trim().Length -gt 0) { Write-Output $line }
    }
}

$commonRefs = '/r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Security.dll /r:System.Management.dll'

# 1) Vault regression: actual pc Core/Theme/Library/App + tests/VaultRegression.cs, explicit test entry point.
$vaultArgs = "/nologo /codepage:65001 /target:exe /main:VaultRegression /out:`"$vaultExe`" $commonRefs `"$pcCore`" `"$pcTheme`" `"$pcLibrary`" `"$pcApp`" `"$vaultSrc`""
$b1 = Invoke-Child -Exe $cscPath -Arguments $vaultArgs -WorkingDirectory $qa -TimeoutMs 120000
$b1ok = ($b1.ExitCode -eq 0 -and -not $b1.TimedOut -and (Test-Path -LiteralPath $vaultExe))
Add-Step -Step 'compile.vault' -ExitCode $b1.ExitCode -TimedOut $b1.TimedOut -PassCount 0 -FailCount 0 -ElapsedMs $b1.ElapsedMs -Status $(if ($b1ok) { 'PASS' } else { 'FAIL' })
if (-not $b1ok) { Show-Lines $b1.Output; Show-Lines $b1.Error }

# 2) Candidate Core-only assembly used only by the isolated Wire regression.
$candArgs = "/nologo /codepage:65001 /target:library /out:`"$candidateExe`" /r:System.dll /r:System.Core.dll /r:System.Management.dll /r:System.Security.dll `"$pcCore`""
$b2 = Invoke-Child -Exe $cscPath -Arguments $candArgs -WorkingDirectory $qa -TimeoutMs 120000
$b2ok = ($b2.ExitCode -eq 0 -and -not $b2.TimedOut -and (Test-Path -LiteralPath $candidateExe))
Add-Step -Step 'compile.candidate-core' -ExitCode $b2.ExitCode -TimedOut $b2.TimedOut -PassCount 0 -FailCount 0 -ElapsedMs $b2.ElapsedMs -Status $(if ($b2ok) { 'PASS' } else { 'FAIL' })
if (-not $b2ok) { Show-Lines $b2.Output; Show-Lines $b2.Error }

# 3) Wire/loopback regression binary.
$wireArgs = "/nologo /codepage:65001 /target:exe /main:WireCheck /out:`"$wireExe`" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Security.dll `"$wireSrc`""
$b3 = Invoke-Child -Exe $cscPath -Arguments $wireArgs -WorkingDirectory $qa -TimeoutMs 120000
$b3ok = ($b3.ExitCode -eq 0 -and -not $b3.TimedOut -and (Test-Path -LiteralPath $wireExe))
Add-Step -Step 'compile.wire' -ExitCode $b3.ExitCode -TimedOut $b3.TimedOut -PassCount 0 -FailCount 0 -ElapsedMs $b3.ElapsedMs -Status $(if ($b3ok) { 'PASS' } else { 'FAIL' })
if (-not $b3ok) { Show-Lines $b3.Output; Show-Lines $b3.Error }

$vaultOk = $false
if ($b1ok) {
    $vaultData = Join-Path $dataDir 'vault-regression'
    $t1 = Invoke-Child -Exe $vaultExe -Arguments ('"' + $vaultData + '"') -WorkingDirectory $binDir -TimeoutMs 180000
    $v1Pass = ([regex]::Matches([string]$t1.Output, '(?m)^PASS ')).Count
    $v1Fail = ([regex]::Matches([string]$t1.Output, '(?m)^FAIL ')).Count
    $vaultOk = ($t1.ExitCode -eq 0 -and -not $t1.TimedOut -and $v1Fail -eq 0 -and $v1Pass -gt 0)
    Add-Step -Step 'run.vault-regression' -ExitCode $t1.ExitCode -TimedOut $t1.TimedOut -PassCount $v1Pass -FailCount $v1Fail -ElapsedMs $t1.ElapsedMs -Status $(if ($vaultOk) { 'PASS' } else { 'FAIL' })
    Show-Lines $t1.Output
    if ($t1.Error.Trim().Length -gt 0) { Show-Lines $t1.Error }
} else {
    Add-Step -Step 'run.vault-regression' -ExitCode -1 -TimedOut $false -PassCount 0 -FailCount 0 -ElapsedMs 0 -Status 'SKIPPED'
}

$wireOk = $false
if ($b2ok -and $b3ok) {
    $t2 = Invoke-Child -Exe $wireExe -Arguments '' -WorkingDirectory $binDir -TimeoutMs 120000
    $v2Pass = ([regex]::Matches([string]$t2.Output, '(?m)^PASS ')).Count
    $v2Fail = ([regex]::Matches([string]$t2.Output, '(?m)^FAIL ')).Count
    $wireOk = ($t2.ExitCode -eq 0 -and -not $t2.TimedOut -and $v2Fail -eq 0 -and $v2Pass -gt 0)
    Add-Step -Step 'run.wire-loopback' -ExitCode $t2.ExitCode -TimedOut $t2.TimedOut -PassCount $v2Pass -FailCount $v2Fail -ElapsedMs $t2.ElapsedMs -Status $(if ($wireOk) { 'PASS' } else { 'FAIL' })
    Show-Lines $t2.Output
    if ($t2.Error.Trim().Length -gt 0) { Show-Lines $t2.Error }
} else {
    Add-Step -Step 'run.wire-loopback' -ExitCode -1 -TimedOut $false -PassCount 0 -FailCount 0 -ElapsedMs 0 -Status 'SKIPPED'
}

$allOk = $b1ok -and $b2ok -and $b3ok -and $vaultOk -and $wireOk
$overall = if ($allOk) { 'PASS' } else { 'FAIL' }

$hashTargets = @($pcCore, $pcTheme, $pcLibrary, $pcApp, $vaultSrc, $wireSrc)
$hashLines = @()
$hashObjects = @()
foreach ($f in $hashTargets) {
    $rel = $f.Substring($qa.Length).TrimStart('\').Replace('\', '/')
    $h = (Get-FileHash -Algorithm SHA256 -LiteralPath $f).Hash.ToLowerInvariant()
    $hashLines += ('- ' + $rel + ': ' + $h)
    $hashObjects += [pscustomobject]@{ path = $rel; sha256 = $h }
}
$compilerVersion = (Get-Item -LiteralPath $cscPath).VersionInfo.FileVersion

$md = @()
$md += '# QA Local Baseline Status'
$md += ''
$md += ('- generated_utc: ' + (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ'))
$md += ('- run_id: ' + $runId)
$md += ('- overall: ' + $overall)
$md += ('- compiler: ' + $cscPath)
$md += ('- compiler_version: ' + $compilerVersion)
$md += ('- run_dir_relative: build/runs/' + $runId)
$md += ('- tests: VaultRegression (real Keys/Vault/Wire.Wrap, DPAPI, isolated dir); WireCheck (loopback TLS 1.2, length and forward budget boundaries, host budget policy)')
$md += ''
$md += '## Source SHA-256'
$md += ''
$md += $hashLines
$md += ''
$md += '## Steps'
$md += ''
$md += '| step | exit_code | timed_out | pass_assertions | fail_assertions | elapsed_ms | status |'
$md += '|---|---:|---|---:|---:|---:|---|'
foreach ($s in $steps) {
    $md += ('| ' + $s.step + ' | ' + $s.exit_code + ' | ' + $s.timed_out + ' | ' + $s.pass_assertions + ' | ' + $s.fail_assertions + ' | ' + $s.elapsed_ms + ' | ' + $s.status + ' |')
}
$md += ''
$md += 'Notes: phase A local baseline only; no Android APK, emulator, ADB, UI, installer or real clipboard was exercised.'
Set-Content -LiteralPath (Join-Path $qa 'QA-STATUS.md') -Value ($md -join "`r`n") -Encoding UTF8

$jsonObj = [pscustomobject]@{
    generated_utc = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')
    run_id = $runId
    overall = $overall
    compiler = $cscPath
    compiler_version = $compilerVersion
    run_dir_relative = ('build/runs/' + $runId)
    sources = $hashObjects
    steps = $steps
}
Set-Content -LiteralPath (Join-Path $qa 'QA-STATUS.json') -Value ($jsonObj | ConvertTo-Json -Depth 6) -Encoding UTF8

Write-Output ('RESULT ' + $overall + ' status=' + (Join-Path $qa 'QA-STATUS.md') + ' run=' + $run)
if ($allOk) { exit 0 } else { exit 1 }
