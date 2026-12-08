// Prototype of props around every rider. The props pool (StaticColliderPool) keeps colliders on the props nearest one
// centre, player 1. Its gathering calls rkk(record, centre, previous stamp) for each candidate; this prefix, on the first
// rkk of each rebuild (the stamp moved on), also offers the records near players 2-4 with their own centre, then skips
// player 1's offers of records already taken. A postfix on the pre-step handler counts duplicates in the gathered list.
// First run installs and prints the layout; later runs print counters since the previous run. "off" in Mode removes it.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static unsafe class Script
{
    const string Mode = "";
    const string Key = "propsinj.v1";
    const float Margin = 10f;

    static int offStamp, offCount, offRange, offRecords, offRecordCount, offList, stride, offPos, offRadius;
    static int lastStamp = int.MinValue;
    static bool injecting;
    static readonly HashSet<int> added = new HashSet<int>();
    static MethodInfo sessionGet;
    static FieldInfo physField;
    static MethodInfo rootPos;
    static long rebuilds, offers, skipped, injected, dupLists, maxCount, overCap;
    static string lastNote = "";

    static int Off(IntPtr klass, string name)
    {
        var f = IL2CPP.il2cpp_class_get_field_from_name(klass, name);
        if (f == IntPtr.Zero) throw new Exception("no field " + name);
        return (int)IL2CPP.il2cpp_field_get_offset(f);
    }

    public static bool Pre(StaticColliderPool __instance, int __0, Vector3 __1, int __2)
    {
        if (injecting) return true;
        try
        {
            byte* p = (byte*)__instance.Pointer;
            int stamp = *(int*)(p + offStamp);
            if (stamp != lastStamp)
            {
                lastStamp = stamp;
                added.Clear();
                rebuilds++;
                Inject(__instance, p, __1, __2);
            }
            if (added.Contains(__0)) { skipped++; return false; }
            offers++;
        }
        catch (Exception e) { lastNote = e.Message; }
        return true;
    }

    static void Inject(StaticColliderPool pool, byte* p, Vector3 centre0, int prevStamp)
    {
        int n = *(int*)(p + offRecordCount);
        byte* arr = *(byte**)(p + offRecords);
        if (arr == null) return;
        byte* data = arr + 0x20;
        float range = *(float*)(p + offRange) + Margin;
        for (int k = 1; k < 4; k++)
        {
            var rider = sessionGet.Invoke(null, new object[] { k });
            if (rider == null) continue;
            var pos = rootPos.Invoke(physField.GetValue(rider), null) as Vector3?;
            if (pos == null) continue;
            var c = pos.Value;
            if ((c - centre0).sqrMagnitude < 1f) continue;
            for (int i = 0; i < n; i++)
            {
                if (added.Contains(i)) continue;
                byte* rec = data + (long)i * stride;
                var rp = *(Vector3*)(rec + offPos);
                float rr = *(float*)(rec + offRadius);
                if ((rp - c).magnitude - rr > range) continue;
                int before = *(int*)(p + offCount);
                injecting = true;
                try { pool.rkk(i, c, prevStamp); }
                finally { injecting = false; }
                if (*(int*)(p + offCount) > before) { added.Add(i); injected++; }
            }
        }
    }

    public static void PostStep(StaticColliderPool __instance)
    {
        try
        {
            byte* p = (byte*)__instance.Pointer;
            int count = *(int*)(p + offCount);
            if (count > maxCount) maxCount = count;
            if (count > 1024) overCap++;
            byte* list = *(byte**)(p + offList);
            if (list == null) return;
            int* items = (int*)(list + 0x20);
            var seen = new HashSet<int>();
            for (int i = 0; i < count; i++) if (!seen.Add(items[i])) { dupLists++; break; }
        }
        catch (Exception e) { lastNote = e.Message; }
    }

    public static void Run(StringBuilder o)
    {
        var h = new Harmony("probe.propsinj");
        if (Mode == "off") { h.UnpatchSelf(); Api.Store.Remove(Key); o.AppendLine("props injection off"); return; }
        if (Api.Store.TryGetValue(Key, out var s)) { o.Append(((Func<string>)s)()); return; }
        var t = typeof(StaticColliderPool);
        var klass = Il2CppClassPointerStore<StaticColliderPool>.NativeClassPtr;
        offStamp = Off(klass, "bisq"); offCount = Off(klass, "bisg"); offRange = Off(klass, "bisl");
        offRecords = Off(klass, "birm"); offRecordCount = Off(klass, "biro"); offList = Off(klass, "bise");
        var rklass = Il2CppClassPointerStore<StaticColliderPool.Record>.NativeClassPtr;
        uint align = 0;
        stride = IL2CPP.il2cpp_class_value_size(rklass, ref align);
        offPos = Off(rklass, "position") - 0x10; offRadius = Off(rklass, "boundingRadius") - 0x10;
        o.AppendLine($"pool fields: stamp 0x{offStamp:X} count 0x{offCount:X} range 0x{offRange:X} records 0x{offRecords:X} n 0x{offRecordCount:X} list 0x{offList:X}; record stride 0x{stride:X}, position +0x{offPos:X}, radius +0x{offRadius:X}");
        var pool = UnityEngine.Object.FindObjectOfType<StaticColliderPool>();
        if (pool == null) { o.AppendLine("no pool"); return; }
        // Check the raw layout against Il2CppInterop's view of record 0 and 100.
        byte* data = *(byte**)((byte*)pool.Pointer + offRecords) + 0x20;
        foreach (int i in new[] { 0, 100 })
        {
            var r = pool.birm[i];
            var raw = *(Vector3*)(data + (long)i * stride + offPos);
            o.AppendLine($"record {i}: interop {r.position} r {r.boundingRadius:F2}; raw {raw} r {*(float*)(data + (long)i * stride + offRadius):F2}");
        }
        var rkk = AccessTools.Method(t, "rkk");
        o.AppendLine("rkk: " + rkk + " (" + string.Join(", ", Array.ConvertAll(rkk.GetParameters(), q => q.ParameterType.Name)) + ")");
        var rki = AccessTools.Method(t, "rki");
        o.AppendLine("rki: " + rki + " (" + string.Join(", ", Array.ConvertAll(rki.GetParameters(), q => q.ParameterType.Name)) + ")");
        Type session = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) if (a.GetName().Name == "JibbersSplitscreen") session = a.GetType("JibbersSplitscreen.Session");
        sessionGet = session.GetMethod("Get", BindingFlags.NonPublic | BindingFlags.Static);
        var riderType = session.GetNestedType("Rider", BindingFlags.NonPublic);
        physField = riderType.GetField("Phys", BindingFlags.NonPublic | BindingFlags.Instance);
        rootPos = physField.FieldType.GetMethod("RootPosition");
        h.Patch(rkk, prefix: new HarmonyMethod(typeof(Script).GetMethod(nameof(Pre))));
        h.Patch(rki, postfix: new HarmonyMethod(typeof(Script).GetMethod(nameof(PostStep))));
        Api.Store[Key] = (Func<string>)Report;
        o.AppendLine("props injection on; run again for counters");
    }

    static string Report()
    {
        var r = $"{rebuilds} rebuilds: {injected} records offered for players 2-4 and taken, {skipped} of player 1's offers skipped as already taken, {offers} other offers; most gathered {maxCount}, over 1024 {overCap} times; gathered lists with a duplicate {dupLists}{(lastNote != "" ? "; error: " + lastNote : "")}\n";
        rebuilds = injected = skipped = offers = dupLists = overCap = maxCount = 0;
        return r;
    }
}
