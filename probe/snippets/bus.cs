// The game's event bus: static generic methods with one parameter of their own type argument (Raise<T>(T) and the like),
// and generic types with a static Action<T>-like field.
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        var asm = typeof(RagdollController).Assembly;
        Type[] types;
        try { types = asm.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
        foreach (var t in types)
        {
            foreach (var m in t.GetMethods(BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (!m.IsGenericMethodDefinition) continue;
                ParameterInfo[] ps; try { ps = m.GetParameters(); } catch { continue; }
                if (ps.Length < 1 || ps.Length > 2) continue;
                if (!ps.Any(p => p.ParameterType.IsGenericParameter || (p.ParameterType.IsGenericType && p.ParameterType.GetGenericArguments().Any(g => g.IsGenericParameter)))) continue;
                var cons = string.Join(",", m.GetGenericArguments().Select(g => g.Name + (g.GetGenericParameterConstraints().Length > 0 ? ":" + string.Join("+", g.GetGenericParameterConstraints().Select(c => c.Name)) : "")));
                o.AppendLine($"{t.FullName}.{m.Name}<{cons}>({string.Join(",", ps.Select(p => p.ParameterType.Name))}) {(m.IsStatic ? "static" : "")}");
            }
        }
    }
}
