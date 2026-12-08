// Each rider's RagdollController respawn fields (build 27195833): +0x264 reset pending (fed calls fek, the full reset),
// +0x174 hold, +0x268 the position the reset poses the rider at, +0x290 custom spawn on, +0x294 that spawn, and the
// static offset fej adds to it (class at GameAssembly+0x8155EC0, statics +0x18).
using System;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static unsafe void Run(StringBuilder o)
    {
        Type session = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "JibbersSplitscreen") session = a.GetType("JibbersSplitscreen.Session");
        const BindingFlags S = BindingFlags.NonPublic | BindingFlags.Static;
        var get = session.GetMethod("Get", S);
        string V(byte* p) => $"({*(float*)p:F2}, {*(float*)(p + 4):F2}, {*(float*)(p + 8):F2})";
        for (int k = 0; k < 4; k++)
        {
            var r = get.Invoke(null, new object[] { k });
            if (r == null) continue;
            var rag = (r.GetType().GetProperty("Ragdoll", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(r)
                ?? r.GetType().GetField("Ragdoll", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(r)) as RagdollController;
            if (rag == null) continue;
            byte* p = (byte*)rag.Pointer;
            o.AppendLine($"player {k + 1}: pending {p[0x264]} hold {p[0x174]} 0x194={p[0x194]} pose {V(p + 0x268)} custom {p[0x290]} spawn {V(p + 0x294)} dir {V(p + 0x2A0)}");
        }
        foreach (ProcessModule m in Process.GetCurrentProcess().Modules)
            if (m.ModuleName == "GameAssembly.dll")
            {
                byte* klass = *(byte**)((byte*)m.BaseAddress + 0x8155EC0);
                if (klass == null) { o.AppendLine("offset class not set up"); break; }
                byte* statics = *(byte**)(klass + 0xB8);
                o.AppendLine($"class {System.Runtime.InteropServices.Marshal.PtrToStringAnsi(*(IntPtr*)(klass + 0x10))}, offset {(statics == null ? "?" : V(statics + 0x18))}");
            }
    }
}
