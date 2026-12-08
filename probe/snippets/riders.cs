// Each splitscreen rider's hips: position, how upright (hips up . world up), and speed since the last run of this probe;
// plus the per-rider friction state (powder flags, cross-write count).
using System;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        Type session = null, friction = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "JibbersSplitscreen") { session = a.GetType("JibbersSplitscreen.Session"); friction = a.GetType("JibbersSplitscreen.SharedFriction"); }
        const BindingFlags S = BindingFlags.NonPublic | BindingFlags.Static;
        var get = session.GetMethod("Get", S);
        float now = Time.realtimeSinceStartup;
        for (int k = 0; k < 4; k++)
        {
            var r = get.Invoke(null, new object[] { k });
            if (r == null) continue;
            var rag = r.GetType().GetProperty("Ragdoll", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(r)
                ?? r.GetType().GetField("Ragdoll", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(r);
            var rc = rag as RagdollController;
            if (rc == null) { o.AppendLine($"player {k + 1}: no ragdoll"); continue; }
            var hips = rc.transform.Find("QuickRigCharacter_Hips") ?? rc.transform;
            var p = hips.position;
            float up = Vector3.Dot(hips.up, Vector3.up);
            string key = "riders.probe." + k;
            string speed = "";
            if (AppDomain.CurrentDomain.GetData(key) is float[] prev)
            {
                float dt = now - prev[3];
                var d = new Vector3(p.x - prev[0], p.y - prev[1], p.z - prev[2]);
                speed = $" moved {d.magnitude:F1} m in {dt:F1} s ({d.magnitude / Math.Max(dt, 0.01f) * 3.6f:F1} km/h avg)";
            }
            AppDomain.CurrentDomain.SetData(key, new[] { p.x, p.y, p.z, now });
            o.AppendLine($"player {k + 1}: hips {p} up {up:F2}{speed}");
        }
        if (friction != null)
        {
            var flags = (byte[])friction.GetField("powderFlag", S).GetValue(null);
            var has = (bool[])friction.GetField("hasPowderFlag", S).GetValue(null);
            o.AppendLine($"powder flags: {flags[0]}/{has[0]} {flags[1]}/{has[1]}; cross writes {friction.GetField("crossWrites", S).GetValue(null)}; broken {friction.GetField("broken", S).GetValue(null)}; wipes {session.GetField("wipes", S).GetValue(null)}");
        }
    }
}
