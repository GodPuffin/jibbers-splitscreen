// How much each rider's cloth moves relative to its rider, frame by frame, for Seconds: reads every cloth simulation's
// particle positions back from the GPU (ClothManager buffer wse, 12 bytes a particle) and, per frame, the mean
// particle displacement relative to the rider's hips (ClothManager.wrb). Logs (source "clothwatch") a frame where that
// jumps above 3 times the median of the last 60 frames and above 5 mm, with the frame time and the hips' own move, and
// every rider reset (RagdollController.fek) with its frame, so a respawn of one rider can be matched with the other
// rider's cloth. Ends with each cloth's median and largest frame.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SplitProbe;
using UnityEngine;

public static unsafe class Script
{
    const int Seconds = 120;
    static BepInEx.Logging.ManualLogSource log;

    public static void Reset(RagdollController __instance)
    {
        try { log?.LogInfo($"frame {Time.frameCount}: reset of {__instance.transform.parent?.name}/{__instance.name}"); } catch { }
    }

    sealed class Watch
    {
        public string Name;
        public ComputeBuffer Buf;
        public Transform Hips;
        public Il2CppStructArray<Vector3> Now;
        public Vector3[] Rel;
        public Vector3 LastHips;
        public bool Have;
        public readonly Queue<float> Recent = new Queue<float>();
        public readonly List<float> All = new List<float>();
        public float Worst; public int WorstFrame;
    }

    public static void Run(StringBuilder o)
    {
        log = BepInEx.Logging.Logger.CreateLogSource("clothwatch");
        var harmony = new Harmony("probe.clothwatch");
        harmony.UnpatchSelf();
        Api.Frame.Remove("clothwatch");
        var fek = typeof(RagdollController).GetMethod("fek", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        harmony.Patch(fek, prefix: new HarmonyMethod(typeof(Script), nameof(Reset)));

        var watches = new List<Watch>();
        foreach (var cm in H.All<ClothManager>())
        {
            var buf = cm.wse; var hips = cm.wrb;
            if (buf == null || !buf.IsValid() || hips == null) { o.AppendLine($"{cm.name}: no buffer or hips"); continue; }
            watches.Add(new Watch { Name = cm.name, Buf = buf, Hips = hips, Now = new Il2CppStructArray<Vector3>(buf.count), Rel = new Vector3[buf.count] });
            o.AppendLine($"{cm.name}: {buf.count} particles, hips {H.Path(hips)}");
        }
        float end = Time.realtimeSinceStartup + Seconds;
        Api.Frame["clothwatch"] = () =>
        {
            if (Time.realtimeSinceStartup > end)
            {
                Api.Frame.Remove("clothwatch");
                harmony.UnpatchSelf();
                foreach (var w in watches)
                {
                    var sorted = w.All.OrderBy(x => x).ToList();
                    log.LogInfo($"done: {w.Name}: {w.All.Count} frames, median {(sorted.Count > 0 ? sorted[sorted.Count / 2] * 1000 : 0):F1} mm, 99th {(sorted.Count > 0 ? sorted[sorted.Count * 99 / 100] * 1000 : 0):F1} mm, worst {w.Worst * 1000:F1} mm at frame {w.WorstFrame}");
                }
                return;
            }
            foreach (var w in watches)
            {
                if (!w.Buf.IsValid()) continue;
                w.Buf.GetData(new Il2CppSystem.Array(w.Now.Pointer));
                var now = (Vector3*)(w.Now.Pointer + 4 * IntPtr.Size); // after the IL2CPP array header
                var h = w.Hips.position;
                int n = w.Rel.Length;
                double sum = 0;
                for (int i = 0; i < n; i++)
                {
                    var rel = now[i] - h;
                    if (w.Have) sum += (rel - w.Rel[i]).magnitude;
                    w.Rel[i] = rel;
                }
                float hipsMove = w.Have ? (h - w.LastHips).magnitude : 0;
                w.LastHips = h;
                if (!w.Have) { w.Have = true; continue; }
                float m = (float)(sum / n);
                w.All.Add(m);
                if (m > w.Worst) { w.Worst = m; w.WorstFrame = Time.frameCount; }
                if (w.Recent.Count >= 30)
                {
                    var med = w.Recent.OrderBy(x => x).ElementAt(w.Recent.Count / 2);
                    if (m > 3 * med && m > 0.005f)
                        log.LogInfo($"frame {Time.frameCount}: {w.Name} cloth moved {m * 1000:F1} mm relative to the hips (median {med * 1000:F1} mm); hips moved {hipsMove:F2} m; frame {Time.unscaledDeltaTime * 1000:F0} ms");
                }
                w.Recent.Enqueue(m); while (w.Recent.Count > 60) w.Recent.Dequeue();
            }
        };
        o.AppendLine($"watching {watches.Count} cloth simulations for {Seconds} s");
    }
}
