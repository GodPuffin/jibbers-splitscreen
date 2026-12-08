// Powder along the line from player 1 to player 2, every 10 m: the snow painter's dge (powder) and dgc (snow height)
// at each point, at ground level, so a drop with distance from player 1 shows whether the snow data only covers a window.
using System;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        Type session = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) if (a.GetName().Name == "JibbersSplitscreen") session = a.GetType("JibbersSplitscreen.Session");
        var get = session.GetMethod("Get", BindingFlags.NonPublic | BindingFlags.Static);
        var phys = session.GetNestedType("Rider", BindingFlags.NonPublic).GetField("Phys", BindingFlags.NonPublic | BindingFlags.Instance);
        Vector3 Pos(int k) => (Vector3)phys.FieldType.GetMethod("RootPosition").Invoke(phys.GetValue(get.Invoke(null, new object[] { k })), null);
        var a0 = Pos(0); var b0 = Pos(1);
        float len = Vector3.Distance(a0, b0);
        var tp = TerrainPainter._wcx_k__BackingField;
        o.AppendLine($"player 1 {a0}, player 2 {b0}, {len:F0} m apart; painter focus {tp.wec}, window origin {tp.wdx}");
        var line = new StringBuilder();
        for (float d = 0; d <= len + 0.1f; d += 10)
        {
            var p = Vector3.Lerp(a0, b0, len > 0 ? d / len : 0);
            float h = 0;
            bool got = TerrainPainter.dgc(p, out h);
            float pw = TerrainPainter.dge(new Vector3(p.x, h, p.z));
            line.Append($"{d:F0}m:{pw:F2}{(got ? "" : "?")} ");
        }
        o.AppendLine("powder (dge) along the line: " + line);
    }
}
