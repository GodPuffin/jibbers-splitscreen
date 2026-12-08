// Compares the components on player 1's rider, player 2's rider and the spawner's prefab(s), to see whether in,
// Grabber and kb come from the prefab (and P2's copies were destroyed) or are added to player 1 at runtime.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static string Parts(Transform root)
    {
        var names = new List<string>();
        foreach (var c in root.GetComponents(Il2CppType.Of<Component>()))
            names.Add(c.GetIl2CppType().Name);
        return string.Join(" ", names);
    }

    public static void Run(StringBuilder o)
    {
        foreach (var rc in H.All<RagdollController>())
            o.AppendLine($"rider {rc.transform.name}: {Parts(rc.transform)}");
        foreach (var sp in H.All<RagdollSpawner>())
        {
            foreach (var p in typeof(RagdollSpawner).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (!typeof(UnityEngine.Object).IsAssignableFrom(p.PropertyType)) continue;
                object v; try { v = p.GetValue(sp); } catch { continue; }
                if (v is not UnityEngine.Object u || u.Pointer == IntPtr.Zero) continue;
                Transform t = null;
                var g = u.TryCast<GameObject>(); if (g != null) t = g.transform;
                var c = u.TryCast<Component>(); if (c != null) t = c.transform;
                if (t == null) continue;
                o.AppendLine($"spawner {sp.transform.name}.{p.Name} ({p.PropertyType.Name}) -> {t.name} scene={t.gameObject.scene.name}: {Parts(t)}");
            }
        }
        foreach (var tn in new[] { "in", "Grabber", "kb" })
        {
            var t = typeof(RagdollController).Assembly.GetType(tn);
            foreach (var p in t.GetProperties(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (p.PropertyType != t) continue;
                var v = p.GetValue(null) as Component;
                o.AppendLine($"{tn}.{p.Name} = {(v is null ? "null" : v.Pointer == IntPtr.Zero ? "dead" : v.transform.name)}");
            }
        }
    }
}
