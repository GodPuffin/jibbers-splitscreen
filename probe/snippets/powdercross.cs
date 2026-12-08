// Powder on a cross through the snow painter's focus, every 32 m out to 480 m each way: where the snow data ends.
using System;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        var tp = TerrainPainter._wcx_k__BackingField;
        var f = tp.wec;
        o.AppendLine($"focus {f}, window origin {tp.wdx}, tile {tp.wde} m");
        foreach (var axis in new[] { new Vector2(1, 0), new Vector2(0, 1) })
        {
            var sb = new StringBuilder(axis.x > 0 ? "along x: " : "along z: ");
            for (int s = -15; s <= 15; s++)
            {
                var q = f + axis * (s * 32f);
                var p = new Vector3(q.x, 0, q.y);
                float h = 0;
                bool got = TerrainPainter.dgc(new Vector3(q.x, 1000, q.y), out h);
                float pw = TerrainPainter.dge(new Vector3(q.x, h, q.y));
                sb.Append($"{s * 32}:{pw:F2}{(got ? "" : "?")} ");
            }
            o.AppendLine(sb.ToString());
        }
    }
}
