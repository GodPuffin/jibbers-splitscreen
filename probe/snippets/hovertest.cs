// Where the spawn selector's hover check (RagdollSpawner.ftn in build 27195833, called from LateUpdate) looks: one of
// a rider's markers is put at the centre of their view, then at the centre of the screen, then far away, and ftn is
// called each time; what it returns and what changes on the spawner and the marker is listed. The next LateUpdate puts
// the marker back where the game wants it.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    const BindingFlags NS = BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Public;
    const BindingFlags NI = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly;

    static bool Simple(Type t) => t.IsPrimitive || t == typeof(Vector2) || t == typeof(Vector3) || t == typeof(string) || t.IsEnum;

    static Dictionary<string, string> Snap(object o, Type t)
    {
        var d = new Dictionary<string, string>();
        foreach (var p in t.GetProperties(NI))
        {
            if (p.GetMethod == null || p.GetIndexParameters().Length > 0) continue;
            bool unity = typeof(UnityEngine.Object).IsAssignableFrom(p.PropertyType);
            if (!unity && !Simple(p.PropertyType)) continue;
            if (p.PropertyType == typeof(string) && p.Name == "yrl") continue;
            try
            {
                var v = p.GetValue(o);
                d[p.Name] = v == null ? "null" : v is UnityEngine.Object u ? u.name + "#" + u.GetInstanceID() : v.ToString();
            }
            catch { d[p.Name] = "?"; }
        }
        return d;
    }

    static string Diff(Dictionary<string, string> a, Dictionary<string, string> b) =>
        string.Join(", ", b.Where(kv => !a.TryGetValue(kv.Key, out var v) || v != kv.Value).Select(kv => $"{kv.Key}: {(a.TryGetValue(kv.Key, out var v) ? v : "-")} -> {kv.Value}"));

    public static void Run(StringBuilder o)
    {
        foreach (var m in typeof(RagdollSpawner).GetMethods(NI).Where(x => x.Name == "ftn" || x.Name == "ftg"))
            o.AppendLine($"{m.ReturnType.Name} {m.Name}({string.Join(",", m.GetParameters().Select(p => p.ParameterType.Name + " " + p.Name))})");
        var ftn = typeof(RagdollSpawner).GetMethod("ftn", NI);
        var session = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("JibbersSplitscreen.Session")).FirstOrDefault(t => t != null);
        var get = session.GetMethod("Get", NS);
        foreach (int k in new[] { 1, 0 })
        {
            object r;
            try { r = get.Invoke(null, new object[] { k }); } catch { r = null; }
            if (r == null) continue;
            var s = r.GetType().GetField("Spawner", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(r) as RagdollSpawner;
            var cam = r.GetType().GetField("Camera", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(r) as Camera;
            if (s == null || cam == null) continue;
            SpawnPointMenu marker = null;
            string markerName = null;
            foreach (var kv in s.yrd) { if (kv.Value != null && kv.Value.gameObject.activeInHierarchy) { marker = kv.Value; markerName = kv.Key.name; break; } }
            if (marker == null) { o.AppendLine($"player {k + 1}: no active marker"); continue; }
            var mt = marker.transform;
            var keep = mt.position;
            var containerPos = s.yrc != null ? s.yrc.position : Vector3.zero;
            o.AppendLine($"== player {k + 1}: marker '{markerName}' at {keep}; view centre {cam.pixelRect.center}; screen centre ({Screen.width / 2f}, {Screen.height / 2f}); container at {containerPos}; canvas scale {s.spawnPointCanvas?.scaleFactor}");
            var tests = new (string name, Vector2 at)[]
            {
                ("view centre", cam.pixelRect.center),
                ("screen centre", new Vector2(Screen.width / 2f, Screen.height / 2f)),
                ("far", new Vector2(40, 40)),
                ("view centre again", cam.pixelRect.center),
            };
            foreach (var (name, at) in tests)
            {
                var before = Snap(s, typeof(RagdollSpawner));
                var mBefore = Snap(marker, typeof(SpawnPointMenu));
                mt.position = new Vector3(at.x, at.y, keep.z);
                object ret;
                try { ret = ftn.Invoke(s, null); } catch (Exception e) { ret = "threw " + (e.InnerException ?? e).Message; }
                var after = Snap(s, typeof(RagdollSpawner));
                var mAfter = Snap(marker, typeof(SpawnPointMenu));
                o.AppendLine($"  at {name} {at}: ftn() = {ret ?? "void"}; spawner [{Diff(before, after)}]; marker [{Diff(mBefore, mAfter)}]; marker now bhwv={marker.bhwv}");
            }
            mt.position = keep;
        }
    }
}
