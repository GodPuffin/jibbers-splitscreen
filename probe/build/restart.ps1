# Restarts Jibbers (offline launch through Steam's app id, windowed 1600x900) and brings its window to the front.
Stop-Process -Name Jibbers -Force -ErrorAction SilentlyContinue
Start-Sleep 3
$env:SteamAppId = "4314170"; $env:SteamGameId = "4314170"
. (Join-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) "tools\env.ps1")
$dir = $Game
Start-Process "$dir\Jibbers.exe" -ArgumentList "-screen-fullscreen 0 -screen-width 1600 -screen-height 900" -WorkingDirectory $dir
Start-Sleep 25
Add-Type @"
using System; using System.Runtime.InteropServices;
public class FocusWin { [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] public static extern void keybd_event(byte k, byte s, uint f, UIntPtr e); }
"@
$h = (Get-Process Jibbers).MainWindowHandle
[FocusWin]::keybd_event(0x12, 0, 0, [UIntPtr]::Zero); [FocusWin]::SetForegroundWindow($h) | Out-Null; [FocusWin]::keybd_event(0x12, 0, 2, [UIntPtr]::Zero)
"game started, window focused"
