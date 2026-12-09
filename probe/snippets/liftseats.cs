// Lift seats: PooledGrabTarget's static pools (shadows per kind of carrier, and active rigs), which carrier each shadow is
// on, and how far that carrier is from each rider. Lifts.cs shares the shadows between riders; this shows whether each
// rider has seats near them. Also each lift line's pause distance (vjq) and whether it's paused for a far camera. Reads only.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    const BindingFlags F = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    public static void Run(StringBuilder o)
    {
        var riders = H.All<RagdollController>();
        o.AppendLine($"{riders.Length} riders: " + string.Join(", ", Array.ConvertAll(riders, r => $"{r.transform.name} at {r.transform.position}")));

        foreach (var p in typeof(PooledGrabTarget).GetProperties(F))
        {
            if (!p.GetMethod.IsStatic) continue;
            object v; try { v = p.GetValue(null); } catch { continue; }
            if (v == null) continue;
            var count = v.GetType().GetProperty("Count");
            if (count == null) continue;
            int n = (int)count.GetValue(v);
            o.AppendLine($"static {p.Name} ({v.GetType().Name}): {n}");
            var item = v.GetType().GetProperty("Item");
            if (item == null || item.GetIndexParameters().Length != 1 || item.GetIndexParameters()[0].ParameterType != typeof(int)) continue;
            for (int i = 0; i < n && i < 40; i++)
            {
                var e = item.GetValue(v, new object[] { i });
                if (e == null) { o.AppendLine("  null"); continue; }
                var parts = new List<string>();
                foreach (var q in e.GetType().GetProperties(F))
                {
                    if (q.GetMethod.IsStatic || q.GetIndexParameters().Length > 0) continue;
                    object w; try { w = q.GetValue(e); } catch { continue; }
                    if (w is PooledGrabTarget carrier && H.Alive(carrier))
                    {
                        var at = carrier.transform.position;
                        var d = Array.ConvertAll(riders, r => (r.transform.position - at).magnitude.ToString("0"));
                        parts.Add($"{q.Name}=carrier {H.Path(carrier.transform)} (m to riders: {string.Join("/", d)})");
                    }
                    else if (w is GameObject go) parts.Add($"{q.Name}={go.name} active={go.activeSelf}");
                    else if (w is int || w is bool || w is float) parts.Add($"{q.Name}={w}");
                }
                o.AppendLine("  " + string.Join(", ", parts));
            }
        }

        foreach (var line in H.All<LiftLine>())
        {
            object distance = null;
            try { distance = typeof(LiftLine).GetProperty("vjq", F)?.GetValue(line); } catch { }
            var cam = Camera.main;
            float far = cam == null ? -1 : (cam.transform.position - line.transform.position).magnitude;
            o.AppendLine($"LiftLine {H.Path(line.transform)}: pause distance {distance}, player 1's camera {far:0} m from its root");
        }
    }
}
