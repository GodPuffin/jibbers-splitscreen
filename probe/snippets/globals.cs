// The game's globals ("trick-tracker" drives the TrickTracker): types named like Global/Var, OnGlobalToggler's methods,
// and static methods that take a string and return a bool/object.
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
        var tog = types.First(t => t.Name == "OnGlobalToggler");
        foreach (var m in tog.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        {
            string ps; try { ps = string.Join(",", m.GetParameters().Select(p => p.ParameterType.Name)); } catch { ps = "?"; }
            o.AppendLine($"tog: {m.ReturnType.Name} {m.Name}({ps})");
        }
        foreach (var t in types.Where(t => System.Text.RegularExpressions.Regex.IsMatch(t.Name, "^(Global|Var|Vars|GlobalVars|Globals|Setting|Settings)", System.Text.RegularExpressions.RegexOptions.IgnoreCase)))
        {
            o.AppendLine($"== {t.FullName} : {t.BaseType?.Name}");
            foreach (var m in t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Take(40))
            {
                string ps; try { ps = string.Join(",", m.GetParameters().Select(p => p.ParameterType.Name)); } catch { ps = "?"; }
                o.AppendLine($"   static {m.ReturnType.Name} {m.Name}({ps})");
            }
        }
    }
}
