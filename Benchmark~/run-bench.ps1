<#
.SYNOPSIS
  Runs the TJBake benchmark player and collects its CSV rows into results/.

.DESCRIPTION
  Each run is a fresh process. The player takes the whole screen, so by default the script waits until nobody has
  touched the keyboard or mouse for -IdleMinutes; -Force skips that.

  Suites:
    baseline  TJBake's Entities host, everything on, ramp to N60.
    diagnose  baseline, then each switch on its own (shadows, SSAO, outline pass, still, auto LODs, 1080p), then the
              GameObject baseline.
    fixed     TJBake at fixed counts (1k, 5k, 10k, 20k, 30k).
    passes    baseline, then SSAO and the outline pass both off: the cost of skinning alone.
    prepass   baseline, then the DepthNormals pre-pass on 2 bones and on 1, then SSAO with no pre-pass (from depth,
              after the opaques) and SSAO off.

.EXAMPLE
  pwsh -File run-bench.ps1 -Suite diagnose

.EXAMPLE
  # Before/after: copy Build/Windows to Build/Before first, rebuild with the change, then alternate the two.
  pwsh -File run-bench.ps1 -Suite baseline -Repeat 3 -Compare Build/Before/TJBakeBench.exe
#>
param(
    [ValidateSet('baseline', 'diagnose', 'fixed', 'passes', 'prepass')][string]$Suite = 'baseline',
    [string]$Exe = (Join-Path $PSScriptRoot 'Build/Windows/TJBakeBench.exe'),
    # A second player to alternate with run by run, so a before/after pair sees the same background load. This PC is
    # shared with other sessions' Editors: runs minutes apart can differ by half, runs side by side by a few percent.
    [string]$Compare = '',
    # Multiplies the screen's resolution, for a screen that isn't 4K: 1.25 on 3072x1728 renders 3840x2160.
    [double]$RenderScale = 1.0,
    [int]$Repeat = 1,
    [int]$IdleMinutes = 10,
    [string]$Label = '',
    # A folder: each run saves a picture of its first step there, named after its player and switches.
    [string]$Shot = '',
    [switch]$Force
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path $Exe)) { throw "No player at $Exe. Build it with build-bench.ps1." }

Add-Type -Namespace TJBakeBench -Name Idle -MemberDefinition @'
[StructLayout(LayoutKind.Sequential)] public struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
[DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);
public static double Minutes() {
    var i = new LASTINPUTINFO(); i.cbSize = (uint)Marshal.SizeOf(i); GetLastInputInfo(ref i);
    return ((uint)Environment.TickCount - i.dwTime) / 60000.0;
}
'@

# Always full screen at the screen's own size: the player otherwise reuses whatever size it last ran at.
# The panel's own pixels: Windows display scaling makes .NET report a smaller desktop.
$video = Get-CimInstance Win32_VideoController | Where-Object CurrentHorizontalResolution | Select-Object -First 1
$screenArgs = @('-screen-fullscreen', '1', '-screen-width', $video.CurrentHorizontalResolution, '-screen-height', $video.CurrentVerticalResolution)
# The 1080p run's scale, whatever the screen.
$scale1080 = [string](1080 / $video.CurrentVerticalResolution)

$results = Join-Path $PSScriptRoot 'results'
New-Item -ItemType Directory -Force $results | Out-Null
$csv = Join-Path $results ("{0}-{1}.csv" -f $env:COMPUTERNAME.ToLower(), (Get-Date -Format 'yyyy-MM-dd'))

$runs = switch ($Suite) {
    'baseline' { , @() }
    'passes'   { @(), @('-bench-ssao', 'off', '-bench-outlinepass', 'off') }
    'fixed'    { , @('-bench-mode', 'fixed') }
    'prepass'  { @(), @('-bench-prepassbones', '2'), @('-bench-prepassbones', '1'), @('-bench-ssao', 'afteropaque'), @('-bench-ssao', 'off') }
    'diagnose' {
        @(), @('-bench-shadows', 'off'), @('-bench-ssao', 'off'), @('-bench-outlinepass', 'off'), @('-bench-still'),
        @('-bench-lod', 'auto'), @('-bench-renderscale', $scale1080), @('-bench-host', 'gameobject')
    }
}

# N60 from a straight line through the run's steps between 4 and 25 ms: frame time grows in proportion to the crowd,
# and the fit is far steadier than the ramp's own answer, which stops at the first noisy step past 1/60 s.
function Get-Fit($rows) {
    $points = @($rows | Where-Object { $_.phase -ne 'result' -and [double]$_.median_ms -ge 4 -and [double]$_.median_ms -le 25 })
    if ($points.Count -lt 2) { return [pscustomobject]@{ N60 = ''; MsPer1000 = [double]::NaN } }
    $n = $points.Count
    $sx = ($points | ForEach-Object { [double]$_.count } | Measure-Object -Sum).Sum
    $sy = ($points | ForEach-Object { [double]$_.median_ms } | Measure-Object -Sum).Sum
    $sxx = ($points | ForEach-Object { [double]$_.count * [double]$_.count } | Measure-Object -Sum).Sum
    $sxy = ($points | ForEach-Object { [double]$_.count * [double]$_.median_ms } | Measure-Object -Sum).Sum
    $slope = ($n * $sxy - $sx * $sy) / ($n * $sxx - $sx * $sx)
    $intercept = ($sy - $slope * $sx) / $n
    [pscustomobject]@{ N60 = [int]([math]::Round((1000 / 60 - $intercept) / $slope / 10) * 10); MsPer1000 = $slope * 1000 }
}

$players = @($Exe) + @($Compare | Where-Object { $_ })
foreach ($p in $players) { if (-not (Test-Path $p)) { throw "No player at $p" } }
# One player on screen at a time, across every checkout on this PC: two would share the GPU and the screen.
# Windows frees the mutex if this script dies.
$screen = [System.Threading.Mutex]::new($false, 'Local\TJBakeBenchScreen')
foreach ($n in 1..([math]::Max($Repeat, 1))) {
    foreach ($extra in $runs) {
    foreach ($player in $players) {
        try { if (-not $screen.WaitOne(0)) { Write-Host 'Waiting: another benchmark run has the screen.'; $null = $screen.WaitOne() } }
        catch [System.Threading.AbandonedMutexException] { }
        try {
        while (-not $Force -and [TJBakeBench.Idle]::Minutes() -lt $IdleMinutes) {
            Write-Host ("Waiting: the PC was used {0:N1} min ago (needs {1})." -f [TJBakeBench.Idle]::Minutes(), $IdleMinutes)
            Start-Sleep -Seconds 60
        }
        $editors = @(Get-Process Unity -ErrorAction SilentlyContinue).Count
        $which = if ($players.Count -gt 1) { "player=" + (Split-Path (Split-Path $player -Parent) -Leaf) } else { '' }
        $runLabel = (@($Label, $which, "editors-open=$editors") | Where-Object { $_ }) -join ' '
        $playerArgs = $screenArgs + @('-bench-max', '250000', '-bench-out', "`"$csv`"", '-bench-label', "`"$runLabel`"", '-logFile', "`"$(Join-Path $results 'last-run.log')`"")
        if ($extra -notcontains '-bench-renderscale') { $playerArgs += @('-bench-renderscale', [string]$RenderScale) }
        $playerArgs += $extra
        if ($Shot) {
            New-Item -ItemType Directory -Force $Shot | Out-Null
            $shotName = ((@(Split-Path (Split-Path $player -Parent) -Leaf) + $extra) -join '') -replace '-bench', ''
            $playerArgs += @('-bench-shot', "`"$(Join-Path (Resolve-Path $Shot) "$shotName.png")`"")
        }
        Write-Host "Run: $($extra -join ' ') $which"
        # This run's rows are the ones after those already in the file: timestamps are whole seconds, and the previous
        # run's last rows can share this run's first second.
        $before = if (Test-Path $csv) { @(Import-Csv $csv).Count } else { 0 }
        $p = Start-Process -FilePath $player -ArgumentList $playerArgs -PassThru
        $null = $p.Handle
        if (-not $p.WaitForExit(20 * 60 * 1000)) { $p.Kill(); Write-Warning 'Run took over 20 minutes; stopped.' }
        } finally { $screen.ReleaseMutex() }
        $rows = @(Import-Csv $csv | Select-Object -Skip $before)
        $result = $rows | Where-Object phase -eq 'result' | Select-Object -Last 1
        if ($result) {
            $fit = Get-Fit $rows
            Write-Host ("  N60 = {0}, fitted {1} ({2:N3} ms per 1000 units) ({3}, lod {4}, shadows {5}, ssao {6}, outline {7}, move {8})" -f `
                $result.count, $fit.N60, $fit.MsPer1000, $result.host, $result.lod, $result.shadows, $result.ssao, $result.outlinepass, $result.move)
        }
    }
    }
}
Write-Host "Rows in $csv"
