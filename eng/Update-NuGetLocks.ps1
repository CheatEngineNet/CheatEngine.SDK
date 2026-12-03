[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw 'Run this helper on Windows to regenerate Native AOT locks.' }
Set-Location (Join-Path $PSScriptRoot '..')

function Invoke-LockRestore {
    param([string] $Target, [switch] $Locked, [string[]] $Properties = @())
    $mode = if ($Locked) { '--locked-mode' } else { '--force-evaluate' }
    dotnet restore $Target $mode @Properties
    if ($LASTEXITCODE -ne 0) { throw "Restore of '$Target' failed (exit $LASTEXITCODE)." }
}

$projects = @(git ls-files -- '*.csproj')
if ($LASTEXITCODE -ne 0 -or $projects.Count -eq 0) { throw 'Could not enumerate tracked projects.' }
foreach ($project in $projects) {
    Invoke-LockRestore $project
}

Invoke-LockRestore 'CheatEngine.SDK.slnx' -Locked
Invoke-LockRestore 'tests/CheatEngine.SDK.AotProbe/CheatEngine.SDK.AotProbe.csproj' -Locked
