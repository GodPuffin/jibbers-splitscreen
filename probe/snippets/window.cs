// The snow painter's sizes and where it lives: its object and scene, tile resolution, tile pool, window size (cells of
// 16 m; the painter's wde, 32, isn't the cell size), the window map's length, how many window cells have a tile, how
// many tiles the pool has and how many are mapped to cells, the window origin, and each rider's cell and whether it is
// in the window. Reads only.
using System;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    const float Cell = 16;

    public static void Run(StringBuilder o)
    {
        var tp = TerrainPainter._wcx_k__BackingField;
        if (tp == null) { o.AppendLine("no painter"); return; }
        o.AppendLine($"painter {H.Path(tp.transform)} in scene '{tp.gameObject.scene.name}', created {tp.wdc}");
        int resident = 0;
        var map = tp.wdo;
        if (map != null) for (int i = 0; i < map.Length; i++) if (map[i] >= 0) resident++;
        o.AppendLine($"tile resolution {tp.tileResolution}, pool {tp.tilePoolSize}, window {tp.windowDim} cells of {Cell} m (wde {tp.wde}); map {(map == null ? -1 : map.Length)} cells, {resident} with a tile");
        o.AppendLine($"pool array {(tp.wdq == null ? -1 : tp.wdq.Length)}, cells with tiles {(tp.wdr == null ? -1 : tp.wdr.Count)}, free list {(tp.wdw == null ? -1 : tp.wdw.Count)}, origin {tp.wdx}, atlas {(tp.wdl == null ? "none" : tp.wdl.width + "x" + tp.wdl.height + "x" + tp.wdl.volumeDepth + " " + tp.wdl.graphicsFormat)}, map texture {(tp.wdn == null ? "none" : tp.wdn.width + "x" + tp.wdn.height)}");
        Type session = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) if (a.GetName().Name == "JibbersSplitscreen") session = a.GetType("JibbersSplitscreen.Session");
        if (session == null) return;
        var get = session.GetMethod("Get", BindingFlags.NonPublic | BindingFlags.Static);
        var riderType = session.GetNestedType("Rider", BindingFlags.NonPublic);
        var phys = riderType.GetField("Phys", BindingFlags.NonPublic | BindingFlags.Instance);
        for (int k = 0; k < 4; k++)
        {
            var r = get.Invoke(null, new object[] { k });
            var p = r == null ? null : phys.FieldType.GetMethod("RootPosition").Invoke(phys.GetValue(r), null) as Vector3?;
            if (p == null) continue;
            int cx = Mathf.FloorToInt(p.Value.x / Cell), cz = Mathf.FloorToInt(p.Value.z / Cell);
            bool inside = cx >= tp.wdx.x && cx < tp.wdx.x + tp.windowDim && cz >= tp.wdx.y && cz < tp.wdx.y + tp.windowDim;
            bool tile = false;
            try { tile = TerrainPainter.dgl(p.Value, out var t); } catch { }
            o.AppendLine($"player {k + 1} at {p.Value} cell {cx},{cz}: in window {inside}, has a tile {tile}");
        }
    }
}
