# Focuses Jibbers and presses keys in order, each held for 150 ms, with a gap after each. Used to drive a joined
# player's menu after F8 has moved the keyboard to them. The game's input (Rewired, raw input) needs the hardware scan
# code as well as the virtual key: without it, the keys don't reach the game.
#   keys.ps1 -Keys F8
#   keys.ps1 -Keys Up,Enter -GapMs 1500
# Names: F8, F9, F10, Up, Down, Left, Right, Enter, Back (Backspace), R.
param([Parameter(Mandatory)][string[]]$Keys, [int]$GapMs = 700)
Add-Type @"
using System; using System.Runtime.InteropServices;
public class KeyWin { [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] public static extern void keybd_event(byte k, byte s, uint f, UIntPtr e); }
"@
# Virtual key, scan code, extended key.
$map = @{
    F8 = 0x77, 0x42, 0; F9 = 0x78, 0x43, 0; F10 = 0x79, 0x44, 0
    Up = 0x26, 0x48, 1; Down = 0x28, 0x50, 1; Left = 0x25, 0x4B, 1; Right = 0x27, 0x4D, 1
    Enter = 0x0D, 0x1C, 0; Back = 0x08, 0x0E, 0; R = 0x52, 0x13, 0
}
$h = (Get-Process Jibbers -ErrorAction Stop).MainWindowHandle
[KeyWin]::keybd_event(0x12, 0, 0, [UIntPtr]::Zero); [KeyWin]::SetForegroundWindow($h) | Out-Null; [KeyWin]::keybd_event(0x12, 0, 2, [UIntPtr]::Zero)
Start-Sleep -Milliseconds 500
# A comma-separated list arrives as one string when run with pwsh -File.
foreach ($k in ($Keys -join ",").Split(",")) {
    if (-not $map.ContainsKey($k)) { throw "unknown key '$k'" }
    $vk, $scan, $ext = $map[$k]
    [KeyWin]::keybd_event([byte]$vk, [byte]$scan, [uint32]$ext, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 150
    [KeyWin]::keybd_event([byte]$vk, [byte]$scan, [uint32]($ext -bor 2), [UIntPtr]::Zero)
    Start-Sleep -Milliseconds $GapMs
    "pressed $k"
}
