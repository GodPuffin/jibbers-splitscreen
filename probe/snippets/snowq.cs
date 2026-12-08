// Snow at each rider: calls the snow painter's static queries (dgc, dge, dga, dgd, dgg, dgl) at each rider's root and
// prints the painter's window origin (wdx) and focus (wec), which camera it follows (wet), and how many tiles are in.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        var tp = TerrainPainter._wcx_k__BackingField;
        if (tp == null) { o.AppendLine("no painter"); return; }
        int resident = 0;
        var map = tp.wdo;
        for (int i = 0; i < map.Length; i++) if (map[i] >= 0) resident++;
        o.AppendLine($"window origin {tp.wdx}, focus {tp.wec}, follows {(tp.wet != null ? tp.wet.name + " at " + tp.wet.transform.position : "null")}, {resident} of {map.Length} window cells have a tile; tile {tp.wde} m");
        Type session = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) if (a.GetName().Name == "JibbersSplitscreen") session = a.GetType("JibbersSplitscreen.Session");
        var get = session.GetMethod("Get", BindingFlags.NonPublic | BindingFlags.Static);
        var riderType = session.GetNestedType("Rider", BindingFlags.NonPublic);
        var phys = riderType.GetField("Phys", BindingFlags.NonPublic | BindingFlags.Instance);
        for (int k = 0; k < 4; k++)
        {
            var r = get.Invoke(null, new object[] { k });
            var p = r == null ? null : phys.FieldType.GetMethod("RootPosition").Invoke(phys.GetValue(r), null) as Vector3?;
            if (p == null) continue;
            var pos = p.Value;
            float depth = -1;
            bool got = false;
            try { got = TerrainPainter.dgc(pos, out depth); } catch (Exception e) { o.AppendLine("dgc: " + e.Message); }
            string s = "";
            try { s = TerrainPainter.dgg(pos, false); } catch (Exception e) { s = "dgg: " + e.Message; }
            float e1 = float.NaN, a1 = float.NaN;
            try { e1 = TerrainPainter.dge(pos); } catch { }
            try { a1 = TerrainPainter.dga(pos, 0.5f); } catch { }
            Vector3 d1 = Vector3.zero;
            try { d1 = TerrainPainter.dgd(pos); } catch { }
            bool tile = false;
            try { tile = TerrainPainter.dgl(pos, out var t); } catch { }
            int cx = Mathf.FloorToInt(pos.x / tp.wde), cz = Mathf.FloorToInt(pos.z / tp.wde);
            o.AppendLine($"player {k + 1} at {pos} (tile {cx},{cz}): dgc {got} {depth:F3}, dge {e1:F3}, dga {a1:F3}, dgd {d1}, dgl {tile}; dgg '{s}'");
        }
    }
}
