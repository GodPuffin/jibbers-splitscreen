# Builds a snippet, queues it for the in-game SplitProbe plugin, waits for its output and prints it.
#   run.ps1 discover
param([Parameter(Mandatory)][string]$Snippet, [int]$TimeoutSec = 30)
. (Join-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) "tools\env.ps1")
$r = & "$PSScriptRoot\build.ps1" -Snippet $Snippet
$name = ($r | Select-Object -Last 1) -replace '^queued ', ''
$out = "$Game\BepInEx\probe\out\$name.txt"
$deadline = (Get-Date).AddSeconds($TimeoutSec)
while (-not (Test-Path $out)) {
    if ((Get-Date) -gt $deadline) { throw "no output from $name after $TimeoutSec s (game paused, unfocused or not running?)" }
    Start-Sleep -Milliseconds 250
}
Start-Sleep -Milliseconds 100
Get-Content $out
