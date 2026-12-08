#!/bin/bash
# trial.sh K (run with bash): respawn rider K, then sample both riders at about 4, 10 and 20 s.
K=${1:-1}
cd "$(dirname "$0")/../.."
R="pwsh.exe -NoProfile -File probe/build/run.ps1"
f=probe/snippets/respawnk.cs
sed -i "s/const int K = [0-9]*;/const int K = $K;/" $f
$R respawnk 2>&1 | grep -a "respawned"
$R riders 2>&1 | grep -a "player\|powder" >/dev/null
for t in 4 6 10; do sleep $t; echo "--- +$t s"; $R riders 2>&1 | grep -a "player\|powder"; done
