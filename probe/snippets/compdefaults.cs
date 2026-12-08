// Adds in, Grabber and kb to a new inactive GameObject (so no Awake runs), and lists every field where player 1's copy
// differs from the fresh default: that is runtime state or setup done by whatever added them to player 1.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Il2CppInterop.Common;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static string Show(object v)
    {
        if (v == null) return "null";
        if (v is UnityEngine.Object u)
        {
            if (u.Pointer == IntPtr.Zero) return "dead";
            var c = u.TryCast<Component>();
            if (c != null) return $"{u.GetIl2CppType().Name}@{c.transform.name}";
            return $"{u.GetIl2CppType().Name}:{u.name}";
        }
        if (v is Il2CppObjectBase b) return b.Pointer == IntPtr.Zero ? "null" : v.GetType().Name;
        return v.ToString();
    }

    public static void Run(StringBuilder o)
    {
        Transform root1 = null;
        foreach (var rc in H.All<RagdollController>()) if (!rc.transform.name.EndsWith("(P2)")) root1 = rc.transform;
        var temp = new GameObject("probe-defaults");
        temp.SetActive(false);
        try
        {
            foreach (var tn in new[] { "Grabber", "in", "kb" })
            {
                var t = typeof(RagdollController).Assembly.GetType(tn);
                var it = Il2CppType.From(t);
                var p1 = root1.GetComponent(it);
                var fresh = temp.AddComponent(it);
                var a = Activator.CreateInstance(t, p1.Pointer);
                var d = Activator.CreateInstance(t, fresh.Pointer);
                int same = 0;
                o.AppendLine($"== {tn}");
                foreach (var p in t.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (p.GetMethod == null || p.GetIndexParameters().Length > 0) continue;
                    FieldInfo native = null;
                    try { native = Il2CppInteropUtils.GetIl2CppFieldInfoPointerFieldForGeneratedFieldAccessor(p.GetMethod); } catch { }
                    if (native == null) continue;
                    string va, vd;
                    try { va = Show(p.GetValue(a)); } catch (Exception e) { va = "!" + e.GetType().Name; }
                    try { vd = Show(p.GetValue(d)); } catch (Exception e) { vd = "!" + e.GetType().Name; }
                    if (va == vd) { same++; continue; }
                    o.AppendLine($"  {p.PropertyType.Name} {p.Name}: p1={va} default={vd}");
                }
                o.AppendLine($"  ({same} fields equal to the default)");
            }
            var parts = new List<string>();
            foreach (var c in temp.GetComponents(Il2CppType.Of<Component>())) parts.Add(c.GetIl2CppType().Name);
            o.AppendLine("temp object ended up with: " + string.Join(" ", parts));
        }
        finally { UnityEngine.Object.DestroyImmediate(temp); }
    }
}
