// Fields and methods of a few named game types, and the game types that hold one of them. Reads only.
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using SplitProbe;

public static class Script
{
    static readonly string[] Names = { "yz", "AudioEvents+LoopEvents", "AudioEvents+SurfaceRide", "bs" };
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    static string Sig(MethodInfo m) =>
        $"{(m.IsStatic ? "static " : "")}{m.ReturnType.Name} {m.Name}({string.Join(", ", m.GetParameters().Select(p => p.ParameterType.Name + " " + p.Name))})";

    public static void Run(StringBuilder o)
    {
        var asm = typeof(RagdollController).Assembly;
        Type[] types;
        try { types = asm.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
        foreach (var name in Names)
        {
            var t = asm.GetType(name);
            if (t == null) { o.AppendLine($"{name}: not found"); continue; }
            o.AppendLine($"{name} : {t.BaseType?.Name}");
            foreach (var p in t.GetProperties(All)) o.AppendLine($"    {(p.GetMethod?.IsStatic == true ? "static " : "")}{p.PropertyType.Name} {p.Name}");
            foreach (var m in t.GetMethods(All)) if (!m.IsSpecialName && m.DeclaringType == t && !m.Name.StartsWith("BoxIl2Cpp")) o.AppendLine($"    m {Sig(m)}");
            foreach (var n in t.GetNestedTypes(All)) o.AppendLine($"    nested {n.Name}");
            foreach (var u in types)
            {
                if (u == t) continue;
                PropertyInfo[] ps; try { ps = u.GetProperties(All); } catch { continue; }
                var hits = ps.Where(p => p.PropertyType == t || (p.PropertyType.IsGenericType && p.PropertyType.GetGenericArguments().Contains(t)) || (p.PropertyType.IsArray && p.PropertyType.GetElementType() == t)).ToList();
                if (hits.Count > 0) o.AppendLine($"    held by {u.FullName} : {u.BaseType?.Name}: {string.Join(", ", hits.Select(h => h.PropertyType.Name + " " + h.Name))}");
            }
        }
    }
}
