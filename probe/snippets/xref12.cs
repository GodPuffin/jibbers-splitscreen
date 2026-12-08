// What every ClothManager method calls (forward scans, one method at a time, appended to xref12-out.txt as it goes in
// case a scan crashes the game): looking for where the cloth simulation gets its time step and the rider's motion, and
// what its reset (dnc) changes. Methods already in xref7-out.txt are skipped.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppInterop.Common.XrefScans;
using Il2CppInterop.Runtime.XrefScans;
using SplitProbe;

public static class Script
{
    static readonly string Out = System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "probe", "out", "xref12-out.txt");
    static string Sig(MethodBase c) => c == null ? "?" : c.DeclaringType?.Name + "." + c.Name + "(" + string.Join(",", c.GetParameters().Select(p => p.ParameterType.Name)) + ")";
    const BindingFlags F = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    static readonly string[] Done = { "dqd", "Start", "Awake", "dnf", "dof", "dog", "dpo", "dqj", "dqn", "OnDestroy", "dov" };

    public static void Run(StringBuilder o)
    {
        var done = File.Exists(Out) ? File.ReadAllLines(Out).Where(l => l.StartsWith("scanning ")).Select(l => l.Substring(9)).ToHashSet() : new System.Collections.Generic.HashSet<string>();
        foreach (var m in typeof(ClothManager).GetMethods(F))
        {
            if (Done.Contains(m.Name) || m.Name.StartsWith("get_") || m.Name.StartsWith("set_") || m.Name == ".ctor" || m.Name == "Finalize") continue;
            if (done.Contains(Sig(m))) continue;
            File.AppendAllText(Out, $"scanning {Sig(m)}\n");
            var callees = new System.Collections.Generic.List<string>();
            try
            {
                foreach (var x in XrefScanner.XrefScan(m))
                {
                    if (x.Type == XrefType.Method) { var c = x.TryResolve(); if (c != null) callees.Add(Sig(c)); }
                    else if (x.Type == XrefType.Global) { try { var s = x.ReadAsObject()?.ToString(); if (s != null) callees.Add("\"" + s + "\""); } catch { } }
                }
            }
            catch (Exception e) { callees.Add("error " + e.Message); }
            var line = $"{Sig(m)} -> {string.Join(", ", callees.Distinct())}";
            File.AppendAllText(Out, line + "\n");
            o.AppendLine(line);
        }
    }
}
