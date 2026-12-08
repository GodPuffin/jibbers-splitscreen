// What RagdollSpawner's and SpawnPointMenu's methods call (forward scans only, one method at a time, written to
// spawnxref-out.txt as it goes in case a scan crashes the game): looking for Screen.width/height, the crosshair or a
// camera call that decides which spawn marker is hovered and selected.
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
    static readonly string Out = System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "probe", "out", "spawnxref-out.txt");
    static string Sig(MethodBase c) => c == null ? "?" : c.DeclaringType?.Name + "." + c.Name + "(" + string.Join(",", c.GetParameters().Select(p => p.ParameterType.Name)) + ")";
    const BindingFlags F = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    public static void Run(StringBuilder o)
    {
        File.WriteAllText(Out, "");
        foreach (var t in new[] { typeof(RagdollSpawner), typeof(SpawnPointMenu) })
            foreach (var m in t.GetMethods(F))
            {
                if (m.IsGenericMethodDefinition || m.IsSpecialName || m.DeclaringType != t) continue;
                File.AppendAllText(Out, $"scanning {Sig(m)}\n");
                var callees = new System.Collections.Generic.List<string>();
                try
                {
                    foreach (var x in XrefScanner.XrefScan(m))
                    {
                        if (x.Type == XrefType.Method) { var c = x.TryResolve(); if (c != null) callees.Add(Sig(c)); }
                    }
                }
                catch (Exception e) { callees.Add("error " + e.Message); }
                var interesting = callees.Distinct().Where(c => c.StartsWith("Screen.") || c.StartsWith("Camera.") || c.StartsWith("RectTransformUtility.") || c.StartsWith("RectTransform.") || c.StartsWith("Input") || c.StartsWith("Physics") || c.Contains("Crosshair") || c.StartsWith("Vector2.Distance") || c.StartsWith("Vector3.Distance")).ToList();
                var line = $"{Sig(m)} -> {string.Join(", ", interesting)}";
                File.AppendAllText(Out, line + "\n");
                if (interesting.Count > 0) o.AppendLine(line);
            }
    }
}
