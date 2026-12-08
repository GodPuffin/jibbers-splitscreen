// What the spawn selector's methods call: RagdollSpawner's marker and HUD methods, SpawnPointMenu and Drone.
// Forward scans only, one method at a time, appended to xref8-out.txt as it goes.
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
    static readonly string Out = System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "probe", "out", "xref8-out.txt");
    static string Sig(MethodBase c) => c == null ? "?" : c.DeclaringType?.Name + "." + c.Name + "(" + string.Join(",", c.GetParameters().Select(p => p.ParameterType.Name)) + ")";
    const BindingFlags F = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    public static void Run(StringBuilder o)
    {
        var names = Api.Store.TryGetValue("xref8.methods", out var v) ? ((string)v).Split(',') :
            new[] { "RagdollSpawner.Awake", "RagdollSpawner.fsx", "RagdollSpawner.Update", "RagdollSpawner.LateUpdate", "RagdollSpawner.fsy", "RagdollSpawner.fsz",
                    "RagdollSpawner.ftc", "RagdollSpawner.ftd", "RagdollSpawner.fte", "RagdollSpawner.fth", "RagdollSpawner.fti", "RagdollSpawner.ftj",
                    "RagdollSpawner.ftk", "RagdollSpawner.ftl", "RagdollSpawner.ftm", "RagdollSpawner.ftr", "RagdollSpawner.fto",
                    "SpawnPointMenu.Update", "SpawnPointMenu.qmi", "SpawnPointMenu.qmj", "SpawnPointMenu.Start",
                    "Drone.LateUpdate", "Drone.Move", "Drone.Spawn", "Drone.OnEnable", "Drone.ghl" };
        foreach (var name in names)
        {
            var t = Type.GetType(name.Split('.')[0] + ", Assembly-CSharp");
            if (t == null) { o.AppendLine("no type " + name); continue; }
            foreach (var m in t.GetMethods(F).Where(x => x.Name == name.Split('.')[1]))
            {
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
}
