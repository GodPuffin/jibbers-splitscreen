// Who reads Rewired input, and who builds jn input snapshots.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppInterop.Common.XrefScans;
using Il2CppInterop.Runtime.XrefScans;

public static class Script
{
    static string Sig(MethodBase c) => c == null ? "?" : c.DeclaringType?.FullName + "." + c.Name + "(" + string.Join(",", c.GetParameters().Select(p => p.ParameterType.Name)) + ")";

    static void UsedBy(StringBuilder o, Type t, Func<MethodInfo, bool> pick)
    {
        foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Where(pick))
        {
            var callers = new SortedSet<string>();
            try { foreach (var x in XrefScanner.UsedBy(m)) callers.Add(Sig(x.TryResolve())); }
            catch (Exception e) { callers.Add("error " + e.Message); }
            if (callers.Count == 0) continue;
            o.AppendLine("callers of " + Sig(m) + ":");
            foreach (var c in callers) o.AppendLine("   " + c);
        }
    }

    static void Calls(StringBuilder o, MethodBase m)
    {
        o.AppendLine("calls from " + Sig(m) + ":");
        try
        {
            foreach (var x in XrefScanner.XrefScan(m))
                if (x.Type == XrefType.Method) o.AppendLine("   " + Sig(x.TryResolve()));
        }
        catch (Exception e) { o.AppendLine("   error " + e.Message); }
    }

    public static void Run(StringBuilder o)
    {
        UsedBy(o, typeof(Rewired.Player), m => m.Name.StartsWith("GetAxis") || m.Name.StartsWith("GetButton") || m.Name.StartsWith("GetNegativeButton"));
        UsedBy(o, typeof(Rewired.Player.ControllerHelper), m => true);
        var asm = typeof(RagdollController).Assembly;
        var jn = asm.GetType("jn");
        UsedBy(o, jn, m => m.IsStatic || m.Name == ".ctor");
        foreach (var ctor in jn.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            var callers = new SortedSet<string>();
            try { foreach (var x in XrefScanner.UsedBy(ctor)) callers.Add(Sig(x.TryResolve())); } catch (Exception e) { callers.Add("error " + e.Message); }
            o.AppendLine("callers of jn ctor(" + string.Join(",", ctor.GetParameters().Select(p => p.ParameterType.Name)) + "): " + string.Join(" | ", callers));
        }
        foreach (var name in new[] { "fhh", "fhe", "fhf" })
            UsedBy(o, jn, m => m.Name == name);
    }
}
