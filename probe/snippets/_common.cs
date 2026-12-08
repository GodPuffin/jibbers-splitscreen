// Helpers compiled into every snippet.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using UnityEngine;

public static class H
{
    public static T[] All<T>() where T : Il2CppObjectBase
    {
        var arr = UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<T>());
        var res = new T[arr.Length];
        for (int i = 0; i < arr.Length; i++) res[i] = arr[i].Cast<T>();
        return res;
    }

    // Includes inactive objects, prefabs and assets.
    public static T[] AllAssets<T>() where T : Il2CppObjectBase
    {
        var arr = Resources.FindObjectsOfTypeAll(Il2CppType.Of<T>());
        var res = new T[arr.Length];
        for (int i = 0; i < arr.Length; i++) res[i] = arr[i].Cast<T>();
        return res;
    }

    public static string Path(Transform t)
    {
        if (t == null) return "null";
        var parts = new List<string>();
        for (var x = t; x != null; x = x.parent) parts.Add(x.name);
        parts.Reverse();
        return string.Join("/", parts);
    }

    public static bool Alive(UnityEngine.Object o)
    {
        try { return o != null && o.Pointer != IntPtr.Zero && o.GetInstanceID() != 0; } catch { return false; }
    }

    public static string Fmt(object v)
    {
        if (v == null) return "null";
        try
        {
            if (v is UnityEngine.Object uo)
            {
                if (uo.Pointer == IntPtr.Zero) return "null";
                if (!Alive(uo)) return "destroyed";
                if (uo is Component c) return v.GetType().Name + "'" + Path(c.transform) + "'";
                return v.GetType().Name + "'" + uo.name + "'";
            }
            if (v is Il2CppObjectBase ob)
            {
                if (ob.Pointer == IntPtr.Zero) return "null";
                try { var s = ob.Cast<Il2CppSystem.Object>().ToString(); return v.GetType().Name + "{" + s + "}"; } catch { return v.GetType().Name; }
            }
            if (v is string s2) return "\"" + s2 + "\"";
            return v.ToString();
        }
        catch (Exception e) { return "<" + e.GetType().Name + ">"; }
    }

    static bool IsGameType(Type t) =>
        t != null && t != typeof(object) && t != typeof(Il2CppObjectBase)
        && !(t.Namespace ?? "").StartsWith("UnityEngine") && !(t.Namespace ?? "").StartsWith("Il2CppSystem")
        && t.Name != "Il2CppObjectBase";

    public static void Fields(StringBuilder o, object obj, string indent = "  ")
    {
        for (var tt = obj.GetType(); IsGameType(tt); tt = tt.BaseType)
            foreach (var p in tt.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (p.GetIndexParameters().Length > 0 || p.GetMethod == null) continue;
                string v;
                try { v = Fmt(p.GetValue(obj)); } catch (Exception e) { v = "<" + (e.InnerException ?? e).GetType().Name + ">"; }
                o.AppendLine(indent + tt.Name + "." + p.Name + " : " + Pretty(p.PropertyType) + " = " + v);
            }
    }

    public static void Statics(StringBuilder o, Type t, string indent = "  ")
    {
        foreach (var p in t.GetProperties(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        {
            if (p.GetIndexParameters().Length > 0 || p.GetMethod == null) continue;
            string v;
            try { v = Fmt(p.GetValue(null)); } catch (Exception e) { v = "<" + (e.InnerException ?? e).GetType().Name + ">"; }
            o.AppendLine(indent + "static " + t.Name + "." + p.Name + " : " + Pretty(p.PropertyType) + " = " + v);
        }
    }

    public static void Methods(StringBuilder o, Type t, string indent = "  ")
    {
        foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        {
            if (m.Name.StartsWith("get_") || m.Name.StartsWith("set_")) continue;
            o.AppendLine(indent + (m.IsStatic ? "static " : "") + Pretty(m.ReturnType) + " " + m.Name + "(" +
                string.Join(", ", m.GetParameters().Select(p => Pretty(p.ParameterType) + " " + p.Name)) + ")");
        }
    }

    public static string Pretty(Type t)
    {
        if (!t.IsGenericType) return t.Name;
        return t.Name.Split('`')[0] + "<" + string.Join(",", t.GetGenericArguments().Select(Pretty)) + ">";
    }
}
