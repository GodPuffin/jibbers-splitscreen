// Each rider's per-ski snow samples (CustomContactFriction's PowderThickness array, kept per rider by the mod in
// SharedFriction.powderOf): every field of each element, plus the riders' distance to the painter's window centre.
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        Type friction = null, session = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "JibbersSplitscreen") { friction = a.GetType("JibbersSplitscreen.SharedFriction"); session = a.GetType("JibbersSplitscreen.Session"); }
        const BindingFlags S = BindingFlags.NonPublic | BindingFlags.Static;
        var of = (object[])friction.GetField("powderOf", S).GetValue(null);
        var tp = TerrainPainter._wcx_k__BackingField;
        int dim = tp.windowDim;
        var w = tp.wdx;
        o.AppendLine($"painter window origin {w}, {dim}x{dim} tiles of {tp.wde} m");
        for (int k = 0; k < of.Length; k++)
        {
            var arr = of[k];
            if (arr == null) continue;
            var len = (int)arr.GetType().GetProperty("Length").GetValue(arr);
            var item = arr.GetType().GetProperty("Item");
            o.AppendLine($"player {k + 1}: {len} samples");
            for (int i = 0; i < len; i++)
            {
                var e = item.GetValue(arr, new object[] { i });
                var fields = e.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                var props = e.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);
                string s = string.Join(", ", fields.Select(f => $"{f.Name}={f.GetValue(e)}").Concat(props.Where(p => p.GetIndexParameters().Length == 0).Select(p => { try { return $"{p.Name}={p.GetValue(e)}"; } catch { return p.Name + "=?"; } })));
                o.AppendLine($"  [{i}] {s}");
            }
        }
    }
}
