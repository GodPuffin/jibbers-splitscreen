// Who makes the ski ride sounds: callers of AudioEvents.LoopEvents.gae(Surface) (the ride surface event lookup), of
// AudioManager's EventInstance creators, and of FMODUnity.RuntimeManager.CreateInstance; then what those callers call.
// Appended to xref11-out.txt as it goes.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppInterop.Common.XrefScans;
using Il2CppInterop.Runtime.XrefScans;
using SplitProbe;

public static class Script
{
    static readonly string Out = System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "probe", "out", "xref11-out.txt");
    static string Sig(MethodBase c) => c == null ? "?" : c.DeclaringType?.FullName + "." + c.Name + "(" + string.Join(",", c.GetParameters().Select(p => p.ParameterType.Name)) + ")";
    const BindingFlags F = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    static void Say(StringBuilder o, string s) { File.AppendAllText(Out, s + "\n"); o.AppendLine(s); }

    public static void Run(StringBuilder o)
    {
        var targets = new List<MethodBase>();
        targets.AddRange(typeof(AudioEvents.LoopEvents).GetMethods(F).Where(m => m.Name == "gae"));
        targets.AddRange(typeof(AudioManager).GetMethods(F).Where(m => m.IsStatic && m.ReturnType.Name == "EventInstance"));
        targets.AddRange(typeof(FMODUnity.RuntimeManager).GetMethods(F).Where(m => m.Name == "CreateInstance"));
        var callers = new HashSet<MethodBase>();
        foreach (var t in targets)
        {
            var list = new List<string>();
            try
            {
                foreach (var x in XrefScanner.UsedBy(t))
                {
                    var c = x.TryResolve();
                    list.Add(Sig(c));
                    if (c != null && c.DeclaringType != typeof(FMODUnity.RuntimeManager)) callers.Add(c);
                }
            }
            catch (Exception e) { list.Add("error " + e.Message); }
            Say(o, $"callers of {Sig(t)}: {string.Join(", ", list.Distinct())}");
        }
        foreach (var m in callers)
        {
            var callees = new List<string>();
            try
            {
                foreach (var x in XrefScanner.XrefScan(m))
                    if (x.Type == XrefType.Method) { var c = x.TryResolve(); if (c != null) callees.Add(Sig(c)); }
            }
            catch (Exception e) { callees.Add("error " + e.Message); }
            Say(o, $"{Sig(m)} -> {string.Join(", ", callees.Distinct())}");
        }
    }
}
