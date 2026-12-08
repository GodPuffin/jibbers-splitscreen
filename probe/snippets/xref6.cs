// Body and clothing setup: what GearSpawner.Apply / ech / ecg / ecm / ebw / ebx and BaseRagdollController.evw / evy /
// evz / ewa call, and who calls GearSpawner.ech and BaseRagdollController.evw.
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppInterop.Common.XrefScans;
using Il2CppInterop.Runtime.XrefScans;

public static class Script
{
    static string Sig(MethodBase c) => c == null ? "?" : c.DeclaringType?.Name + "." + c.Name + "(" + string.Join(",", c.GetParameters().Select(p => p.ParameterType.Name)) + ")";
    const BindingFlags F = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    static void Calls(StringBuilder o, Type t, string name)
    {
        foreach (var m in t.GetMethods(F).Where(m => m.Name == name))
        {
            var callees = new System.Collections.Generic.List<string>();
            try
            {
                foreach (var x in XrefScanner.XrefScan(m))
                    if (x.Type == XrefType.Method) { var c = x.TryResolve(); if (c != null && c.DeclaringType?.Assembly == typeof(GearSpawner).Assembly) callees.Add(Sig(c)); }
            }
            catch (Exception e) { callees.Add("error " + e.Message); }
            o.AppendLine($"{Sig(m)} -> {string.Join(", ", callees.Distinct())}");
        }
    }

    static void Callers(StringBuilder o, Type t, string name)
    {
        foreach (var m in t.GetMethods(F).Where(m => m.Name == name))
        {
            var callers = new System.Collections.Generic.List<string>();
            try { foreach (var x in XrefScanner.UsedBy(m)) { var c = x.TryResolve(); if (c != null) callers.Add(Sig(c)); } }
            catch (Exception e) { callers.Add("error " + e.Message); }
            o.AppendLine($"{Sig(m)} <- {string.Join(", ", callers.Distinct())}");
        }
    }

    public static void Run(StringBuilder o)
    {
        foreach (var n in new[] { "Apply", "ech", "ecg", "ecm", "ebw", "ebx", "Awake" }) Calls(o, typeof(GearSpawner), n);
        foreach (var n in new[] { "evw", "evy", "evz", "ewa" }) Calls(o, typeof(BaseRagdollController), n);
        Callers(o, typeof(GearSpawner), "ech");
        Callers(o, typeof(BaseRagdollController), "evw");
        Callers(o, typeof(BaseRagdollController), "ewa");
    }
}
