// What RagdollController.fed (the physics-step callback) calls, two levels deep, to find what teleports a rider.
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
    static readonly HashSet<string> seen = new HashSet<string>();

    static void Calls(StringBuilder o, MethodBase m, int depth, string indent)
    {
        List<MethodBase> callees = new List<MethodBase>();
        try
        {
            foreach (var x in XrefScanner.XrefScan(m))
                if (x.Type == XrefType.Method) { var c = x.TryResolve(); if (c != null) callees.Add(c); }
        }
        catch (Exception e) { o.AppendLine(indent + "error " + e.Message); return; }
        foreach (var c in callees.Distinct())
        {
            var s = Sig(c);
            bool game = c.DeclaringType?.Assembly == typeof(RagdollController).Assembly;
            o.AppendLine(indent + s + (seen.Contains(s) && game ? " (above)" : ""));
            if (game && depth > 0 && seen.Add(s)) Calls(o, c, depth - 1, indent + "   ");
        }
    }

    public static void Run(StringBuilder o)
    {
        var m = typeof(RagdollController).GetMethod("fed", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        o.AppendLine("calls from " + Sig(m));
        seen.Add(Sig(m));
        Calls(o, m, 2, "   ");
    }
}
