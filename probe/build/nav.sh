#!/bin/bash
# nav.sh (run with bash): from the main menu, PLAY > SPLITSCREEN > Joyosa Park, wait for player 1 in the level, join player 2.
cd "$(dirname "$0")/../.."
R="pwsh.exe -NoProfile -File probe/build/run.ps1"
f=probe/snippets/clickbtn.cs
click() { sed -i "s/const string Click = \"[^\"]*\";/const string Click = \"$1\";/" $f; out=$($R clickbtn 2>&1); sed -i 's/const string Click = "[^"]*";/const string Click = "";/' $f; echo "$out" | grep -a "clicking\|clicked"; }
for i in $(seq 1 40); do if $R clickbtn 2>&1 | grep -qa "PlayButton"; then break; fi; sleep 5; done
click PlayButton; sleep 3
click SplitscreenButton; sleep 3
click "Joyosa Park"
for i in $(seq 1 60); do sleep 5; out=$($R riders 2>&1); if echo "$out" | grep -a "player 1" | grep -qv "(0.00, 0.00, 0.00)"; then break; fi; done
echo "$out" | grep -a "player"
sleep 8
$R join 2>&1 | grep -a "join"
sleep 20
$R riders 2>&1 | grep -a "player"
