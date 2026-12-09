// Respawns rider K at spawn point Pick (as farspawn does) and then logs, every 0.5 s for 12 s: its speed, distance
// travelled, height of its root above the ground, the powder flag and per-ski powder samples of its friction pass, and
// whether it is inside the snow painter's window (of its own size) and its cell has a tile. For comparing a rider far
// from player 1 with player 1 itself.
using System;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    const int K = 1;
    const int Pick = 16;

    public static void Run(StringBuilder o)
    {
        Type session = null, friction = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "JibbersSplitscreen") { session = a.GetType("JibbersSplitscreen.Session"); friction = a.GetType("JibbersSplitscreen.SharedFriction"); }
        const BindingFlags S = BindingFlags.NonPublic | BindingFlags.Static, I = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var rk = session.GetMethod("Get", S).Invoke(null, new object[] { K });
        var spawner = rk.GetType().GetField("Spawner", I).GetValue(rk) as RagdollSpawner;
        var phys = rk.GetType().GetField("Phys", I).GetValue(rk);
        var r0 = session.GetMethod("Get", S).Invoke(null, new object[] { 0 });
        var phys0 = r0.GetType().GetField("Phys", I).GetValue(r0);
        var rootPos = phys.GetType().GetMethod("RootPosition");
        var chosen = spawner.yqu[Pick];
        var runAs = session.Assembly.GetType("JibbersSplitscreen.InputRouter").GetMethod("RunAs", S, null, new[] { typeof(int), typeof(Action) }, null);
        Action select = () => spawner.ftc(chosen.name);
        runAs.Invoke(null, new object[] { K, select });
        session.GetMethod("Respawn", S).Invoke(null, new object[] { K });
        o.AppendLine($"respawned player {K + 1} at [{Pick}] '{chosen.name}' {chosen.position}; log follows in the BepInEx log (slide)");
        var log = BepInEx.Logging.Logger.CreateLogSource("slide");
        var flags = (byte[])friction.GetField("powderFlag", S).GetValue(null);
        var powderOf = (object[])friction.GetField("powderOf", S).GetValue(null);
        var tp = TerrainPainter._wcx_k__BackingField;
        float start = Time.realtimeSinceStartup, next = start + 0.5f;
        Vector3? last = null; float travelled = 0;
        Api.Frame["slide"] = () =>
        {
            float t = Time.realtimeSinceStartup;
            if (t < next) return;
            next += 0.5f;
            var p = rootPos.Invoke(phys, null) as Vector3?;
            if (p == null) return;
            var pos = p.Value;
            float step = last.HasValue ? Vector3.Distance(last.Value, pos) : 0;
            travelled += step;
            last = pos;
            float ground = 0;
            TerrainPainter.dgc(new Vector3(pos.x, pos.y + 50, pos.z), out ground);
            string samples = "none";
            try
            {
                var arr = powderOf[K];
                if (arr != null)
                {
                    int len = (int)arr.GetType().GetProperty("Length").GetValue(arr);
                    var item = arr.GetType().GetProperty("Item");
                    var sb = new StringBuilder();
                    for (int i = 0; i < len; i++)
                    {
                        var e = item.GetValue(arr, new object[] { i });
                        var mid = e.GetType().GetProperty("mid", BindingFlags.Instance | BindingFlags.Public);
                        var when = e.GetType().GetProperty("sampleTime", BindingFlags.Instance | BindingFlags.Public);
                        sb.Append($"{(mid != null ? mid.GetValue(e) : "?")}@{(when != null ? when.GetValue(e) : "?")} ");
                    }
                    samples = len + ": " + sb;
                }
            }
            catch (Exception ex) { samples = "error " + ex.GetType().Name; }
            int cx = Mathf.FloorToInt(pos.x / 16), cz = Mathf.FloorToInt(pos.z / 16);
            var w = tp.wdx;
            int dim = tp.windowDim;
            bool inWindow = cx >= w.x && cx < w.x + dim && cz >= w.y && cz < w.y + dim;
            bool tile = false;
            try { tile = tp.wdr.ContainsKey(new Vector2Int(cx, cz)); } catch { }
            var p0 = (rootPos.Invoke(phys0, null) as Vector3?) ?? Vector3.zero;
            int c0x = Mathf.FloorToInt(p0.x / 16), c0z = Mathf.FloorToInt(p0.z / 16);
            bool p1In = c0x >= w.x && c0x < w.x + dim && c0z >= w.y && c0z < w.y + dim;
            float apart = Vector2.Distance(new Vector2(p0.x, p0.z), new Vector2(pos.x, pos.z));
            log.LogInfo($"p{K + 1} t {t - start:F1}: speed {step / 0.5f * 3.6f:F0} km/h, {travelled:F0} m, root {pos.y - ground:F2} m above ground, map powder {TerrainPainter.dge(new Vector3(pos.x, ground, pos.z)):F2}, flag {flags[K]}, sample {samples}, {(inWindow ? "inside" : "outside")} the painter window (origin {w}, {dim} cells), tile {tile}; player 1 {(p1In ? "inside" : "outside")}, {apart:F0} m apart");
            if (t - start > 12) Api.Frame.Remove("slide");
        };
    }
}
