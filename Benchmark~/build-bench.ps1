<#
.SYNOPSIS
  Builds the TJBake benchmark player into Build/Windows.

.DESCRIPTION
  Unity cannot run a project whose path has a folder ending in "~": it hides those paths, so no package script binds
  and URP never loads. This folder ends in "~" so that projects installing TJBake skip it. The script therefore mirrors
  Assets, Packages and ProjectSettings to a working copy outside the repo (kept between builds, so imports are cached),
  points its manifest at this TJBake checkout, and builds there. New .meta files Unity makes come back to the repo.

.EXAMPLE
  pwsh -File build-bench.ps1
#>
param(
    # Default: one working copy per TJBake checkout, so builds from two checkouts or worktrees never share one.
    [string]$Work = '',
    [int]$Vertices = 4000
)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$repo = Split-Path $here -Parent
if (-not $Work) {
    $id = [Convert]::ToHexString([Security.Cryptography.SHA1]::HashData([Text.Encoding]::UTF8.GetBytes($repo.ToLowerInvariant()))).Substring(0, 8)
    $Work = Join-Path $env:LOCALAPPDATA "TJBakeBench/project-$id"
}
$version = ((Get-Content (Join-Path $here 'ProjectSettings/ProjectVersion.txt') -TotalCount 1) -split ':\s*')[1].Trim()
$unity = "C:\Program Files\Unity\Hub\Editor\$version\Editor\Unity.exe"
if (-not (Test-Path $unity)) { throw "Unity $version is not installed at $unity" }

# Mirror the sources; the generated folders and Unity's own state in the working copy are left alone.
foreach ($dir in 'Assets', 'Packages', 'ProjectSettings') {
    $null = robocopy (Join-Path $here $dir) (Join-Path $Work $dir) /MIR /NFL /NDL /NJH /NJS /NP /XD Generated StreamingAssets Resources
    if ($LASTEXITCODE -ge 8) { throw "robocopy $dir failed ($LASTEXITCODE)" }
}
$manifestPath = Join-Path $Work 'Packages/manifest.json'
$manifest = Get-Content $manifestPath -Raw | ConvertFrom-Json
$manifest.dependencies.'com.memori-studios.tjbake' = 'file:' + ($repo -replace '\\', '/')
$manifest | ConvertTo-Json -Depth 10 | Set-Content $manifestPath -Encoding utf8NoBOM

$buildDir = Join-Path $here 'Build/Windows'
$log = Join-Path $here 'Build/build.log'
New-Item -ItemType Directory -Force (Split-Path $log) | Out-Null
$arguments = @('-batchmode', '-projectPath', "`"$Work`"", '-executeMethod', 'TJBakeBench.Editor.BenchSetup.Build',
    '-bench-build-dir', "`"$buildDir`"", '-bench-verts', $Vertices, '-logFile', "`"$log`"")
Write-Host "Building in $Work (log: $log)"
$started = Get-Date
$p = Start-Process -FilePath $unity -ArgumentList $arguments -PassThru -WindowStyle Hidden
$null = $p.Handle
$p.WaitForExit()

# Bring back any .meta Unity made for a new file in Assets/Bench.
Get-ChildItem (Join-Path $Work 'Assets/Bench') -Recurse -Filter *.meta | ForEach-Object {
    $target = Join-Path $here ($_.FullName.Substring($Work.Length).TrimStart('\', '/'))
    if (-not (Test-Path $target) -and (Test-Path ($target -replace '\.meta$', ''))) { Copy-Item $_.FullName $target; Write-Host "New meta: $target" }
}
Select-String -Path $log -Pattern '\[bench\]|error CS' | ForEach-Object { $_.Line }
Write-Host ("Exit {0} after {1:N0} s" -f $p.ExitCode, ((Get-Date) - $started).TotalSeconds)
exit $p.ExitCode
