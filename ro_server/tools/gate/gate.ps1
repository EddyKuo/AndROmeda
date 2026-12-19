#!/usr/bin/env pwsh
<#
.SYNOPSIS
  ro_server local gates (docs/2-dev/22-server/227-csharp-server-prd.md §9.6) in one command.

.DESCRIPTION
  Runs the gates of PRD §9.6 plus the repository checks that go with them and prints one
  PASS / FAIL / SKIP line per gate with the reason. Exit code 1 when any gate fails; SKIP
  (something the gate needs does not exist yet, or quick mode) does not fail.

    G0     gen_packets.py --check (C++ and C# outputs, protocol/vectors)
    G1     C++: cmake --build build, ctest, ro_client --list-handlers/--list-modules --check
    G2     dotnet build (TreatWarningsAsErrors) of every ro_server project, dotnet test of every
           test project except Integration (A1-A11 live here)
    G2-VEC   protocol vectors: files current + RoServer.Protocol.Tests VectorTests
    G2-ARCH  RoServer.Architecture.Tests (F1, A4)
    G2-API   A10 api-surface snapshot (RoServer.GameApi.Tests SnapshotTests)
    G3     RoServer.Integration.Tests (PostgreSQL in Testcontainers, needs Docker)
    G4     tools/gate/g4_mcp.py: starts ro_server (MCP on, ports 7970-7972, database ro_diff), runs
           ro_connect_test and the server-MCP scenarios, stops it
    G5     cross-server diff tests, L1: tools/RoServer.Diff/diff_run.py (SKIP when docker rathena is down)
    G6     load and chaos: tools/gate/g6_load.py starts ro_server (MCP on, ports 7980-7982, database
           ro_load) and runs 50 tools/RoServer.Bot bots: load, then disconnects, warp kills, relog storms
    G-S1   V1 script check: --script-mode dev must pass; strict counts compared with the baseline
    G-S2   V2 disassembly digest (RathenaDisassemblyTests)
    G-S3   V3 per-command conformance: tools/RoServer.Diff/conformance.py (conformance rathena in docker)
    G-S4   V4 command coverage: tools/gate/gs4_coverage.py, used commands with a G-S3 case / unit tests,
           ratchet against baseline.json scriptCoverage (the per-NPC bytecode coverage of real town NPCs is
           tools/gate/npc_coverage.py, run by hand or with gs4_coverage.py --npc: 30-90 min); also
           rewrites docs/4-status/42-coverage/424-server-skill-units-coverage.md (unitCoverage) and, without -Quick, coverlet branch
           coverage of the script runtime (tools/gate/branch_coverage.py, branchCoverage)
    G7     crash test (PRD §9.6 G6's trade chaos case, §10 layer 7): tools/gate/crash_test.py kills its own ro_server
           (database ro_crash) seven times while two characters trade, store, vend, mail and walk: five times
           just before COMMIT (MCP fault_inject db_kill before the trade, storage, vending purchase, mail send and
           mail take writes), twice at a random moment, and checks that no item was lost or doubled
    F10    no rAthena copies under ro_server (tools/gate/f10_check.py)
    SEC    secret scan of ro_server and protocol (tools/gate/secret_scan.py)

  The G2-* views reuse G2's test results when G2 runs in the same call.
  Baselines and reviewed exceptions: ro_server/tools/gate/baseline.json.
  Logs, TRX files, reports and the F10 cache go to -WorkDir.

.PARAMETER Only
  Gates to run, e.g. -Only G2,G-S1 (case-insensitive; "G2*" style wildcards work).
.PARAMETER Skip
  Gates to leave out.
.PARAMETER Quick
  Leave out the slow gates: G1 (C++ rebuild), G3 (Docker), G4, G5, G6 and G-S3.
.PARAMETER NoBuild
  Skip dotnet build and test the binaries already in build/ro_server (re-running after a build
  you just did). The G2 line says so.
.PARAMETER UpdateBaseline
  Store the current G-S1 strict counts, the G-S4 coverage counts and the G6 numbers in baseline.json
  (after review; commit the file).
.PARAMETER WorkDir
  Scratch folder. Default: $env:RO_GATE_WORK, else build/gate.
.EXAMPLE
  pwsh ro_server/tools/gate/gate.ps1 -Quick
.EXAMPLE
  pwsh ro_server/tools/gate/gate.ps1 -Only G2,G-S1
#>
[CmdletBinding()]
param(
    [string[]]$Only,
    [string[]]$Skip,
    [switch]$Quick,
    [switch]$UpdateBaseline,
    [switch]$NoBuild,
    [switch]$List,
    [string]$Configuration = 'Debug',
    [string]$WorkDir,
    [int]$LockRetries = 6,
    [int]$LockWaitSeconds = 20,
    [string]$ConnectUser = 'tester',
    [string]$ConnectPassword = 'tester'
)

Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
# English tool output (stable to parse) decoded as UTF-8.
$env:DOTNET_CLI_UI_LANGUAGE = 'en'
$env:VSLANG = '1033'
$env:DOTNET_NOLOGO = '1'
$env:PYTHONIOENCODING = 'utf-8'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$OutputEncoding = [Text.Encoding]::UTF8

$GateDir = $PSScriptRoot
$Server = (Resolve-Path (Join-Path $GateDir '../..')).Path
$Root = (Resolve-Path (Join-Path $Server '..')).Path
$BaselineFile = Join-Path $GateDir 'baseline.json'
$Exe = if ($IsWindows) { '.exe' } else { '' }
$Python = if ($IsWindows) { 'python' } elseif (Get-Command python3 -ErrorAction SilentlyContinue) { 'python3' } else { 'python' }

if (-not $WorkDir) {
    $WorkDir = if ($env:RO_GATE_WORK) { $env:RO_GATE_WORK }
               else { Join-Path $Root 'build/gate' }
}
New-Item -ItemType Directory -Force $WorkDir | Out-Null
$LogDir = Join-Path $WorkDir 'logs'
$TrxDir = Join-Path $WorkDir 'trx'
New-Item -ItemType Directory -Force $LogDir | Out-Null

# ---------------------------------------------------------------- helpers

function Invoke-Native {
    <# Runs a program, writes its output to logs/<Name>.log, returns @{ Code; Lines; Log }. #>
    param([string]$Name, [string]$File, [string[]]$Arguments, [string]$Cwd = $Root, [int]$TimeoutSeconds = 0)
    $log = Join-Path $LogDir "$Name.log"
    Push-Location $Cwd
    try {
        if ($TimeoutSeconds -gt 0) {
            $out = Join-Path $LogDir "$Name.out"; $err = Join-Path $LogDir "$Name.err"
            $p = Start-Process -FilePath $File -ArgumentList $Arguments -NoNewWindow -PassThru -RedirectStandardOutput $out -RedirectStandardError $err
            if (-not $p.WaitForExit($TimeoutSeconds * 1000)) { $p.Kill($true); $code = -999 } else { $code = $p.ExitCode }
            $lines = @(Get-Content $out -ErrorAction SilentlyContinue) + @(Get-Content $err -ErrorAction SilentlyContinue)
        }
        else {
            $lines = @(& $File @Arguments 2>&1 | ForEach-Object { "$_" })
            $code = $LASTEXITCODE
        }
    }
    finally { Pop-Location }
    Set-Content -Path $log -Value (@("> $File $($Arguments -join ' ')", "exit $code") + $lines) -Encoding utf8
    @{ Code = $code; Lines = $lines; Log = $log }
}

function Test-Locked([string[]]$Lines) {
    [bool]($Lines | Where-Object { $_ -match 'MSB3026|MSB3027|MSB3021|LNK1104|LNK1168|being used by another process|正由另一個處理序使用|另一個程序正在使用' } | Select-Object -First 1)
}

function Get-FirstErrors([string[]]$Lines, [int]$Max = 1) {
    $errs = @($Lines | Where-Object { $_ -match '(:|\s)error\s+[A-Z]+\d+' } |
        ForEach-Object { ($_ -replace '\s*\[[^\]]+\.(cs|vcx)proj\]\s*$', '') -replace [regex]::Escape($Root + [IO.Path]::DirectorySeparatorChar), '' } |
        Select-Object -Unique)
    @{ Count = $errs.Count; Text = ($errs | Select-Object -First $Max) -join ' | ' }
}

function New-Result([string]$Status, [string]$Reason, [string[]]$Details = @()) {
    @{ Status = $Status; Reason = $Reason; Details = $Details }
}

function Read-Baseline {
    if (Test-Path $BaselineFile) { Get-Content $BaselineFile -Raw | ConvertFrom-Json -AsHashtable } else { @{} }
}

# ---------------------------------------------------------------- dotnet build and test (memoised)

$script:Build = $null
function Invoke-DotnetBuild {
    if ($script:Build) { return $script:Build }
    if ($NoBuild) {
        $script:Build = @{ Ok = $true; Errors = @(); Notes = @('dotnet build skipped (-NoBuild): tests ran on the binaries already in build/ro_server') }
        return $script:Build
    }
    $slnx = Join-Path $Server 'RoServer.slnx'
    $inSln = @(([xml](Get-Content $slnx -Raw)).Solution.SelectNodes('//Project') | ForEach-Object { ($_.Path -replace '\\', '/') })
    $all = @(Get-ChildItem $Server -Recurse -Filter *.csproj -File |
        Where-Object { $_.FullName -notmatch '[\\/](obj|bin|rathena)[\\/]' } |
        ForEach-Object { [IO.Path]::GetRelativePath($Server, $_.FullName) -replace '\\', '/' })
    $extra = @($all | Where-Object { $_ -notin $inSln } | Sort-Object)
    $targets = @('RoServer.slnx') + $extra
    $errors = @(); $notes = @()
    foreach ($t in $targets) {
        $name = 'dotnet-build-' + ([IO.Path]::GetFileNameWithoutExtension($t))
        for ($try = 0; ; $try++) {
            $r = Invoke-Native $name 'dotnet' @('build', $t, '-c', $Configuration, '-nologo', '-v:q', '-p:TreatWarningsAsErrors=true') $Server
            if ($r.Code -eq 0 -or -not (Test-Locked $r.Lines) -or $try -ge $LockRetries) { break }
            Write-Host "  file lock while building $t (try $($try + 1)/$LockRetries); waiting $LockWaitSeconds s"
            Start-Sleep -Seconds $LockWaitSeconds
        }
        if ($r.Code -ne 0) {
            $e = Get-FirstErrors $r.Lines
            $errors += "$t`: $(if ($e.Count) { "$($e.Count) errors, first: $($e.Text)" } else { "exit $($r.Code)$(if (Test-Locked $r.Lines) { ' (file lock)' }), see $($r.Log)" })"
        }
    }
    if ($extra) { $notes += "also built, not in RoServer.slnx: $($extra -join ', ')" }
    $script:Build = @{ Ok = ($errors.Count -eq 0); Errors = $errors; Notes = $notes }
    $script:Build
}

function Read-Trx([string]$File) {
    [xml]$x = Get-Content $File -Raw
    $ns = @{ t = 'http://microsoft.com/schemas/VisualStudio/TeamTest/2010' }
    $tests = @(Select-Xml -Xml $x -XPath '//t:UnitTestResult' -Namespace $ns | ForEach-Object {
        $n = $_.Node
        $msg = (Select-Xml -Xml $n -XPath './/t:Message' -Namespace $ns | Select-Object -First 1)
        [pscustomobject]@{ Name = $n.testName; Outcome = $n.outcome; Message = if ($msg) { ($msg.Node.InnerText -split "`n")[0].Trim() } else { '' } }
    })
    $tests
}

$script:TestRuns = @{}
function Invoke-TestProject([string]$Project, [string]$Filter) {
    <# Returns @{ Ok; Tests; Error }. A full run of the project is reused for any filter. #>
    $key = "$Project|$Filter"
    if ($script:TestRuns.ContainsKey($key)) { return $script:TestRuns[$key] }
    if ($Filter -and $script:TestRuns.ContainsKey("$Project|")) {
        $full = $script:TestRuns["$Project|"]
        $sub = @{ Ok = $full.Ok; Error = $full.Error; Tests = @($full.Tests | Where-Object { $_.Name -like "*$Filter*" }); Reused = $true }
        $sub.Ok = $full.Error -eq $null -and -not ($sub.Tests | Where-Object Outcome -eq 'Failed')
        return $sub
    }
    $results = @(Invoke-TestProjects @(@{ Project = $Project; Filter = $Filter }))
    $results[0]
}

function Invoke-TestProjects([hashtable[]]$Runs) {
    <# Runs several test projects in parallel (dotnet test --no-build), one TRX each. #>
    New-Item -ItemType Directory -Force $TrxDir | Out-Null
    $jobs = foreach ($r in $Runs) {
        $name = [IO.Path]::GetFileNameWithoutExtension($r.Project) + $(if ($r.Filter) { '-' + ($r.Filter -replace '[^\w]', '_') })
        @{ Project = $r.Project; Filter = $r.Filter; Name = $name; Trx = (Join-Path $TrxDir "$name.trx"); Log = (Join-Path $LogDir "dotnet-test-$name.log") }
    }
    $jobs | ForEach-Object { Remove-Item $_.Trx -ErrorAction SilentlyContinue }
    $cfg = $Configuration; $srv = $Server; $trxDir = $TrxDir
    $jobs | ForEach-Object -ThrottleLimit 4 -Parallel {
        $j = $_
        $a = @('test', $j.Project, '-c', $using:cfg, '--no-build', '--nologo', '--logger', "trx;LogFileName=$($j.Name).trx", '--results-directory', $using:trxDir)
        if ($j.Filter) { $a += @('--filter', "FullyQualifiedName~$($j.Filter)") }
        Push-Location $using:srv
        $out = & dotnet @a 2>&1 | ForEach-Object { "$_" }
        $code = $LASTEXITCODE
        Pop-Location
        Set-Content $j.Log (@("> dotnet $($a -join ' ')", "exit $code") + $out) -Encoding utf8
    }
    foreach ($j in $jobs) {
        $res = if (Test-Path $j.Trx) {
            $tests = @(Read-Trx $j.Trx)
            @{ Tests = $tests; Error = $(if ($tests.Count -eq 0) { "no tests ran, see $($j.Log)" } else { $null }) }
        } else { @{ Tests = @(); Error = "no TRX written (test host did not start?), see $($j.Log)" } }
        $res.Ok = ($res.Error -eq $null) -and -not ($res.Tests | Where-Object Outcome -eq 'Failed')
        $script:TestRuns["$($j.Project)|$($j.Filter)"] = $res
        $res
    }
}

function Format-TestResult([hashtable]$Res, [string]$What) {
    $t = @($Res.Tests); $failed = @($t | Where-Object Outcome -eq 'Failed')
    $passed = @($t | Where-Object Outcome -eq 'Passed').Count
    $skipped = $t.Count - $passed - $failed.Count
    if ($Res.Error -and $t.Count -eq 0) { return New-Result 'FAIL' "$What`: $($Res.Error)" }
    $d = @($failed | Select-Object -First 8 | ForEach-Object { "failed: $($_.Name): $($_.Message)" })
    if ($failed) { return New-Result 'FAIL' "$What`: $($failed.Count) of $($t.Count) failed (first: $($failed[0].Name))" $d }
    New-Result 'PASS' "$What`: $passed passed$(if ($skipped) { ", $skipped skipped" })"
}

$TestsDir = Join-Path $Server 'tests'
function Get-TestProjects {
    @(Get-ChildItem $TestsDir -Directory | ForEach-Object { Join-Path $_.FullName "$($_.Name).csproj" } | Where-Object { Test-Path $_ } |
        ForEach-Object { [IO.Path]::GetRelativePath($Server, $_) -replace '\\', '/' })
}
function Proj([string]$Name) { "tests/$Name/$Name.csproj" }

function Need-Build {
    $b = Invoke-DotnetBuild
    if (-not $b.Ok) { return New-Result 'FAIL' 'not run: dotnet build failed (see G2)' }
    $null
}

# ---------------------------------------------------------------- gates

$script:G0 = $null
function Gate-G0 {
    if (-not $script:G0) {
        $r = Invoke-Native 'G0-gen-packets' $Python @('tools/datagen/gen_packets.py', '--check')
        $script:G0 = $r
    }
    $r = $script:G0
    $stale = @($r.Lines | Where-Object { $_ -like 'out of date:*' })
    if ($r.Code -eq 0) { return New-Result 'PASS' 'generated C++/C# codecs and protocol/vectors match protocol/packets.yaml' }
    if ($stale) { return New-Result 'FAIL' "$($stale.Count) generated files out of date (first: $($stale[0] -replace '^out of date: ', ''))" $stale }
    New-Result 'FAIL' "gen_packets.py --check exit $($r.Code): $(($r.Lines | Select-Object -Last 1))"
}

function Gate-G1 {
    if (-not (Test-Path (Join-Path $Root 'build/CMakeCache.txt'))) {
        return New-Result 'FAIL' 'build/ is not configured; run the cmake -S . -B build command in .claude/skills/ro-cpp/SKILL.md'
    }
    for ($try = 0; ; $try++) {
        $b = Invoke-Native 'G1-cmake-build' 'cmake' @('--build', 'build', '--config', 'Release', '-j', '16')
        if ($b.Code -eq 0 -or -not (Test-Locked $b.Lines) -or $try -ge $LockRetries) { break }
        Write-Host "  file lock in the C++ build (a running ro_client?); waiting $LockWaitSeconds s"
        Start-Sleep -Seconds $LockWaitSeconds
    }
    if ($b.Code -ne 0) {
        $e = Get-FirstErrors $b.Lines
        return New-Result 'FAIL' "cmake --build: $(if ($e.Count) { "$($e.Count) errors, first: $($e.Text)" } else { "exit $($b.Code)$(if (Test-Locked $b.Lines) { ' (file lock)' }), see $($b.Log)" })"
    }
    $c = Invoke-Native 'G1-ctest' 'ctest' @('--test-dir', 'build', '-C', 'Release', '--output-on-failure', '-j', '8')
    $sum = $c.Lines | Where-Object { $_ -match 'tests passed, \d+ tests failed out of \d+' } | Select-Object -Last 1
    $failed = @($c.Lines | Where-Object { $_ -match '^\s+\d+ - \S+ \(' } | ForEach-Object { $_.Trim() })
    $client = Join-Path $Root "build/ro_client/Release/ro_client$Exe"
    if (-not (Test-Path $client)) { $client = Join-Path $Root "build/ro_client/ro_client$Exe" }
    $checks = @()
    foreach ($kind in 'handlers', 'modules') {
        $expected = Join-Path $Root "ro_client/tests/$(if ($kind -eq 'handlers') { 'packet_handlers' } else { 'modules' })_expected.txt"
        $r = Invoke-Native "G1-list-$kind" $client @("--list-$kind", '--check', $expected)
        if ($r.Code -ne 0) { $checks += "--list-$kind --check exit $($r.Code): $(($r.Lines | Select-Object -Last 1))" }
    }
    if ($c.Code -ne 0 -or $checks) {
        return New-Result 'FAIL' "$(if ($c.Code -ne 0) { "ctest: $sum" } else { 'ctest ok' })$(if ($checks) { '; ' + ($checks -join '; ') })" ($failed + $checks)
    }
    New-Result 'PASS' "cmake --build ok; ctest: $sum; --list-handlers/--list-modules match"
}

function Gate-G2 {
    $b = Invoke-DotnetBuild
    if (-not $b.Ok) { return New-Result 'FAIL' "dotnet build failed: $($b.Errors[0])" ($b.Errors + $b.Notes) }
    $projects = @(Get-TestProjects | Where-Object { $_ -notmatch 'Integration' })
    $todo = @($projects | Where-Object { -not $script:TestRuns.ContainsKey("$_|") } | ForEach-Object { @{ Project = $_; Filter = $null } })
    if ($todo) { Invoke-TestProjects $todo | Out-Null }
    $lines = @(); $fail = 0; $total = 0; $passed = 0
    foreach ($p in $projects) {
        $r = $script:TestRuns["$p|"]
        $f = Format-TestResult $r ([IO.Path]::GetFileNameWithoutExtension($p))
        $total += @($r.Tests).Count; $passed += @($r.Tests | Where-Object Outcome -eq 'Passed').Count
        if ($f.Status -ne 'PASS') { $fail++; $lines += $f.Reason; $lines += $f.Details } else { $lines += $f.Reason }
    }
    $lines += $script:Build.Notes
    if ($fail) { return New-Result 'FAIL' "$(if ($NoBuild) { 'build skipped (-NoBuild)' } else { 'dotnet build ok' }); $fail of $($projects.Count) test projects failed ($passed/$total tests passed)" $lines }
    $how = if ($NoBuild) { 'dotnet build skipped (-NoBuild)' } else { 'dotnet build ok (warnings as errors)' }
    New-Result 'PASS' "$how; $($projects.Count) test projects, $passed/$total tests passed" $lines
}

function Gate-G2VEC {
    $g0 = Gate-G0
    $vecStale = @($script:G0.Lines | Where-Object { $_ -like 'out of date: protocol/vectors/*' })
    $blocked = Need-Build; if ($blocked) { return $blocked }
    $r = Invoke-TestProject (Proj 'RoServer.Protocol.Tests') 'VectorTests'
    $f = Format-TestResult $r 'VectorTests'
    $bins = @(Get-ChildItem (Join-Path $Root 'protocol/vectors') -Filter *.bin).Count
    if ($vecStale) { return New-Result 'FAIL' "$($vecStale.Count) vector files out of date; $($f.Reason)" $vecStale }
    if ($script:G0.Code -notin 0, 1) { return New-Result 'FAIL' "gen_packets.py --check did not run: $($g0.Reason)" }
    New-Result $f.Status "$bins vectors current; $($f.Reason) (C# decode/encode both ways)" $f.Details
}

function Gate-G2ARCH {
    $blocked = Need-Build; if ($blocked) { return $blocked }
    Format-TestResult (Invoke-TestProject (Proj 'RoServer.Architecture.Tests') $null) 'Architecture.Tests (F1/A4)'
}

function Gate-G2API {
    $snap = Join-Path $Server 'tests/RoServer.GameApi.Tests/api-surface.txt'
    $saved = if (Test-Path $snap) { (Get-Content $snap -TotalCount 1) -replace '^version ', '' } else { '(none)' }
    $src = Get-Content (Join-Path $Server 'src/RoServer.GameApi/ApiCore.cs') -Raw
    $cur = if ($src -match 'Major\s*=\s*(\d+);[\s\S]*?Minor\s*=\s*(\d+);') { "$($Matches[1]).$($Matches[2])" } else { '?' }
    $blocked = Need-Build; if ($blocked) { $blocked.Reason += "; snapshot version $saved, ApiVersion $cur"; return $blocked }
    $f = Format-TestResult (Invoke-TestProject (Proj 'RoServer.GameApi.Tests') 'SnapshotTests') 'A10 SnapshotTests'
    $f.Reason += " (snapshot version $saved, ApiVersion $cur)"
    if ($f.Status -eq 'FAIL' -and $saved -ne $cur) { $f.Reason += '; ApiVersion was raised: refresh with RO_UPDATE_API_SNAPSHOT=1 and commit api-surface.txt' }
    elseif ($f.Status -eq 'FAIL') { $f.Reason += '; surface changed without an ApiVersion bump' }
    $f
}

function Gate-G3 {
    $blocked = Need-Build; if ($blocked) { return $blocked }
    $d = Invoke-Native 'G3-docker-info' 'docker' @('info', '--format', '{{.ServerVersion}}')
    if ($d.Code -ne 0) { return New-Result 'SKIP' 'Docker is not running (Testcontainers needs it)' }
    Format-TestResult (Invoke-TestProject (Proj 'RoServer.Integration.Tests') $null) 'Integration.Tests'
}

function Test-Port([int]$Port) {
    $c = [System.Net.Sockets.TcpClient]::new()
    try { $c.ConnectAsync('127.0.0.1', $Port).Wait(500) -and $c.Connected } catch { $false } finally { $c.Dispose() }
}

function Invoke-PyGate([string]$Name, [string]$Script, [string[]]$Arguments = @(), [int]$TimeoutSeconds = 1800) {
    <# The Python runners (G4, G5, G-S3) print progress and end with one "PASS|FAIL|SKIP <reason>" line;
       exit 0 pass, 1 fail, 3 skip. They stage their own copy of build/ro_server and start and stop their servers. #>
    $blocked = Need-Build; if ($blocked) { return $blocked }
    $env:RO_GATE_WORK = $WorkDir
    $r = Invoke-Native $Name $Python (@($Script) + $Arguments) $Root $TimeoutSeconds
    $last = @($r.Lines | Where-Object { $_ -match '^(PASS|FAIL|SKIP) ' }) | Select-Object -Last 1
    $reason = if ($last) { $last -replace '^(PASS|FAIL|SKIP) ', '' } else { "exit $($r.Code)$(if ($r.Code -eq -999) { " (timeout $TimeoutSeconds s)" }): $(($r.Lines | Select-Object -Last 1))" }
    $details = @($r.Lines | Where-Object { $_ -match '^\s*(FAIL|PASS) |DIFFERENT|^\S+\s+(rathena|ro_server)\s+FAILED' } | Select-Object -First 30)
    switch ($r.Code) {
        0 { New-Result 'PASS' $reason $details }
        3 { New-Result 'SKIP' $reason }
        default { New-Result 'FAIL' $reason ($details + "log: $($r.Log)") }
    }
}

function Gate-G4 {
    # tools/gate/g4_mcp.py: starts its own ro_server (MCP on, ports 7970-7972, database ro_diff), runs
    # ro_connect_test and the server-MCP scenarios, stops the server.
    Invoke-PyGate 'G4-mcp' (Join-Path $GateDir 'g4_mcp.py') @() 600
}

function Gate-G5 {
    # tools/RoServer.Diff/diff_run.py: same scenarios on docker rathena and on ro_server through ro_proxy, L1
    # compared with protocol/diff_rules.yaml (PRD §9.2). SKIP when rathena (6900/5121) is down.
    Invoke-PyGate 'G5-diff' (Join-Path $Server 'tools/RoServer.Diff/diff_run.py') @() 1800
}

function Gate-G6 {
    # tools/gate/g6_load.py: starts its own ro_server (MCP on, ports 7980-7982, database ro_load), runs tools/RoServer.Bot
    # (50 bots: ramp, 120 s load, 90 s chaos with disconnects, warp kills and relog storms), checks map loop p95/p99,
    # memory growth, sessions and the server log, stops the server (PRD §10 layers 6-7).
    Invoke-PyGate 'G6-load' (Join-Path $GateDir 'g6_load.py') $(if ($UpdateBaseline) { @('--update-baseline') } else { @() }) 1200
}

function Get-ServerExe { Join-Path $Root "build/ro_server/bin/RoServer.Host/$Configuration/net10.0/ro_server$Exe" }

function Gate-GS1 {
    $blocked = Need-Build; if ($blocked) { return $blocked }
    $exe = Get-ServerExe
    if (-not (Test-Path $exe)) { return New-Result 'FAIL' "built server not found: $exe" }
    $modes = 'dev', 'strict'
    $logDir = $LogDir; $work = $WorkDir; $srv = $Server
    $runs = $modes | ForEach-Object -ThrottleLimit 2 -Parallel {
        $json = Join-Path $using:work "script-check-$_.json"
        Remove-Item $json -ErrorAction SilentlyContinue
        Push-Location $using:srv
        $out = & $using:exe --script-check --script-mode $_ --json $json 2>&1 | ForEach-Object { "$_" }
        $code = $LASTEXITCODE
        Pop-Location
        Set-Content (Join-Path $using:logDir "G-S1-$_.log") (@("exit $code") + $out) -Encoding utf8
        [pscustomobject]@{ Mode = $_; Code = $code; Json = $json; Out = $out }
    }
    $dev = $runs | Where-Object Mode -eq 'dev'; $strict = $runs | Where-Object Mode -eq 'strict'
    if ($dev.Code -ne 0) { return New-Result 'FAIL' "--script-mode dev exit $($dev.Code): $(($dev.Out | Select-Object -First 2) -join ' / ')" $dev.Out }
    if (-not (Test-Path $strict.Json)) { return New-Result 'FAIL' "--script-mode strict wrote no report (exit $($strict.Code))" $strict.Out }
    $s = Get-Content $strict.Json -Raw | ConvertFrom-Json -AsHashtable
    # disabledAllow: reviewed NPCs that cannot run (e.g. a pre-renewal function); they do not count as disabled
    $baseline = Read-Baseline
    $allow = @($baseline['disabledAllow'] | Where-Object { $_ })
    $disabledList = @($s['disabled'] | Where-Object { $_ })
    $allowed = @($disabledList | Where-Object { $d = $_; $allow | Where-Object { $_.exName -eq $d.exName -and (-not $_.file -or $_.file -eq $d.file) } })
    $staleAllow = @($allow | Where-Object { $a = $_; -not ($disabledList | Where-Object { $_.exName -eq $a.exName }) } | ForEach-Object { $_.exName })
    $s['npcsDisabled'] = [int]$s['npcsDisabled'] - $allowed.Count
    $now = [ordered]@{
        recordedAt = (Get-Date -Format 'yyyy-MM-dd')
        rathena = (git -C (Join-Path $Root 'upstream/rathena') rev-parse --short HEAD)
        fileCount = $s.fileCount; filesParsed = $s.filesParsed; scriptErrors = $s.scriptErrors
        npcsChecked = $s.npcsChecked; npcsDisabled = $s.npcsDisabled
        commandsUsed = $s.commandsUsed; commandsUsedNotAdapted = $s.commandsUsedNotAdapted
        doneLoading = $s.doneLoading
    }
    $script:ScriptCheckNow = $now
    $base = $baseline['scriptCheck']
    $problems = @(); $better = @()
    if ($s.filesParsed -ne $s.fileCount) { $problems += "$($s.fileCount - $s.filesParsed) of $($s.fileCount) files not parsed" }
    $summary = "dev ok; strict: $($s.filesParsed)/$($s.fileCount) files, $($s.scriptErrors) script errors, $($s.npcsDisabled) of $($s.npcsChecked) script NPCs disabled ($($allowed.Count) more allowed by disabledAllow), $($s.commandsUsedNotAdapted) of $($s.commandsUsed) used commands without adapter"
    if ($staleAllow) { $problems += "disabledAllow entries no longer disabled (remove them): $($staleAllow -join ', ')" }
    $strictOk = $strict.Code -eq 0 -or ($s.npcsDisabled -eq 0 -and $s.filesParsed -eq $s.fileCount -and $allowed.Count -gt 0)
    if ($strictOk -and -not $problems) { return New-Result 'PASS' "$summary; strict passes outright (PRD V1 target met)" }
    if (-not $base) { return New-Result 'FAIL' "$summary; no baseline yet: review and run with -UpdateBaseline" }
    foreach ($k in 'scriptErrors', 'npcsDisabled', 'commandsUsedNotAdapted') {
        if ($s[$k] -gt $base[$k]) { $problems += "$k $($s[$k]) > baseline $($base[$k])" }
        elseif ($s[$k] -lt $base[$k]) { $better += "$k $($s[$k]) < baseline $($base[$k])" }
    }
    $dl = $s.doneLoading; $bdl = $base.doneLoading
    $diffDl = @('npcs', 'warps', 'shops', 'scripts', 'spawnSets' | Where-Object { $dl[$_] -ne $bdl[$_] } | ForEach-Object { "$_ $($dl[$_]) (baseline $($bdl[$_]))" })
    if ($diffDl) { $problems += "Done loading counts changed: $($diffDl -join ', '); check against rAthena's map-server log, then -UpdateBaseline" }
    if ($problems) { return New-Result 'FAIL' "$summary; regression: $($problems -join '; ')" }
    $note = if ($better) { "; improved ($($better -join ', ')): lower the baseline with -UpdateBaseline" } else { '; equal to baseline' }
    New-Result 'PASS' "$summary$note"
}

function Gate-GS2 {
    $digest = Join-Path $Server 'tests/RoServer.Scripting.Tests/Fixtures/rathena-disasm-digest.txt'
    if (-not (Test-Path $digest)) { return New-Result 'SKIP' 'no V2 digest yet (tests/RoServer.Scripting.Tests/Fixtures/rathena-disasm-digest.txt; made with the DEBUG_DISASM docker image)' }
    $blocked = Need-Build; if ($blocked) { return $blocked }
    Format-TestResult (Invoke-TestProject (Proj 'RoServer.Scripting.Tests') 'RathenaDisassemblyTests') 'V2 RathenaDisassemblyTests'
}

function Gate-GS3 {
    # tools/RoServer.Diff/conformance.py: every test NPC in tests/script_conformance on the conformance rathena
    # (docker/compose.conformance.yml, started and stopped by the runner) and on ro_server (PRD §9.4 V3).
    Invoke-PyGate 'G-S3-conformance' (Join-Path $Server 'tools/RoServer.Diff/conformance.py') @() 2400
}

function Gate-GS4 {
    # tools/gate/gs4_coverage.py: per used script command, G-S3 case and unit tests; ratchet "scriptCoverage" in
    # baseline.json. Reuses G-S1's strict report when G-S1 ran in this run, else runs --script-check itself.
    $strict = Join-Path $WorkDir 'script-check-strict.json'
    $a = @('--work', $WorkDir) + $(if (Test-Path $strict) { @('--script-check', $strict) } else { @() }) + $(if ($UpdateBaseline) { @('--update-baseline') } else { @() })
    # Without -Quick also branch coverage (tools/gate/branch_coverage.py: Scripting, GameApi and Integration tests
    # under coverlet; ratchet "branchCoverage").
    $a += $(if (-not $Quick) { @('--branch') } else { @() })
    Invoke-PyGate 'G-S4-coverage' (Join-Path $GateDir 'gs4_coverage.py') $a 3600
}

function Gate-G7 {
    # tools/gate/crash_test.py: own ro_server (database ro_crash, the G6 ports, MCP db tools on), seven hard kills
    # during trades, storage, vending and mail (five before COMMIT with fault_inject db_kill, two at random moments),
    # then the item totals in the database (PRD M4-2, §3.2 #8, §10 layer 7).
    Invoke-PyGate 'G7-crash' (Join-Path $GateDir 'crash_test.py') @() 1800
}

function Gate-F10 {
    $json = Join-Path $WorkDir 'f10.json'
    $r = Invoke-Native 'F10' $Python @((Join-Path $GateDir 'f10_check.py'), '--cache-dir', (Join-Path $WorkDir 'cache'), '--json', $json)
    $last = $r.Lines | Select-Object -Last 1
    $fails = @($r.Lines | Where-Object { $_ -like 'FAIL *' })
    $notes = @($r.Lines | Where-Object { $_ -like 'note *' })
    if ($r.Code -eq 0) { return New-Result 'PASS' "$last" $notes }
    if ($fails) { return New-Result 'FAIL' "$($fails[0] -replace '^FAIL ', '')$(if ($fails.Count -gt 1) { " (+$($fails.Count - 1) more)" })" ($fails + $notes) }
    New-Result 'FAIL' "f10_check.py exit $($r.Code): $last"
}

function Gate-SEC {
    $r = Invoke-Native 'SEC' $Python @((Join-Path $GateDir 'secret_scan.py'), '--json', (Join-Path $WorkDir 'secrets.json'))
    $last = $r.Lines | Select-Object -Last 1
    $fails = @($r.Lines | Where-Object { $_ -like 'FAIL *' })
    $other = @($r.Lines | Where-Object { $_ -like 'note*' })
    if ($r.Code -eq 0) { return New-Result 'PASS' $last $other }
    if ($fails) { return New-Result 'FAIL' "$($fails[0] -replace '^FAIL ', '')$(if ($fails.Count -gt 1) { " (+$($fails.Count - 1) more)" })" ($fails + $other) }
    New-Result 'FAIL' "secret_scan.py exit $($r.Code): $last"
}

# Order = run order (cheap first; views after G2 so they reuse its results). Report is in PRD order.
$Gates = @(
    @{ Id = 'G0';      Fn = 'Gate-G0';     Slow = $false; Title = 'packet generator --check' }
    @{ Id = 'F10';     Fn = 'Gate-F10';    Slow = $false; Title = 'no rAthena copies under ro_server' }
    @{ Id = 'SEC';     Fn = 'Gate-SEC';    Slow = $false; Title = 'secret scan' }
    @{ Id = 'G2';      Fn = 'Gate-G2';     Slow = $false; Title = 'dotnet build + unit tests' }
    @{ Id = 'G2-VEC';  Fn = 'Gate-G2VEC';  Slow = $false; Title = 'protocol vectors' }
    @{ Id = 'G2-ARCH'; Fn = 'Gate-G2ARCH'; Slow = $false; Title = 'architecture tests' }
    @{ Id = 'G2-API';  Fn = 'Gate-G2API';  Slow = $false; Title = 'A10 api-surface snapshot' }
    @{ Id = 'G-S1';    Fn = 'Gate-GS1';    Slow = $false; Title = 'V1 script check' }
    @{ Id = 'G-S2';    Fn = 'Gate-GS2';    Slow = $false; Title = 'V2 disassembly digest' }
    @{ Id = 'G-S3';    Fn = 'Gate-GS3';    Slow = $true;  Title = 'V3 command conformance (conformance rathena in docker)' }
    @{ Id = 'G-S4';    Fn = 'Gate-GS4';    Slow = $false; Title = 'V4 command coverage (G-S3 cases and unit tests per used command)' }
    @{ Id = 'G1';      Fn = 'Gate-G1';     Slow = $true;  Title = 'C++ build, ctest, handler/module lists' }
    @{ Id = 'G3';      Fn = 'Gate-G3';     Slow = $true;  Title = 'PostgreSQL integration tests' }
    @{ Id = 'G4';      Fn = 'Gate-G4';     Slow = $true;  Title = 'server MCP scenarios + ro_connect_test (own ro_server)' }
    @{ Id = 'G5';      Fn = 'Gate-G5';     Slow = $true;  Title = 'cross-server diff tests (L1, needs docker rathena)' }
    @{ Id = 'G6';      Fn = 'Gate-G6';     Slow = $true;  Title = 'load and chaos (50 bots, own ro_server)' }
    @{ Id = 'G7';      Fn = 'Gate-G7';     Slow = $true;  Title = 'crash test (kills before COMMIT and at random during trades, storage, vending, mail; own ro_server)' }
)
$ReportOrder = 'G0', 'G1', 'G2', 'G2-VEC', 'G2-ARCH', 'G2-API', 'G3', 'G4', 'G5', 'G6', 'G7', 'G-S1', 'G-S2', 'G-S3', 'G-S4', 'F10', 'SEC'

if ($List) {
    $Gates | Sort-Object { $ReportOrder.IndexOf($_.Id) } | ForEach-Object { '{0,-8} {1}{2}' -f $_.Id, $_.Title, $(if ($_.Slow) { '  (left out by -Quick)' }) }
    exit 0
}

function Expand-Ids([string[]]$Items) { @($Items | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ }) }
$onlyIds = Expand-Ids $Only; $skipIds = Expand-Ids $Skip
foreach ($id in $onlyIds + $skipIds) {
    if (-not ($Gates | Where-Object { $_.Id -like $id })) { Write-Error "unknown gate '$id'; known: $($ReportOrder -join ', ')" }
}
$selected = @($Gates | Where-Object {
    $g = $_
    (-not $onlyIds -or ($onlyIds | Where-Object { $g.Id -like $_ })) -and -not ($skipIds | Where-Object { $g.Id -like $_ })
})

Write-Host "ro_server gates: $($selected.Id -join ', ')$(if ($Quick) { ' (quick)' }); logs in $LogDir"
$results = [ordered]@{}
$sw0 = [Diagnostics.Stopwatch]::StartNew()
# With G2 selected, run all unit test projects in one parallel batch before the views.
foreach ($g in $selected) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    if ($Quick -and $g.Slow) { $res = New-Result 'SKIP' 'quick mode' }
    else {
        try { $res = & $g.Fn }
        catch { $res = New-Result 'FAIL' "gate script error: $($_.Exception.Message) at line $($_.InvocationInfo.ScriptLineNumber)" }
    }
    $res.Seconds = [math]::Round($sw.Elapsed.TotalSeconds, 1)
    $results[$g.Id] = $res
    $color = @{ PASS = 'Green'; FAIL = 'Red'; SKIP = 'Yellow' }[$res.Status]
    Write-Host ('[{0}] {1,-8} {2}  ({3}s)' -f $res.Status, $g.Id, $res.Reason, $res.Seconds) -ForegroundColor $color
    if ($res.Status -eq 'FAIL' -or $VerbosePreference -eq 'Continue') { $res.Details | Select-Object -First 12 | ForEach-Object { Write-Host "           $_" } }
}

if ($UpdateBaseline) {
    if (-not $script:ScriptCheckNow) { Write-Warning '-UpdateBaseline needs G-S1 to run (and dev mode to pass); baseline not changed' }
    else {
        $b = Read-Baseline
        $b['scriptCheck'] = $script:ScriptCheckNow
        ($b | ConvertTo-Json -Depth 8) + "`n" | Set-Content $BaselineFile -Encoding utf8NoBOM -NoNewline
        Write-Host "baseline updated: $BaselineFile (scriptCheck)"
    }
}

$fail = @($results.Keys | Where-Object { $results[$_].Status -eq 'FAIL' })
$summary = [ordered]@{
    at = (Get-Date -Format o); quick = [bool]$Quick; seconds = [math]::Round($sw0.Elapsed.TotalSeconds, 1)
    gates = [ordered]@{}
}
foreach ($id in $ReportOrder) { if ($results.Contains($id)) { $summary.gates[$id] = $results[$id] } }
$summary | ConvertTo-Json -Depth 6 | Set-Content (Join-Path $WorkDir 'last-run.json') -Encoding utf8NoBOM
Write-Host ''
Write-Host ('{0} passed, {1} failed, {2} skipped in {3}s; summary {4}' -f
    @($results.Values | Where-Object Status -eq 'PASS').Count, $fail.Count, @($results.Values | Where-Object Status -eq 'SKIP').Count,
    $summary.seconds, (Join-Path $WorkDir 'last-run.json'))
if ($fail) { Write-Host "FAILED: $($fail -join ', ')" -ForegroundColor Red; exit 1 }
exit 0
