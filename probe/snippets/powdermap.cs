// Where the map has powder: the snow painter's powder amount (dge) at ground level on a 32 m grid around the riders,
// as a character map (# 0.3 and up, + 0.1 and up, . less, space no ground), with the painter's window and the riders
// marked (1-4), and the spawn points nearest to powder with their distance from player 1. Reads only.
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    const float Step = 32, Half = 640;

    public static void Run(StringBuilder o)
    {
        var tp = TerrainPainter._wcx_k__BackingField;
        Type session = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) if (a.GetName().Name == "JibbersSplitscreen") session = a.GetType("JibbersSplitscreen.Session");
        const BindingFlags S = BindingFlags.NonPublic | BindingFlags.Static, I = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var get = session.GetMethod("Get", S);
        var riders = new Vector3?[4];
        RagdollSpawner spawner = null;
        for (int k = 0; k < 4; k++)
        {
            var r = get.Invoke(null, new object[] { k });
            if (r == null) continue;
            var phys = r.GetType().GetField("Phys", I).GetValue(r);
            riders[k] = phys.GetType().GetMethod("RootPosition").Invoke(phys, null) as Vector3?;
            if (k == 0) spawner = r.GetType().GetField("Spawner", I).GetValue(r) as RagdollSpawner;
        }
        var c = riders[0] ?? Vector3.zero;
        float x0 = Mathf.Round((c.x - Half) / Step) * Step, z0 = Mathf.Round((c.z - Half) / Step) * Step;
        int n = (int)(2 * Half / Step);
        var w = tp.wdx; int dim = tp.windowDim;
        o.AppendLine($"grid from ({x0}, {z0}), {Step} m a character, north up; window origin cell {w} ({w.x * 16}, {w.y * 16}) m, {dim} cells; [ ] marks the window's edge");
        int powder = 0, ground = 0;
        for (int j = n - 1; j >= 0; j--)
        {
            var line = new StringBuilder();
            for (int i = 0; i < n; i++)
            {
                float x = x0 + i * Step, z = z0 + j * Step;
                int who = -1;
                for (int k = 0; k < 4; k++) if (riders[k] is Vector3 p && Mathf.Abs(p.x - x) < Step / 2 && Mathf.Abs(p.z - z) < Step / 2) who = k;
                if (who >= 0) { line.Append((char)('1' + who)); continue; }
                int cx = Mathf.FloorToInt(x / 16), cz = Mathf.FloorToInt(z / 16);
                bool edge = (cx == w.x || cx == w.x + dim - 1) && cz >= w.y && cz < w.y + dim;
                float h;
                if (!TerrainPainter.dgc(new Vector3(x, 1000, z), out h)) { line.Append(edge ? '|' : ' '); continue; }
                ground++;
                float pw = TerrainPainter.dge(new Vector3(x, h, z));
                if (pw >= 0.1f) powder++;
                line.Append(pw >= 0.3f ? '#' : pw >= 0.1f ? '+' : edge ? '|' : '.');
            }
            o.AppendLine(line.ToString());
        }
        o.AppendLine($"{powder} of {ground} ground points have powder 0.1 or more");
        if (spawner == null) return;
        var pts = spawner.yqu;
        for (int i = 0; i < pts.Count; i++)
        {
            var sp = pts[i];
            var pos = sp.position;
            float best = 0;
            for (float dx = -48; dx <= 48; dx += 16)
                for (float dz = -48; dz <= 48; dz += 16)
                {
                    float h;
                    if (!TerrainPainter.dgc(new Vector3(pos.x + dx, 1000, pos.z + dz), out h)) continue;
                    best = Mathf.Max(best, TerrainPainter.dge(new Vector3(pos.x + dx, h, pos.z + dz)));
                }
            if (best >= 0.1f) o.AppendLine($"  spawn [{i}] '{sp.name}' at {pos}: powder up to {best:F2} within 48 m, {Vector3.Distance(pos, c):F0} m from player 1");
        }
    }
}
