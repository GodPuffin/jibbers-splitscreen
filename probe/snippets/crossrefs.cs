// Lists every reference from player 2's rider (and camera) into player 1's rider: plain fields, arrays and lists of
// Unity objects, and fields of helper objects one level down.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Il2CppInterop.Common;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static Transform root1, root2;
    static StringBuilder o;
    static int hits, scanned;
    static readonly Assembly Game = typeof(RagdollController).Assembly;

    static bool IsGame(Type t) => t != null && (t.Assembly == Game || t.Assembly.GetName().Name == "Assembly-CSharp-firstpass");

    static Type InteropType(Il2CppObjectBase x)
    {
        var name = x.Cast<Il2CppSystem.Object>().GetIl2CppType().FullName;
        var t = Game.GetType(name);
        if (t != null) return t;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
        {
            try { t = a.GetType(name); } catch { }
            if (t != null && typeof(Il2CppObjectBase).IsAssignableFrom(t)) return t;
        }
        return null;
    }

    static string Where(UnityEngine.Object u)
    {
        if (u is null || u.Pointer == IntPtr.Zero) return null;
        Transform tr = null;
        var c = u.TryCast<Component>(); if (c != null) tr = c.transform;
        var g = u.TryCast<GameObject>(); if (g != null) tr = g.transform;
        if (tr == null) return null;
        if (tr.IsChildOf(root1)) return "P1:" + tr.name;
        return null;
    }

    static void Check(string path, object v, int depth)
    {
        if (v == null) return;
        if (v is UnityEngine.Object u)
        {
            var w = Where(u);
            if (w != null) { hits++; o.AppendLine($"  {path} -> {w} ({u.GetIl2CppType().Name})"); }
            return;
        }
        if (v is Il2CppObjectBase b && b.Pointer != IntPtr.Zero)
        {
            var t = v.GetType();
            // Arrays and lists of objects.
            var count = t.GetProperty("Count") ?? t.GetProperty("Length");
            var item = t.GetProperty("Item");
            if (count != null && item != null && item.GetIndexParameters().Length == 1)
            {
                int n; try { n = Convert.ToInt32(count.GetValue(v)); } catch { return; }
                for (int i = 0; i < Math.Min(n, 500); i++)
                {
                    object e; try { e = item.GetValue(v, new object[] { i }); } catch { break; }
                    Check($"{path}[{i}]", e, depth);
                }
                return;
            }
            if (depth <= 0) return;
            var it = InteropType(b);
            if (!IsGame(it) || typeof(UnityEngine.Object).IsAssignableFrom(it)) return;
            var inst = Activator.CreateInstance(it, b.Pointer);
            Fields(path, it, inst, depth - 1);
        }
    }

    static void Fields(string path, Type type, object inst, int depth)
    {
        for (var t = type; IsGame(t); t = t.BaseType)
            foreach (var p in t.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (p.GetMethod == null || p.GetIndexParameters().Length > 0) continue;
                if (p.PropertyType.IsValueType || p.PropertyType == typeof(string)) continue;
                FieldInfo native = null;
                try { native = Il2CppInteropUtils.GetIl2CppFieldInfoPointerFieldForGeneratedFieldAccessor(p.GetMethod); } catch { }
                if (native == null) continue;
                object v; try { v = p.GetValue(inst); } catch { continue; }
                scanned++;
                Check($"{path}.{p.Name}", v, depth);
            }
    }

    public static void Run(StringBuilder sb)
    {
        o = sb;
        foreach (var rc in H.All<RagdollController>())
        {
            if (rc.transform.name.EndsWith("(P2)")) root2 = rc.transform; else root1 = rc.transform;
        }
        if (root1 == null || root2 == null) { o.AppendLine("need both riders"); return; }
        foreach (var c in root2.GetComponentsInChildren(Il2CppType.Of<Component>(), true))
        {
            var t = InteropType(c);
            if (!IsGame(t)) continue;
            var inst = Activator.CreateInstance(t, c.Pointer);
            Fields($"{t.Name}@{c.transform.name}", t, inst, 1);
        }
        o.AppendLine($"{hits} references into player 1's rider ({scanned} fields scanned)");
    }
}
