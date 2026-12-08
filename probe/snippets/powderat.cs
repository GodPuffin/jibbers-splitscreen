// Powder (dge) and powder samples at fixed spots that read 0.40 when the painter's window was around them (player 1's
// first resting place and points on the line to player 2's first spot), to see if the value depends on the window.
using System;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        var tp = TerrainPainter._wcx_k__BackingField;
        o.AppendLine($"window origin {tp.wdx}, camera {tp.wet.transform.position}");
        var spots = new[] { new Vector2(67.9f, 179.5f), new Vector2(30f, 140f), new Vector2(0f, 110f), new Vector2(-331f, -318f), new Vector2(-300f, -300f), new Vector2(-250f, -250f), new Vector2(-213f, -78f), new Vector2(-150f, -150f) };
        foreach (var s in spots)
        {
            float h = 0;
            bool got = TerrainPainter.dgc(new Vector3(s.x, 1000, s.y), out h);
            float pw = TerrainPainter.dge(new Vector3(s.x, h, s.y));
            o.AppendLine($"  ({s.x:F0}, {s.y:F0}): ground {(got ? h.ToString("F1") : "?")}, powder {pw:F2}, cell ({Mathf.FloorToInt(s.x / 16)}, {Mathf.FloorToInt(s.y / 16)})");
        }
    }
}
