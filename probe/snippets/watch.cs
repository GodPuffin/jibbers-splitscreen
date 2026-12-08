// Logs every rider's hips position, MuJoCo build count and requester every 5th frame for 20 s.
using System;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        float t0 = Time.realtimeSinceStartup; int f = 0;
        Api.Frame["watch"] = () =>
        {
            if (f++ % 5 != 0) return;
            float el = Time.realtimeSinceStartup - t0;
            var sb = new StringBuilder();
            foreach (var rc in H.All<RagdollController>())
            {
                var hips = rc.transform.Find("QuickRigCharacter_Hips");
                sb.Append($" {rc.transform.name}={hips?.position}");
            }
            var sc = Mujoco.MjScene.Instance;
            Api.Log($"watch t={el:F2} f={Time.frameCount} builds={sc?.FullBuildCount} req={sc?.RecreationRequester}{sb}");
            if (el > 20f) Api.Frame.Remove("watch");
        };
        o.AppendLine("watching 20 s");
    }
}
