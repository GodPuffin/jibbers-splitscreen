// Ski skins: on each rider, the CustomizablePiece components (with their fields) and the renderers under anything named
// like a ski, with material and texture names, so player 1's and player 2's can be compared.
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static string PathFrom(Transform root, Transform p) { string path = p.name; while (p.parent != null && p.parent != root) { p = p.parent; path = p.name + "/" + path; } return path; }

    static string Val(object x) => x == null ? "null" : x is UnityEngine.Object u ? $"{u.name}({u.GetIl2CppType().Name})" : x.ToString();

    public static void Run(StringBuilder o)
    {
        var bodies = GameObject.Find("Bodies");
        if (bodies == null) { o.AppendLine("no Bodies"); return; }
        var cp = typeof(CustomizablePiece);
        for (int i = 0; i < bodies.transform.childCount; i++)
        {
            var root = bodies.transform.GetChild(i);
            o.AppendLine($"=== {root.name}");
            foreach (var c in root.GetComponentsInChildren<CustomizablePiece>(true))
            {
                var fields = cp.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .Where(p => p.GetMethod != null && p.GetIndexParameters().Length == 0)
                    .Select(p => { string v; try { v = Val(p.GetValue(c)); } catch (Exception e) { v = "!" + e.GetType().Name; } return $"{p.Name}={v}"; });
                o.AppendLine($"  piece {PathFrom(root, c.transform)} {(c.gameObject.activeInHierarchy ? "" : "(off) ")}{string.Join(" ", fields).Substring(0, Math.Min(400, string.Join(" ", fields).Length))}");
            }
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var path = PathFrom(root, r.transform);
                if (!path.ToLower().Contains("ski") || path.ToLower().Contains("skicharacter")) continue;
                var mats = r.sharedMaterials.Select(m => m == null ? "null" : $"{m.name}[{(m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") != null ? m.GetTexture("_BaseMap").name : m.mainTexture != null ? m.mainTexture.name : "-")}]");
                o.AppendLine($"  rend {path} {(r.enabled && r.gameObject.activeInHierarchy ? "" : "(off) ")}{string.Join(", ", mats)}");
            }
        }
    }
}
