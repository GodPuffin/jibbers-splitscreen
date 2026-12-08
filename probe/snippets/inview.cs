// Every spawn marker (SpawnPointMenu) in the scene drawn inside player 1's part of the screen: its canvas, whether it
// shows, where player 1's camera would put its spawn point, and whether player 1's spawner lists it.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;
using UnityEngine.UI;

public static class Script
{
    const BindingFlags NS = BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Public;

    static string Path(Transform t)
    {
        var s = t.name;
        for (var x = t.parent; x != null; x = x.parent) s = x.name + "/" + s;
        return s;
    }

    public static void Run(StringBuilder o)
    {
        var session = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("JibbersSplitscreen.Session")).FirstOrDefault(t => t != null);
        var r = session.GetMethod("Get", NS).Invoke(null, new object[] { 0 });
        var s = r.GetType().GetField("Spawner", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(r) as RagdollSpawner;
        var cam = r.GetType().GetField("Camera", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(r) as Camera;
        var rect = cam.pixelRect;
        var listed = new Dictionary<IntPtr, string>();
        foreach (var kv in s.yrd) if (kv.Value != null) listed[kv.Value.Pointer] = kv.Key.name;
        var dataOf = new Dictionary<IntPtr, Jibbers.MapTools.SpawnPointData>();
        foreach (var kv in s.yrd) if (kv.Value != null) dataOf[kv.Value.Pointer] = kv.Key;
        o.AppendLine($"player 1 camera {Path(cam.transform)} pixelRect {rect}, at {cam.transform.position} looking {cam.transform.forward}; listed markers {listed.Count}");
        var all = UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<SpawnPointMenu>(), true);
        int inView = 0;
        foreach (var x in all)
        {
            var m = x.Cast<SpawnPointMenu>();
            var p = (Vector2)m.transform.position;
            if (!rect.Contains(p)) continue;
            inView++;
            var canvas = m.GetComponentInParent(Il2CppType.Of<Canvas>(), true)?.Cast<Canvas>();
            string proj = "";
            if (dataOf.TryGetValue(m.Pointer, out var d)) { var sp = cam.WorldToScreenPoint(d.position); proj = $" spawn->P1 screen ({sp.x:F0},{sp.y:F0},z{sp.z:F0})"; }
            o.AppendLine($"  {(listed.TryGetValue(m.Pointer, out var n) ? n : "(not P1's)"),-22} at ({p.x:F0},{p.y:F0}) active={m.gameObject.activeInHierarchy} canvas={(canvas != null ? Path(canvas.transform) + (canvas.enabled ? "" : " (disabled)") : "none")}{proj}");
        }
        o.AppendLine($"{inView} of {all.Length} markers are drawn inside player 1's view");
    }
}
