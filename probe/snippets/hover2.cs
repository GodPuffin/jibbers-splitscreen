// The fields of player 2's spawn markers that differ between markers (a hover or highlight flag would), for the
// markers nearest the centre of player 2's view and nearest the centre of the whole screen.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        const BindingFlags NS = BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Public;
        const BindingFlags NI = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly;
        var session = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("JibbersSplitscreen.Session")).FirstOrDefault(t => t != null);
        var r = session.GetMethod("Get", NS).Invoke(null, new object[] { 1 });
        var s = r.GetType().GetField("Spawner", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(r) as RagdollSpawner;
        var cam = r.GetType().GetField("Camera", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(r) as Camera;
        var view = cam.pixelRect.center;
        var screen = new Vector2(Screen.width / 2f, Screen.height / 2f);
        var props = typeof(SpawnPointMenu).GetProperties(NI).Where(p => p.GetMethod != null && p.GetIndexParameters().Length == 0 && (p.PropertyType.IsPrimitive || p.PropertyType == typeof(Vector2) || p.PropertyType == typeof(Vector3) || p.PropertyType == typeof(Color))).ToArray();
        var rows = new List<(string name, float dView, float dScreen, string[] vals)>();
        foreach (var kv in s.yrd)
        {
            var m = kv.Value;
            if (m == null || !m.gameObject.activeInHierarchy) continue;
            var p = (Vector2)m.transform.position;
            var vals = props.Select(x => { try { return x.GetValue(m)?.ToString() ?? "null"; } catch { return "?"; } }).ToList();
            var rt = m.transform.Cast<RectTransform>();
            string kids = "";
            for (int i = 0; i < rt.childCount; i++) { var c = rt.GetChild(i).Cast<RectTransform>(); kids += $"{c.name}:{c.localScale.x:F2}/{c.sizeDelta.x:F0}/{(c.gameObject.activeSelf ? 1 : 0)} "; }
            vals.Add($"scale={rt.localScale.x:F2} size={rt.sizeDelta.x:F0} kids[{kids}]");
            rows.Add((kv.Key.name, (p - view).magnitude, (p - screen).magnitude, vals.ToArray()));
        }
        o.AppendLine("fields: " + string.Join(", ", props.Select(p => p.Name)));
        // Only the fields whose values differ between markers.
        var differing = Enumerable.Range(0, props.Length).Where(i => rows.Select(x => x.vals[i]).Distinct().Count() > 1).ToArray();
        o.AppendLine("differing: " + string.Join(", ", differing.Select(i => props[i].Name)));
        foreach (var row in rows.OrderBy(x => Math.Min(x.dView, x.dScreen)).Take(8))
            o.AppendLine($"  {row.name,-24} view {row.dView,5:F0}px screen {row.dScreen,5:F0}px  " + string.Join("  ", differing.Select(i => props[i].Name + "=" + row.vals[i])) + "  " + row.vals[props.Length]);
    }
}
