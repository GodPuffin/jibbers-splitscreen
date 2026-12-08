// Freeze sampler. A background thread watches the frame count; when the main thread hasn't finished a frame for 3 s it
// suspends it, walks its native stack (RtlLookupFunctionEntry / RtlVirtualUnwind, into preallocated memory, so nothing
// is allocated while it is suspended), resumes it, and logs the frames (BepInEx log, source "stack") named from
// IL2CPP's method table (every image's methods and their code addresses), else as module+offset. Up to 3 samples a
// freeze, 1 s apart, and 12 in all. Mode "off" stops it.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static unsafe class Script
{
    const string Mode = "on";

    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll")] static extern IntPtr OpenThread(uint access, bool inherit, uint id);
    [DllImport("kernel32.dll")] static extern uint SuspendThread(IntPtr h);
    [DllImport("kernel32.dll")] static extern uint ResumeThread(IntPtr h);
    [DllImport("kernel32.dll")] static extern bool GetThreadContext(IntPtr h, IntPtr ctx);
    [DllImport("ntdll.dll")] static extern IntPtr RtlLookupFunctionEntry(ulong pc, out ulong imageBase, IntPtr history);
    [DllImport("ntdll.dll")] static extern IntPtr RtlVirtualUnwind(uint type, ulong imageBase, ulong pc, IntPtr entry, IntPtr ctx, out IntPtr handlerData, out ulong establisher, IntPtr pointers);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool GetModuleHandleExW(uint flags, IntPtr address, out IntPtr module);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern uint GetModuleFileNameW(IntPtr module, StringBuilder name, uint size);

    static volatile int frameNo;
    static uint mainTid;
    static IntPtr mainHandle, ctxRaw, ctx;
    static readonly ulong[] rips = new ulong[64];
    static ulong[] starts;
    static string[] names;
    static volatile bool stop;

    // Walks the stack described by ctx into rips; returns the count. No allocations.
    static int Unwind()
    {
        int n = 0;
        for (; n < rips.Length; n++)
        {
            ulong rip = *(ulong*)(ctx + 0xF8);
            if (rip == 0) break;
            rips[n] = rip;
            var fe = RtlLookupFunctionEntry(rip, out ulong imageBase, IntPtr.Zero);
            if (fe == IntPtr.Zero)
            {
                ulong rsp = *(ulong*)(ctx + 0x98);
                *(ulong*)(ctx + 0xF8) = *(ulong*)rsp;
                *(ulong*)(ctx + 0x98) = rsp + 8;
            }
            else RtlVirtualUnwind(0, imageBase, rip, fe, ctx, out _, out _, IntPtr.Zero);
        }
        return n;
    }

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

    public static void Run(StringBuilder o)
    {
        var old = AppDomain.CurrentDomain.GetData("stack.stop") as Action;
        old?.Invoke();
        Api.Frame.Remove("stack");
        if (Mode == "off") { o.AppendLine("freeze sampler off"); return; }
        var sw = System.Diagnostics.Stopwatch.StartNew();
        BuildTable();
        o.AppendLine($"method table: {starts.Length} methods in {sw.ElapsedMilliseconds} ms");
        mainTid = GetCurrentThreadId();
        mainHandle = OpenThread(0x0002 | 0x0008 | 0x0040, false, mainTid); // suspend/resume, get context, query
        ctxRaw = Marshal.AllocHGlobal(0x4D0 + 16);
        ctx = (IntPtr)(((long)ctxRaw + 15) & ~15L);
        Api.Frame["stack"] = () => { frameNo++; };
        var log = BepInEx.Logging.Logger.CreateLogSource("stack");
        stop = false;
        AppDomain.CurrentDomain.SetData("stack.stop", (Action)(() => { stop = true; }));
        // Warm up (JIT) the walker on this thread's own context first, so nothing is compiled while the main thread is held.
        int warm = 0;
        var t = new Thread(() =>
        {
            int seen = frameNo, samples = 0, inFreeze = 0;
            var stuckSince = DateTime.UtcNow;
            while (!stop && samples < 12)
            {
                Thread.Sleep(250);
                int now = frameNo;
                if (now != seen) { seen = now; stuckSince = DateTime.UtcNow; inFreeze = 0; continue; }
                double stuck = (DateTime.UtcNow - stuckSince).TotalSeconds;
                if (stuck < 3 + inFreeze || inFreeze >= 3) continue;
                int n = 0;
                *(uint*)(ctx + 0x30) = 0x10000B; // CONTEXT_FULL (AMD64)
                if (SuspendThread(mainHandle) == 0xFFFFFFFF) continue;
                try { if (GetThreadContext(mainHandle, ctx)) n = Unwind(); }
                finally { ResumeThread(mainHandle); }
                inFreeze++; samples++;
                var sb = new StringBuilder();
                sb.AppendLine($"{DateTime.Now:HH:mm:ss} main thread stuck {stuck:F1} s, sample {inFreeze}: {n} frames");
                for (int i = 0; i < n; i++) sb.AppendLine($"    {Name(rips[i])}");
                log.LogWarning(sb.ToString());
            }
        }) { IsBackground = true, Name = "freeze sampler" };
        t.Start();
        o.AppendLine($"freeze sampler on (main thread {mainTid})");
    }
}
