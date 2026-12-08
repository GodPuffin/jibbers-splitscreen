// Step 2: what player 2's cloth copy (Api.Store["cloth2"]) bound to after its Start, the singleton, and (when
// Api.Store["cloth2.dress"] is a bool) the outfit applied with doh(player 1's outfit, that bool).
using System;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static void State(StringBuilder o, string who, ClothManager c)
    {
        o.AppendLine($"{who}: rider={(c.wqz == null ? "null" : c.wqz.name)} hips={H.Fmt(c.wrb)} gear={H.Fmt(c.wrc)} body={H.Fmt(c.wrd)} renderer={H.Fmt(c.wts)} state={c.wqb} outfit={(c.wqo == null ? "null" : "set")} mesh={(c.wtr == null || c.wtr.sharedMesh == null ? "null" : c.wtr.sharedMesh.name + "#" + c.wtr.sharedMesh.GetInstanceID() + " v=" + c.wtr.sharedMesh.vertexCount)} mats={(c.wts == null ? "" : string.Join(",", System.Linq.Enumerable.Select(c.wts.sharedMaterials, m => m == null ? "null" : m.name + "#" + m.GetInstanceID())))} hides={c.wrd?.xzu?.Count} bounds={(c.wts == null ? "" : c.wts.bounds.ToString())}");
    }

    public static void Run(StringBuilder o)
    {
        if (!Api.Store.TryGetValue("cloth2", out var v)) { o.AppendLine("no copy"); return; }
        var cm2 = (ClothManager)v;
        ClothManager cm1 = null;
        foreach (var x in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<ClothManager>(), true))
        {
            var c = x.Cast<ClothManager>();
            if (c.Pointer != cm2.Pointer) cm1 = c;
        }
        o.AppendLine($"singleton: {H.Fmt(ClothManager.wmy)}");
        if (ClothManager.wmy != null && ClothManager.wmy.Pointer == cm2.Pointer) { ClothManager.wmy = cm1; o.AppendLine("gave the singleton back to player 1's cloth"); }
        State(o, "p1 cloth", cm1);
        State(o, "p2 cloth", cm2);
        if (Api.Store.TryGetValue("cloth2.dress", out var d))
        {
            Api.Store.Remove("cloth2.dress");
            try { cm2.doh(cm1.wqo, (bool)d); o.AppendLine($"doh(outfit, {d}) ok"); }
            catch (Exception e) { o.AppendLine("doh threw " + (e.InnerException ?? e).Message); }
            State(o, "p2 cloth after", cm2);
        }
    }
}
