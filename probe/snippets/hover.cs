// Which spawn marker a rider's selector is pointing at (yrh, an index into the spawn list yqu), and the markers
// nearest the whole screen's centre and nearest the centre of that rider's view.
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
        var get = session.GetMethod("Get", NS);
        var screenCenter = new Vector2(Screen.width / 2f, Screen.height / 2f);
        for (int k = 0; k < 4; k++)
        {
            var r = get.Invoke(null, new object[] { k });
            if (r == null) continue;
            var s = r.GetType().GetField("Spawner", NI).GetValue(r) as RagdollSpawner;
            var cam = r.GetType().GetField("Camera", NI).GetValue(r) as Camera;
            if (s == null || cam == null || !s.yrf) continue;
            var view = cam.pixelRect.center;
            var list = s.yqu;
            o.AppendLine($"== player {k + 1}: chosen={(s.yre == null ? "null" : s.yre.name)} view centre={view} screen centre={screenCenter}");
            foreach (var p in typeof(RagdollSpawner).GetProperties(NI))
            {
                if (p.GetIndexParameters().Length > 0 || p.GetMethod == null) continue;
                var t = p.PropertyType;
                if (!(t.IsPrimitive || t == typeof(Vector2) || t == typeof(Vector3) || t == typeof(Jibbers.MapTools.SpawnPointData) || t == typeof(SpawnPointMenu))) continue;
                object v = null; try { v = p.GetValue(s); } catch { continue; }
                string shown = v is Jibbers.MapTools.SpawnPointData d ? d.name : v is SpawnPointMenu m ? m.name + "@" + m.transform.Cast<RectTransform>().position : v?.ToString() ?? "null";
                o.AppendLine($"  {p.Name} ({t.Name}) = {shown}");
            }
            if (list == null) continue;
            int bestView = -1, bestScreen = -1; float dView = float.MaxValue, dScreen = float.MaxValue;
            for (int i = 0; i < list.Length; i++)
            {
                var sp = cam.WorldToScreenPoint(list[i].position);
                if (sp.z <= 0) continue;
                var p = new Vector2(sp.x, sp.y);
                float a = (p - view).sqrMagnitude, b = (p - screenCenter).sqrMagnitude;
                if (a < dView) { dView = a; bestView = i; }
                if (b < dScreen) { dScreen = b; bestScreen = i; }
            }
            o.AppendLine($"  nearest the view centre: [{bestView}] {(bestView >= 0 ? list[bestView].name : "-")} ({Mathf.Sqrt(dView):F0} px)");
            o.AppendLine($"  nearest the screen centre: [{bestScreen}] {(bestScreen >= 0 ? list[bestScreen].name : "-")} ({Mathf.Sqrt(dScreen):F0} px)");
        }
    }
}
