// Where player 1's jacket and trousers come from: both riders' body component (ix) fields side by side, the BodyMain
// renderer's meshes, materials and per-renderer properties (MaterialPropertyBlock), and player 1's outfit items.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppInterop.Common;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SplitProbe;
using UnityEngine;
using UnityEngine.Rendering;

public static class Script
{
    static string Rel(Transform t) { var s = t.name; for (var p = t.parent; p != null && p.GetComponent<RagdollController>() == null; p = p.parent) s = p.name + "/" + s; return s; }

    static string One(object v)
    {
        if (v == null) return "null";
        if (v is UnityEngine.Object u)
        {
            if (u.Pointer == IntPtr.Zero) return "null";
            if (!u) return "DEAD";
            var c = u.TryCast<Component>();
            if (c != null) return $"{u.GetIl2CppType().Name}@{Rel(c.transform)}";
            return $"{u.GetIl2CppType().Name}:{u.name}#{u.GetInstanceID()}";
        }
        if (v is Il2CppObjectBase b && b.Pointer == IntPtr.Zero) return "null";
        return v.ToString();
    }

    static string Show(object v)
    {
        if (v is Il2CppObjectBase b && b.Pointer != IntPtr.Zero && !(v is UnityEngine.Object))
        {
            var t = v.GetType();
            var count = t.GetProperty("Count") ?? t.GetProperty("Length");
            var item = t.GetProperty("Item");
            if (count != null && item != null)
            {
                try
                {
                    int n = Convert.ToInt32(count.GetValue(v));
                    var parts = new List<string>();
                    for (int i = 0; i < Math.Min(n, 24); i++) parts.Add(One(item.GetValue(v, new object[] { i })));
                    return $"[{n}] " + string.Join(", ", parts) + (n > 24 ? ", ..." : "");
                }
                catch (Exception e) { return $"{t.Name}[?] {e.GetType().Name}"; }
            }
            if (count != null) { try { return $"{t.Name}[{count.GetValue(v)}]"; } catch { } }
            return t.Name + "@" + b.Pointer;
        }
        return One(v);
    }

    static void Side(StringBuilder o, Type type, object a, object b)
    {
        foreach (var p in type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        {
            if (p.GetMethod == null || p.GetIndexParameters().Length > 0) continue;
            FieldInfo native = null;
            try { native = Il2CppInteropUtils.GetIl2CppFieldInfoPointerFieldForGeneratedFieldAccessor(p.GetMethod); } catch { }
            if (native == null) continue;
            string x, y;
            try { x = Show(p.GetValue(a)); } catch (Exception e) { x = "!" + e.GetType().Name; }
            try { y = Show(p.GetValue(b)); } catch (Exception e) { y = "!" + e.GetType().Name; }
            x = x.Replace("(P2)", "").Replace("(Clone)", ""); y = y.Replace("(P2)", "").Replace("(Clone)", "");
            o.AppendLine(x == y ? $"  =  {p.PropertyType.Name} {p.Name}: {Cut(x)}" : $"  != {p.PropertyType.Name} {p.Name}:\n       p1={Cut(x)}\n       p2={Cut(y)}");
        }
    }

    static string Cut(string s) => s.Length > 900 ? s.Substring(0, 900) + "..." : s;

    static void Renderer(StringBuilder o, string who, SkinnedMeshRenderer r)
    {
        if (r == null) { o.AppendLine($"{who}: no BodyMain"); return; }
        var m = r.sharedMesh;
        o.AppendLine($"{who} BodyMain: mesh={(m == null ? "null" : m.name + "#" + m.GetInstanceID() + " v=" + m.vertexCount + " sub=" + m.subMeshCount + " shapes=" + m.blendShapeCount + " colors=" + m.colors32.Length + " uv2=" + m.uv2.Length)} en={r.enabled} hasMPB={r.HasPropertyBlock()}");
        var mats = r.sharedMaterials;
        o.AppendLine($"  materials: " + string.Join(", ", mats.Select(x => x == null ? "null" : x.name + "#" + x.GetInstanceID() + "(" + x.shader.name + ")")));
        if (m != null && m.blendShapeCount > 0)
        {
            var w = new List<string>();
            for (int i = 0; i < m.blendShapeCount; i++) { var v = r.GetBlendShapeWeight(i); if (v != 0) w.Add(m.GetBlendShapeName(i) + "=" + v.ToString("0.#")); }
            o.AppendLine("  blend shapes set: " + string.Join(", ", w));
        }
        var mpb = new MaterialPropertyBlock();
        for (int mi = 0; mi < mats.Length; mi++)
        {
            var mat = mats[mi];
            if (mat == null) continue;
            r.GetPropertyBlock(mpb, mi);
            var lines = new List<string>();
            var sh = mat.shader;
            for (int i = 0; i < sh.GetPropertyCount(); i++)
            {
                var n = sh.GetPropertyName(i);
                var t = sh.GetPropertyType(i);
                string val = null;
                switch (t)
                {
                    case ShaderPropertyType.Texture: if (mpb.HasTexture(n)) { var tx = mpb.GetTexture(n); val = tx == null ? "null" : tx.name + "#" + tx.GetInstanceID(); } break;
                    case ShaderPropertyType.Color: if (mpb.HasColor(n)) val = mpb.GetColor(n).ToString(); break;
                    case ShaderPropertyType.Vector: if (mpb.HasVector(n)) val = mpb.GetVector(n).ToString(); break;
                    default: if (mpb.HasFloat(n)) val = mpb.GetFloat(n).ToString("0.###"); break;
                }
                if (val != null) lines.Add(n + "=" + val);
            }
            o.AppendLine($"  MPB[{mi}] empty={mpb.isEmpty}: " + string.Join(", ", lines));
            r.GetPropertyBlock(mpb);
            o.AppendLine($"  MPB(all) empty={mpb.isEmpty}");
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
        if (r2 == null) { o.AppendLine("no player 2"); return; }
        var g1 = r1.GetComponent<GearSpawner>(); var g2 = r2.GetComponent<GearSpawner>();
        o.AppendLine("== ix (body) fields");
        Side(o, typeof(ix), g1.xex, g2.xex);
        o.AppendLine("== BodyMain renderers");
        Renderer(o, "p1", r1.transform.Find("Body/CharacterCreator(Clone)/Jibbers_Character_01/BodyMain")?.GetComponent<SkinnedMeshRenderer>());
        Renderer(o, "p2", r2.transform.Find("Body/CharacterCreator(Clone)/Jibbers_Character_01/BodyMain")?.GetComponent<SkinnedMeshRenderer>());
        o.AppendLine("== player 1's outfit items (GearSpawner.xfe)");
        foreach (var hw in g1.xfe) o.AppendLine($"  slot={hw.xhy} item={hw.xhz} xia={hw.xia} xib={hw.xib} xic={hw.xic} setup={(hw.xid == null ? "null" : hw.xid.name)} xie={(hw.xie.HasValue ? hw.xie.Value.ToString() : "null")}");
        o.AppendLine("== GearSpawner xev (instances)");
        foreach (var (n, g) in new[] { ("p1", g1), ("p2", g2) })
            foreach (var e in g.xev) o.AppendLine($"  {n}: {e.Item1} {One(e.Item2)} {One(e.Item3)} {One(e.Item4)}");
    }
}
