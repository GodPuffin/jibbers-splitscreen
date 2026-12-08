# Brings the Jibbers window to the front (Alt tap lets SetForegroundWindow take focus from another app).
Add-Type @"
using System; using System.Runtime.InteropServices;
public class FocusWin { [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] public static extern void keybd_event(byte k, byte s, uint f, UIntPtr e); }
"@
$h = (Get-Process Jibbers -ErrorAction Stop).MainWindowHandle
[FocusWin]::keybd_event(0x12, 0, 0, [UIntPtr]::Zero); [FocusWin]::SetForegroundWindow($h) | Out-Null; [FocusWin]::keybd_event(0x12, 0, 2, [UIntPtr]::Zero)
"game focused"
