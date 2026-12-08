// Each rider's spawn selector state: the object fields of their RagdollSpawner (which canvas, crosshair, camera and
// follow cam it refers to, by path), its value fields, and the markers nearest the centre of their view with the
// SpawnPointMenu value fields (a hover flag would differ). Plus the reference statics of RagdollSpawner, FollowCam
// and Drone. Reads only.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using SplitProbe;
using UnityEngine;

public static class Script
{
    const BindingFlags NS = BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Public;
    const BindingFlags NI = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly;
    const BindingFlags SD = BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly;

    static string Path(Transform t)
    {
        if (t == null) return "null";
        var parts = new List<string>();
        for (var x = t; x != null && parts.Count < 6; x = x.parent) parts.Insert(0, x.name);
        return string.Join("/", parts);
    }

    static string Describe(object v)
    {
        if (v == null) return "null";
        if (v is Component c) { try { return $"{Path(c.transform)} #{c.GetInstanceID()}"; } catch { return "(destroyed)"; } }
        if (v is GameObject g) { try { return $"{Path(g.transform)} #{g.GetInstanceID()}"; } catch { return "(destroyed)"; } }
        return v.ToString();
    }

    static bool Simple(Type t) => t.IsPrimitive || t == typeof(Vector2) || t == typeof(Vector3) || t == typeof(Quaternion) || t == typeof(Rect) || t == typeof(string) || t.IsEnum;

    static void DumpFields(StringBuilder o, Type type, object inst, string indent)
    {
        foreach (var p in type.GetProperties(inst == null ? SD : NI))
        {
            if (p.GetMethod == null || p.GetIndexParameters().Length > 0) continue;
            var pt = p.PropertyType;
            bool unity = typeof(UnityEngine.Object).IsAssignableFrom(pt);
            if (!unity && !Simple(pt)) continue;
            object v;
            try { v = p.GetValue(inst); } catch (Exception e) { v = "? " + e.GetType().Name; }
            o.AppendLine($"{indent}{p.Name} : {pt.Name} = {Describe(v)}");
        }
    }

    public static void Run(StringBuilder o)
    {
        var session = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("JibbersSplitscreen.Session")).FirstOrDefault(t => t != null);
        var get = session.GetMethod("Get", NS);
        o.AppendLine($"screen {Screen.width}x{Screen.height}");
        for (int k = 0; k < 4; k++)
        {
            object r;
            try { r = get.Invoke(null, new object[] { k }); } catch { r = null; }
            if (r == null) continue;
            var s = r.GetType().GetField("Spawner", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(r) as RagdollSpawner;
            var cam = r.GetType().GetField("Camera", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(r) as Camera;
            o.AppendLine($"== player {k + 1}: spawner {Describe(s)}, camera {Describe(cam)} rect {cam?.pixelRect}");
            if (s == null) continue;
            DumpFields(o, typeof(RagdollSpawner), s, "  ");
            // Markers nearest the centre of this rider's view, with their value fields.
            var view = cam != null ? cam.pixelRect.center : new Vector2(Screen.width / 2f, Screen.height / 2f);
            var props = typeof(SpawnPointMenu).GetProperties(NI).Where(p => p.GetMethod != null && p.GetIndexParameters().Length == 0 && Simple(p.PropertyType)).ToArray();
            var rows = new List<(float d, string line)>();
            try
            {
                foreach (var kv in s.yrd)
                {
                    var m = kv.Value;
                    if (m == null || !m.gameObject.activeInHierarchy) continue;
                    var pos = (Vector2)m.transform.position;
                    var rt = m.transform.Cast<RectTransform>();
                    string vals = string.Join(" ", props.Select(x => { try { return x.Name + "=" + x.GetValue(m); } catch { return x.Name + "=?"; } }));
                    rows.Add(((pos - view).magnitude, $"    {kv.Key.name,-22} at {pos} d={(pos - view).magnitude:F0} size={rt.sizeDelta} {vals} canvas={Describe(m.transform.root)}"));
                }
            }
            catch (Exception e) { o.AppendLine("  markers: " + e.Message); }
            o.AppendLine($"  {rows.Count} active markers; nearest to view centre {view}:");
            foreach (var row in rows.OrderBy(x => x.d).Take(4)) o.AppendLine(row.line);
        }
        foreach (var t in new[] { typeof(RagdollSpawner), typeof(FollowCam), typeof(Drone) })
        {
            o.AppendLine($"== statics of {t.Name}");
            DumpFields(o, t, null, "  ");
        }
    }
}
