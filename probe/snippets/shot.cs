// Saves a screenshot of the game window (written at the end of the frame) to the session scratchpad.
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static readonly string Path = System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "probe", "out", "shot.png");

    public static void Run(StringBuilder o)
    {
        ScreenCapture.CaptureScreenshot(Path);
        o.AppendLine("screenshot requested: " + Path);
    }
}
