// Player 1's cloth simulation after player 2 left: its mesh, materials, renderer, outfit and the singleton; with
// Api.Store["cloth1.redress"] set, puts player 1's outfit on again with doh(outfit, false).
using System;
using System.Linq;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static string N(UnityEngine.Object u) => u == null ? "null" : (H.Alive(u) ? u.name + "#" + u.GetInstanceID() : "DESTROYED");

    static void State(StringBuilder o, string when, ClothManager c)
    {
        var mesh = c.wtr == null ? null : c.wtr.sharedMesh;
        o.AppendLine($"{when}: {H.Path(c.transform)} rider={(c.wqz == null ? "null" : c.wqz.name)} filter={N(c.wtr)} mesh={N(mesh)}{(mesh != null && H.Alive(mesh) ? " v=" + mesh.vertexCount : "")} renderer en={c.wts?.enabled} mats={(c.wts == null ? "" : string.Join(",", c.wts.sharedMaterials.Select(m => N(m))))} wtt={N(c.wtt)} outfit={(c.wqo == null ? "null" : "set")} state={c.wqb} hides={c.wrd?.xzu?.Count} wqs={(c.wqs == null ? "null" : "set")} wqc={c.wqc?.Count}");
    }

    public static void Run(StringBuilder o)
    {
        foreach (var x in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<ClothManager>(), true))
        {
            var c = x.Cast<ClothManager>();
            State(o, "now", c);
            if (Api.Store.ContainsKey("cloth1.redress"))
            {
                Api.Store.Remove("cloth1.redress");
                try { c.doh(c.wqo, true); o.AppendLine("doh(outfit, true) ok"); } catch (Exception e) { o.AppendLine("doh threw " + (e.InnerException ?? e).Message); }
                State(o, "after", c);
            }
        }
        o.AppendLine($"singleton: {H.Fmt(ClothManager.wmy)}");
        o.AppendLine($"pattern cache: {ClothManager.wnn?.Count}");
    }
}
