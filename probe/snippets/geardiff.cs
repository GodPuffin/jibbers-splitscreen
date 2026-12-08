// Player 1's and player 2's GearSpawner fields side by side (objects with their full path), every ix (body mesh)
// in the scene, and each RagdollController's body data (xyi).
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
    static string PathOf(Transform t) { var s = t.name; for (var p = t.parent; p != null; p = p.parent) s = p.name + "/" + s; return s; }

    static string Show(object v)
    {
        if (v == null) return "null";
        if (v is UnityEngine.Object u)
        {
            if (u.Pointer == IntPtr.Zero) return "null";
            if (!u) return "DEAD";
            var c = u.TryCast<Component>();
            if (c != null) return $"{u.GetIl2CppType().Name}@{PathOf(c.transform)}";
            var g = u.TryCast<GameObject>();
            if (g != null) return $"GameObject@{PathOf(g.transform)}";
            return $"{u.GetIl2CppType().Name}:{u.name}";
        }
        if (v is Il2CppObjectBase b)
        {
            if (b.Pointer == IntPtr.Zero) return "null";
            var t = v.GetType();
            var count = t.GetProperty("Count") ?? t.GetProperty("Length");
            if (count != null) { try { return $"{t.Name}[{count.GetValue(v)}]"; } catch { } }
            return t.Name + "@" + b.Pointer;
        }
        return v.ToString();
    }

    public static void Run(StringBuilder o)
    {
        GearSpawner g1 = null, g2 = null;
        foreach (var x in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<GearSpawner>(), true))
        {
            var g = x.Cast<GearSpawner>();
            o.AppendLine("GearSpawner at " + PathOf(g.transform));
            if (PathOf(g.transform).Contains("(P2)")) g2 = g; else g1 = g;
        }
        foreach (var p in typeof(GearSpawner).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        {
            if (p.GetMethod == null || p.GetIndexParameters().Length > 0) continue;
            FieldInfo native = null;
            try { native = Il2CppInteropUtils.GetIl2CppFieldInfoPointerFieldForGeneratedFieldAccessor(p.GetMethod); } catch { }
            if (native == null) continue;
            string a, b;
            try { a = Show(p.GetValue(g1)); } catch (Exception e) { a = "!" + e.GetType().Name; }
            try { b = g2 == null ? "-" : Show(p.GetValue(g2)); } catch (Exception e) { b = "!" + e.GetType().Name; }
            o.AppendLine($"  {p.PropertyType.Name} {p.Name}: p1={a} | p2={b}");
        }
        foreach (var x in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<ix>(), true))
            o.AppendLine("ix at " + PathOf(x.Cast<ix>().transform));
        foreach (var x in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<RagdollController>(), true))
        {
            var rc = x.Cast<RagdollController>();
            o.AppendLine($"RagdollController {PathOf(rc.transform)}: xyi={Show(rc.xyi)}");
        }
    }
}
