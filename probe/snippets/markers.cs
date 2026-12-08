// Each rider's visible spawn markers: where the marker is drawn on screen versus where its spawn point projects
// through that rider's camera. Matching numbers mean the markers sit on their spawn points in that player's view.
using System;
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
        const BindingFlags NI = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public;
        var session = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("JibbersSplitscreen.Session")).FirstOrDefault(t => t != null);
        if (session == null) { o.AppendLine("no mod"); return; }
        var get = session.GetMethod("Get", NS);
        var posProps = typeof(Jibbers.MapTools.SpawnPointData).GetProperties(NI).Where(p => p.PropertyType == typeof(Vector3)).ToArray();
        o.AppendLine("SpawnPointData Vector3s: " + string.Join(", ", posProps.Select(p => p.Name)));
        o.AppendLine($"screen {Screen.width}x{Screen.height}");
        for (int k = 0; k < 4; k++)
        {
            var r = get.Invoke(null, new object[] { k });
            if (r == null) continue;
            var spawner = r.GetType().GetField("Spawner", NI).GetValue(r) as RagdollSpawner;
            var cam = r.GetType().GetField("Camera", NI).GetValue(r) as Camera;
            if (spawner == null || cam == null) continue;
            o.AppendLine($"== player {k + 1}: in selector={spawner.yrf} camera rect={cam.rect} pixelRect={cam.pixelRect} canvas={H.Fmt(spawner.spawnPointCanvas)} enabled={spawner.spawnPointCanvas?.enabled}");
            var d = spawner.yrd;
            if (d == null) continue;
            int shown = 0;
            foreach (var kv in d)
            {
                var m = kv.Value;
                if (m == null || !m.gameObject.activeInHierarchy) continue;
                var rt = m.transform.Cast<RectTransform>();
                string proj = "";
                foreach (var p in posProps)
                {
                    var w = (Vector3)p.GetValue(kv.Key);
                    var sp = cam.WorldToScreenPoint(w);
                    proj += $" {p.Name}->screen({sp.x:F0},{sp.y:F0},z{sp.z:F0})";
                }
                o.AppendLine($"  marker drawn at ({rt.position.x:F0},{rt.position.y:F0}) anchored={rt.anchoredPosition}{proj}");
                if (++shown >= 6) break;
            }
            o.AppendLine($"  {shown} visible markers listed");
        }
    }
}
