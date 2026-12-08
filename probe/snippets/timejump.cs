// Sets MuJoCo's clock (mjData.time) back to 0 once, 15 s after it runs, without any reset: what a respawn's
// mj_resetData does to the clock. Logs (source "timejump") the time before and the frame.
using System;
using System.Text;
using SplitProbe;
using UnityEngine;

public static unsafe class Script
{
    public static void Run(StringBuilder o)
    {
        var log = BepInEx.Logging.Logger.CreateLogSource("timejump");
        float at = Time.realtimeSinceStartup + 15;
        Api.Frame["timejump"] = () =>
        {
            if (Time.realtimeSinceStartup < at) return;
            Api.Frame.Remove("timejump");
            var d = Mujoco.MjScene.Instance.Data;
            double before = d->time;
            d->time = 0;
            log.LogInfo($"frame {Time.frameCount}: MuJoCo clock {before:F3} -> 0");
        };
        o.AppendLine("clock goes back to 0 in 15 s");
    }
}
