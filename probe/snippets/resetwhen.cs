// When a rider's reset (RagdollController.fek, which runs mj_resetData) happens: MuJoCo's clock against the clock at
// the start of MjScene.FixedUpdate (Session.timeBefore), whether Unity is in a fixed step, and the native callers (named
// from IL2CPP's method table). Mode "on" patches and records the first 8 resets; "read" prints them and unpatches.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using HarmonyLib;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static unsafe class Script
{
    const string Mode = "on";
    [DllImport("kernel32.dll")] static extern ushort RtlCaptureStackBackTrace(uint skip, uint count, IntPtr[] trace, IntPtr hash);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool GetModuleHandleExW(uint flags, IntPtr address, out IntPtr module);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern uint GetModuleFileNameW(IntPtr module, StringBuilder name, uint size);
    static ulong[] starts;
    static string[] names;
    static List<string> records;
    static FieldInfo timeBeforeF, inStepF;

    static string Name(ulong rip)
    {
        int lo = 0, hi = starts.Length - 1, best = -1;
        while (lo <= hi) { int mid = (lo + hi) / 2; if (starts[mid] <= rip) { best = mid; lo = mid + 1; } else hi = mid - 1; }
        string module = "?";
        ulong moduleBase = 0;
        if (GetModuleHandleExW(0x4 | 0x2, (IntPtr)(long)rip, out IntPtr m))
        {
            var sb = new StringBuilder(260);
            GetModuleFileNameW(m, sb, 260);
            module = System.IO.Path.GetFileName(sb.ToString());
            moduleBase = (ulong)(long)m;
        }
        else module = "(no module: JIT code)";
        if (module == "GameAssembly.dll" && best >= 0 && rip - starts[best] < 0x40000) return $"{names[best]} +0x{rip - starts[best]:X}";
        return moduleBase != 0 ? $"{module}+0x{rip - moduleBase:X}" : $"{module} 0x{rip:X}";
    }

    static void BuildTable()
    {
        var list = new List<(ulong, string)>();
        var domain = IL2CPP.il2cpp_domain_get();
        uint count = 0;
        var asms = IL2CPP.il2cpp_domain_get_assemblies(domain, ref count);
        for (uint a = 0; a < count; a++)
        {
            var image = IL2CPP.il2cpp_assembly_get_image(asms[a]);
            uint classes = IL2CPP.il2cpp_image_get_class_count(image);
            for (uint c = 0; c < classes; c++)
            {
                var klass = IL2CPP.il2cpp_image_get_class(image, c);
                if (klass == IntPtr.Zero) continue;
                string cname = Marshal.PtrToStringAnsi(IL2CPP.il2cpp_class_get_name(klass));
                var outer = IL2CPP.il2cpp_class_get_declaring_type(klass);
                if (outer != IntPtr.Zero) cname = Marshal.PtrToStringAnsi(IL2CPP.il2cpp_class_get_name(outer)) + "+" + cname;
                string ns = Marshal.PtrToStringAnsi(IL2CPP.il2cpp_class_get_namespace(klass));
                if (!string.IsNullOrEmpty(ns)) cname = ns + "." + cname;
                IntPtr iter = IntPtr.Zero, method;
                while ((method = IL2CPP.il2cpp_class_get_methods(klass, ref iter)) != IntPtr.Zero)
                {
                    ulong code = *(ulong*)method;
                    if (code == 0) continue;
                    list.Add((code, cname + "." + Marshal.PtrToStringAnsi(IL2CPP.il2cpp_method_get_name(method))));
                }
            }
        }
        list.Sort((x, y) => x.Item1.CompareTo(y.Item1));
        starts = new ulong[list.Count];
        names = new string[list.Count];
        for (int i = 0; i < list.Count; i++) { starts[i] = list[i].Item1; names[i] = list[i].Item2; }
    }


    public static void Pre(RagdollController __instance)
    {
        try
        {
            if (records.Count >= 8) return;
            var d = Mujoco.MjScene.Instance.Data;
            var trace = new IntPtr[40];
            int n = RtlCaptureStackBackTrace(0, 40, trace, IntPtr.Zero);
            var frames = new List<string>();
            for (int i = 0; i < n; i++)
            {
                string s = Name((ulong)(long)trace[i]);
                if (s.StartsWith("(no module") || s.Contains("coreclr") || s.Contains("System.Private")) continue;
                frames.Add(s);
            }
            records.Add($"reset of {__instance.name}: mujoco time {d->time:F4}, at FixedUpdate start {timeBeforeF.GetValue(null):F4}, inStep {inStepF.GetValue(null)}, fixed step {Time.inFixedTimeStep}, frame {Time.frameCount}" + Environment.NewLine + "      " + string.Join(Environment.NewLine + "      ", frames.Take(16)));
        }
        catch (Exception e) { records.Add("error " + e.Message); }
    }

    public static void Run(StringBuilder o)
    {
        var old = AppDomain.CurrentDomain.GetData("resetwhen.records") as List<string>;
        if (Mode == "read")
        {
            if (old == null) { o.AppendLine("not on"); return; }
            foreach (var r in old) o.AppendLine(r);
            new Harmony("probe.resetwhen").UnpatchSelf();
            AppDomain.CurrentDomain.SetData("resetwhen.records", null);
            return;
        }
        if (old != null) { o.AppendLine("already on"); return; }
        BuildTable();
        records = new List<string>();
        AppDomain.CurrentDomain.SetData("resetwhen.records", records);
        Type session = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "JibbersSplitscreen") session = a.GetType("JibbersSplitscreen.Session");
        timeBeforeF = session.GetField("timeBefore", BindingFlags.Static | BindingFlags.NonPublic);
        inStepF = session.GetField("inStep", BindingFlags.Static | BindingFlags.NonPublic);
        var fek = typeof(RagdollController).GetMethod("fek", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        new Harmony("probe.resetwhen").Patch(fek, prefix: new HarmonyMethod(typeof(Script), nameof(Pre)));
        o.AppendLine($"recording resets ({starts.Length} methods in the table)");
    }
}
