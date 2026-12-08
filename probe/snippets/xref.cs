// Who calls the scene-addition methods, and what the input-related obfuscated types look like.
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppInterop.Common.XrefScans;
using Il2CppInterop.Runtime.XrefScans;
using UnityEngine;

public static class Script
{
    static void UsedBy(StringBuilder o, Type t, string name)
    {
        foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Where(x => x.Name == name))
        {
            o.AppendLine("callers of " + t.Name + "." + m.Name + "(" + string.Join(",", m.GetParameters().Select(p => p.ParameterType.Name)) + "):");
            try
            {
                foreach (var x in XrefScanner.UsedBy(m))
                {
                    var c = x.TryResolve();
                    o.AppendLine("   " + (c == null ? "?" : c.DeclaringType?.FullName + "." + c.Name + "(" + string.Join(",", c.GetParameters().Select(p => p.ParameterType.Name)) + ")"));
                }
            }
            catch (Exception e) { o.AppendLine("   error " + e.Message); }
        }
    }

    static void Calls(StringBuilder o, MethodBase m)
    {
        o.AppendLine("calls from " + m.DeclaringType?.Name + "." + m.Name + ":");
        try
        {
            foreach (var x in XrefScanner.XrefScan(m))
            {
                if (x.Type != XrefType.Method) continue;
                var c = x.TryResolve();
                if (c != null) o.AppendLine("   " + c.DeclaringType?.FullName + "." + c.Name + "(" + string.Join(",", c.GetParameters().Select(p => p.ParameterType.Name)) + ")");
            }
        }
        catch (Exception e) { o.AppendLine("   error " + e.Message); }
    }

    public static void Run(StringBuilder o)
    {
        UsedBy(o, typeof(Mujoco.MjScene), "AddSubtree");
        UsedBy(o, typeof(Mujoco.MjScene), "RemoveSubtree");
        UsedBy(o, typeof(Mujoco.MjScene), "RecreateScene");
        UsedBy(o, typeof(Mujoco.MjScene), "TryFastRebuild");

        foreach (var tn in new[] { "jn", "qa", "in", "kb", "jx", "ki", "jw", "ix" })
        {
            var t = typeof(RagdollController).Assembly.GetType(tn);
            if (t == null) { o.AppendLine("type " + tn + " not found"); continue; }
            o.AppendLine("== type " + tn + " : " + t.BaseType?.Name + (t.IsInterface ? " (interface)" : "") + " interfaces=" + string.Join(",", t.GetInterfaces().Select(i => i.Name)));
            H.Methods(o, t);
            foreach (var p in t.GetProperties(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                o.AppendLine("  prop " + H.Pretty(p.PropertyType) + " " + p.Name);
        }

        // Who reads RagdollController's input: list methods that call into qa (the Rewired wrapper).
        var qa = typeof(RagdollController).Assembly.GetType("qa");
        if (qa != null)
            foreach (var m in qa.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Where(m => !m.Name.StartsWith("get_") && !m.Name.StartsWith("set_")).Take(60))
                UsedBy(o, qa, m.Name);
    }
}

