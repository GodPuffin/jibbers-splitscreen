// The props collider pool (StaticColliderPool): its fields with native offsets (from il2cpp metadata) and values, a
// summary of its records (by shape, surface, collision group, contype), and which records its pooled geoms sit on now,
// with their distance to each splitscreen rider. Reads only.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static string Str(IntPtr p) => p == IntPtr.Zero ? "?" : Marshal.PtrToStringAnsi(p);

    public static unsafe void Run(StringBuilder o)
    {
        var k = IL2CPP.GetIl2CppClass("Assembly-CSharp.dll", "", "StaticColliderPool");
        IntPtr iter = IntPtr.Zero, f;
        var offsets = new Dictionary<string, int>();
        while ((f = IL2CPP.il2cpp_class_get_fields(k, ref iter)) != IntPtr.Zero)
        {
            if ((IL2CPP.il2cpp_field_get_flags(f) & 0x10) != 0) continue;
            offsets[Str(IL2CPP.il2cpp_field_get_name(f))] = (int)IL2CPP.il2cpp_field_get_offset(f);
        }
        var pool = StaticColliderPool.birc;
        if (pool == null) { o.AppendLine("no pool"); return; }
        o.AppendLine($"pool '{pool.name}' on '{pool.gameObject.name}'");
        foreach (var p in typeof(StaticColliderPool).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).OrderBy(p => offsets.TryGetValue(p.Name, out int x) ? x : 9999))
        {
            object v;
            try { v = p.GetValue(pool); } catch (Exception e) { v = "!" + e.GetType().Name; }
            string s = v switch
            {
                Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<int> a => $"int[{a.Length}] {string.Join(",", a.Take(12))}",
                Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<float> a => $"float[{a.Length}] {string.Join(",", a.Take(8).Select(x => x.ToString("F1")))}",
                Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<StaticColliderPool.Record> a => $"Record[{a.Length}]",
                Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Mujoco.MjGeom> a => $"MjGeom[{a.Length}]",
                null => "null",
                _ => v.ToString()
            };
            o.AppendLine($"  {(offsets.TryGetValue(p.Name, out int off) ? off.ToString("X") : "?")} {p.PropertyType.Name} {p.Name} = {s}");
        }
        var records = pool.birm;
        int n = pool.biro;
        o.AppendLine($"records: {n} of {records?.Length}");
        var byKind = new Dictionary<string, int>();
        for (int i = 0; i < n; i++)
        {
            var r = records[i];
            string key = $"shape {r.shape}, surface {r.audioSurface}, group {r.collisionGroup}, contype {r.contype}/{r.conaffinity}, jib {(r.jibFeature != null ? r.jibFeature.ToString() : "none")}";
            byKind[key] = byKind.TryGetValue(key, out int c) ? c + 1 : 1;
        }
        foreach (var kv in byKind.OrderByDescending(kv => kv.Value).Take(25)) o.AppendLine($"  {kv.Value} x {kv.Key}");

        Type session = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) if (a.GetName().Name == "JibbersSplitscreen") session = a.GetType("JibbersSplitscreen.Session");
        var riders = new List<Vector3>();
        for (int r = 0; r < 4; r++)
        {
            var rider = session.GetMethod("Get", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { r });
            var rc = rider?.GetType().GetField("Ragdoll", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(rider) as RagdollController;
            if (rc != null) riders.Add((rc.transform.Find("QuickRigCharacter_Hips") ?? rc.transform).position);
        }
        o.AppendLine($"riders at {string.Join(", ", riders)}");
        // Records near each rider, within the pool's range.
        for (int r = 0; r < riders.Count; r++)
        {
            int near = 0;
            for (int i = 0; i < n; i++) if (Vector3.Distance(records[i].position, riders[r]) - records[i].boundingRadius < 60) near++;
            o.AppendLine($"  records within 60 m of player {r + 1}: {near}");
        }
    }
}
