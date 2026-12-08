// Sets the game window to 1920x1200, windowed, so the whole view fits above the taskbar.
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        o.AppendLine($"before: {Screen.width}x{Screen.height} mode={Screen.fullScreenMode}");
        Screen.SetResolution(1920, 1200, FullScreenMode.Windowed);
        o.AppendLine("asked for 1920x1200 windowed");
    }
}
