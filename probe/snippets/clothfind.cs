// Finds what draws player 1's jacket and trousers: outfit items, the body component's hide list and renderer lists,
// the Body renderer, and every renderer in the scene within 2 m of either rider's hips.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static string PathOf(Transform t) { var s = t.name; for (var p = t.parent; p != null; p = p.parent) s = p.name + "/" + s; return s; }
    static string N(UnityEngine.Object u) => u == null ? "null" : u.name + "#" + u.GetInstanceID();
    static string Mats(Renderer r) => string.Join(",", r.sharedMaterials.Select(m => m == null ? "null" : m.name));

    static string MeshOf(Renderer r)
    {
        var s = r.TryCast<SkinnedMeshRenderer>();
        if (s != null) return s.sharedMesh == null ? "null" : $"{N(s.sharedMesh)} v={s.sharedMesh.vertexCount} sub={s.sharedMesh.subMeshCount}";
        var f = r.GetComponent<MeshFilter>();
        return f == null || f.sharedMesh == null ? "-" : $"{N(f.sharedMesh)} v={f.sharedMesh.vertexCount}";
    }

    public static void Run(StringBuilder o)
    {
        RagdollController r1 = null, r2 = null;
        foreach (var x in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<RagdollController>(), true))
        {
            var r = x.Cast<RagdollController>();
            if (r.name.EndsWith("(P2)")) r2 = r; else r1 = r;
        }
        foreach (var (who, r) in new[] { ("p1", r1), ("p2", r2) })
        {
            if (r == null) continue;
            var g = r.GetComponent<GearSpawner>();
            var b = g.xex;
            o.AppendLine($"=== {who}");
            foreach (var hw in g.xfe) o.AppendLine($"  item slot={hw.xhy} name={hw.xhz} color={hw.xia} {hw.xib:0.###} {hw.xic:0.###} setup={(hw.xid == null ? "null" : hw.xid.name)}");
            foreach (var e in g.xev) o.AppendLine($"  instance {e.Item1} prefab={N(e.Item2)} mat={N(e.Item3)} obj={(e.Item4 == null ? "null" : PathOf(e.Item4.transform))}");
            foreach (var e in g.xfd) o.AppendLine($"  xfd {e.Item1} {e.Item2} {(e.Item3 == null ? "null" : PathOf(e.Item3))} {N(e.Item4)} {N(e.Item5)}");
            foreach (var h in b.xzu) o.AppendLine($"  hide owner={(h.Item1 == null ? "null" : h.Item1.GetIl2CppType().Name + ":" + h.Item1.ToString())} part={h.Item2}");
            var smr = b.yav;
            o.AppendLine($"  Body SMR en={smr.enabled} act={smr.gameObject.activeInHierarchy} mesh={MeshOf(smr)} mats={Mats(smr)} bones={smr.bones.Length}");
            o.AppendLine($"  ix.yax mesh={(b.yax == null ? "null" : N(b.yax) + " v=" + b.yax.vertexCount + " sub=" + b.yax.subMeshCount + " bounds=" + b.yax.bounds)}");
            foreach (var e in b.ybq) o.AppendLine($"  ybq {(e.Item1 == null ? "null" : e.Item1.name)} en={e.Item1?.enabled} -> {N(e.Item2)}");
            foreach (var e in b.ybo) o.AppendLine($"  ybo {(e.Item1 == null ? "null" : e.Item1.name)} {e.Item2} {e.Item3}");
            foreach (var x in b.ybp) o.AppendLine($"  ybp {(x == null ? "null" : PathOf(x.transform))} en={x?.enabled}");
            o.AppendLine($"  xzt={(b.xzt == null ? "null" : "set")} xzs={(b.xzs == null ? "null" : "set")}");
        }
        o.AppendLine($"static ix.xzi shells={ix.xzi?.Count} xzh colliders={ix.xzh?.Count} xzq mesh={N(ix.xzq)}");
        o.AppendLine("=== renderers near the hips");
        var hips = new[] { r1, r2 }.Where(r => r != null).Select(r => r.transform.Find("QuickRigCharacter_Hips").position).ToArray();
        foreach (var x in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<Renderer>(), false))
        {
            var r = x.Cast<Renderer>();
            if (!r.enabled) continue;
            var c = r.bounds.center;
            int near = -1;
            for (int i = 0; i < hips.Length; i++) if ((c - hips[i]).magnitude < 2f) near = i;
            if (near < 0) continue;
            o.AppendLine($"  near p{near + 1}: {r.GetIl2CppType().Name} {PathOf(r.transform)} mesh={MeshOf(r)} mats={Mats(r)} layer={r.gameObject.layer}");
        }
    }
}
