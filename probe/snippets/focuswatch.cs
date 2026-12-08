// Watches the snow painter's focus (wec) and window origin (wdx) every frame for 2 s, and logs each change with the
// frame number, so a focus that flips between riders (and a window that recentres) shows. Result in the BepInEx log.
using System;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        var tp = TerrainPainter._wcx_k__BackingField;
        var log = BepInEx.Logging.Logger.CreateLogSource("focuswatch");
        Vector2 lastFocus = tp.wec;
        Vector2Int lastWin = tp.wdx;
        int focusChanges = 0, winChanges = 0, frames = 0;
        var sb = new StringBuilder();
        float until = Time.realtimeSinceStartup + 2;
        Api.Frame["focuswatch"] = () =>
        {
            frames++;
            var f = tp.wec; var w = tp.wdx;
            if ((f - lastFocus).magnitude > 5) { focusChanges++; if (focusChanges <= 12) sb.Append($" f{frames}:{f}"); }
            if (w != lastWin) { winChanges++; if (winChanges <= 12) sb.Append($" w{frames}:{w}"); }
            lastFocus = f; lastWin = w;
            if (Time.realtimeSinceStartup < until) return;
            Api.Frame.Remove("focuswatch");
            log.LogInfo($"{frames} frames: focus jumped {focusChanges} times, window moved {winChanges} times;{sb}");
        };
        o.AppendLine($"focus {tp.wec}, window {tp.wdx}; watching 2 s, result in the BepInEx log");
    }
}
