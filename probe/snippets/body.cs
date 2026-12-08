// Applies player 1's body data to player 2's rider through a BaseRagdollController body method (name and bool from
// the store: Api.Store["body.method"], ["body.flag"]), and reports the body fields and both BodyMain materials.
using System;
using System.Reflection;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static string P(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase b) => b == null || b.Pointer == IntPtr.Zero ? "null" : b.Pointer.ToString();

    static void State(StringBuilder o, string when, RagdollController r1, RagdollController r2)
    {
        foreach (var (n, r) in new[] { ("p1", r1), ("p2", r2) })
        {
            var g = r.GetComponent(Il2CppType.Of<GearSpawner>()).Cast<GearSpawner>();
            var body = r.transform.Find("Body/CharacterCreator(Clone)/Jibbers_Character_01/BodyMain")?.GetComponent<SkinnedMeshRenderer>();
            var m = body?.sharedMaterial;
            o.AppendLine($"{when} {n}: xyi={P(r.xyi)} xyb={P(r.xyb)} gear.xff={g.xff} gear.xfg={P(g.xfg)} gear.blcs={(g.blcs == null ? "null" : g.blcs.name + "#" + g.blcs.GetInstanceID())} BodyMain mat={(m == null ? "null" : m.name + "#" + m.GetInstanceID() + " tex=" + (m.mainTexture == null ? "null" : m.mainTexture.name))}");
        }
    }

    public static void Run(StringBuilder o)
    {
        RagdollController r1 = null, r2 = null;
        foreach (var x in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<RagdollController>(), true))
        {
            var r = x.Cast<RagdollController>();
            if (r.name.EndsWith("(P2)")) r2 = r; else r1 = r;
        }
        State(o, "before", r1, r2);
        var name = Api.Store.TryGetValue("body.method", out var n) ? (string)n : "ewa";
        var m = typeof(BaseRagdollController).GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        var args = m.GetParameters().Length == 2 ? new object[] { r1.xyi, Api.Store.TryGetValue("body.flag", out var f) && (bool)f } : new object[] { r1.xyi };
        try { var ret = m.Invoke(r2, args); o.AppendLine($"{m} ok{(ret == null ? "" : " -> " + ret)}"); }
        catch (Exception e) { o.AppendLine($"{name} threw " + (e.InnerException ?? e).Message); }
        State(o, "after", r1, r2);
    }
}
