// AudioManager's loop machinery: its nested types with their fields, its methods that take or return a Loop or an
// EventInstance, the element types and sizes of its lists, the live loop dictionary, and the game types that hold a
// Loop field (the components that start loops). Reads only.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    static string Sig(MethodInfo m) =>
        $"{(m.IsStatic ? "static " : "")}{m.ReturnType.Name} {m.Name}({string.Join(", ", m.GetParameters().Select(p => p.ParameterType.Name + " " + p.Name))})";

    public static void Run(StringBuilder o)
    {
        var asm = typeof(RagdollController).Assembly;
        var am = asm.GetType("AudioManager");
        Type[] types;
        try { types = asm.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }

        foreach (var n in am.GetNestedTypes(All))
        {
            o.AppendLine($"nested {n.Name} : {n.BaseType?.Name} {(n.IsEnum ? "enum" : "")}");
            if (n.IsEnum) { o.AppendLine("    " + string.Join(", ", Enum.GetNames(n).Take(80))); continue; }
            foreach (var p in n.GetProperties(All)) o.AppendLine($"    {p.PropertyType.Name} {p.Name}");
            foreach (var m in n.GetMethods(All)) if (!m.IsSpecialName && m.DeclaringType == n) o.AppendLine($"    m {Sig(m)}");
        }

        o.AppendLine("AudioManager methods with loops or instances:");
        foreach (var m in am.GetMethods(All))
        {
            if (m.IsSpecialName) continue;
            var s = Sig(m);
            if (s.Contains("Surface") || s.Contains("RideAudio") || s.Contains(" ky") || s.Contains("(ky")) o.AppendLine("  " + s);
        }

        var live = UnityEngine.Object.FindObjectsOfType(Il2CppInterop.Runtime.Il2CppType.From(am), true).FirstOrDefault();
        if (live != null)
        {
            var inst = Activator.CreateInstance(am, live.Pointer);
            foreach (var p in am.GetProperties(All))
            {
                if (p.GetMethod == null || p.GetIndexParameters().Length > 0) continue;
                var t = p.PropertyType;
                if (!t.IsGenericType) continue;
                object v; try { v = p.GetValue(p.GetMethod.IsStatic ? null : inst); } catch { continue; }
                var count = v?.GetType().GetProperty("Count");
                o.AppendLine($"  {p.Name}: {t.Name}<{string.Join(",", t.GetGenericArguments().Select(a => a.FullName))}> count {(count == null || v == null ? "?" : count.GetValue(v))}");
            }
        }

        var ky = asm.GetType("ky");
        if (ky != null)
        {
            o.AppendLine($"ky : {ky.BaseType?.Name}");
            foreach (var p in ky.GetProperties(All)) o.AppendLine($"    {p.PropertyType.Name} {p.Name}");
            foreach (var m in ky.GetMethods(All)) if (!m.IsSpecialName && m.DeclaringType == ky) o.AppendLine($"    m {Sig(m)}");
        }
        o.AppendLine("Game types with a field or property typed ky, RideAudio or Surface:");
        var ra = am.GetNestedTypes(All).FirstOrDefault(n => n.Name == "RideAudio");
        var sf = am.GetNestedTypes(All).FirstOrDefault(n => n.Name == "Surface");
        foreach (var t in types)
        {
            if (t == am || t.DeclaringType == am) continue;
            PropertyInfo[] ps; try { ps = t.GetProperties(All); } catch { continue; }
            var hits = ps.Where(p => p.PropertyType == ky || p.PropertyType == ra || p.PropertyType == sf || (p.PropertyType.IsGenericType && p.PropertyType.GetGenericArguments().Any(a => a == ky || a == ra || a == sf))).ToList();
            if (hits.Count == 0) continue;
            o.AppendLine($"  {t.FullName} : {t.BaseType?.Name}: {string.Join(", ", hits.Select(h => h.PropertyType.Name + " " + h.Name))}");
        }
        o.AppendLine("Game types with a field or property typed AudioManager.Loop:");
        var loopT = am.GetNestedTypes(All).FirstOrDefault(n => n.Name == "Loop");
        if (loopT != null)
        {
            foreach (var t in types)
            {
                PropertyInfo[] ps; try { ps = t.GetProperties(All); } catch { continue; }
                var hits = ps.Where(p => p.PropertyType == loopT || (p.PropertyType.IsGenericType && p.PropertyType.GetGenericArguments().Contains(loopT)) || (p.PropertyType.IsArray && p.PropertyType.GetElementType() == loopT)).ToList();
                if (hits.Count == 0 || t == am) continue;
                o.AppendLine($"  {t.FullName} : {t.BaseType?.Name}: {string.Join(", ", hits.Select(h => h.PropertyType.Name + " " + h.Name))}");
            }
        }
    }
}
