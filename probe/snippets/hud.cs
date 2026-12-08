// The in-game HUD: every active canvas with its objects and texts (to find the speed and spawn point displays), the
// Shapes-drawn HUDs, the drones and the spawn point menu.
using System;
using System.Linq;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static void Dump(StringBuilder o, Transform t, int depth, int maxDepth)
    {
        if (!t.gameObject.activeInHierarchy) return;
        var comps = t.GetComponents(Il2CppType.Of<Component>()).Select(c => c.GetIl2CppType().Name).Where(n => n != "Transform" && n != "RectTransform" && n != "CanvasRenderer").ToArray();
        string text = "";
        var tmp = t.GetComponent(Il2CppType.Of<TMPro.TMP_Text>());
        if (tmp != null) text = " text=\"" + tmp.Cast<TMPro.TMP_Text>().text?.Replace("\n", "\\n") + "\"";
        string rect = "";
        var rt = t.GetComponent(Il2CppType.Of<RectTransform>());
        if (rt != null) { var r = rt.Cast<RectTransform>(); rect = $" anchor=({r.anchorMin.x:F2},{r.anchorMin.y:F2})-({r.anchorMax.x:F2},{r.anchorMax.y:F2}) pos={r.anchoredPosition} size={r.sizeDelta}"; }
        o.AppendLine(new string(' ', depth * 2) + t.name + " [" + string.Join(",", comps) + "]" + text + rect);
        if (depth >= maxDepth) { if (t.childCount > 0) o.AppendLine(new string(' ', depth * 2 + 2) + $"... {t.childCount} children"); return; }
        for (int i = 0; i < t.childCount; i++) Dump(o, t.GetChild(i), depth + 1, maxDepth);
    }

    public static void Run(StringBuilder o)
    {
        int maxDepth = Api.Store.TryGetValue("hud.depth", out var d) ? (int)d : 5;
        foreach (var c in H.All<Canvas>())
        {
            if (!c.isRootCanvas || !c.isActiveAndEnabled) continue;
            o.AppendLine($"== canvas {H.Path(c.transform)} mode={c.renderMode} cam={(c.worldCamera == null ? "null" : c.worldCamera.name)} sort={c.sortingOrder} scale={c.scaleFactor}");
            Dump(o, c.transform, 0, maxDepth);
        }
        o.AppendLine("== Shapes drawers");
        foreach (var x in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<MonoBehaviour>()))
        {
            var t = x.GetIl2CppType();
            for (var b = t; b != null; b = b.BaseType)
                if (b.Name == "ImmediateModeShapeDrawer") { o.AppendLine($"  {t.Name} at {H.Path(x.Cast<Component>().transform)} enabled={x.Cast<Behaviour>().enabled}"); break; }
        }
        o.AppendLine("== drones: " + string.Join(", ", H.All<Drone>().Select(x => H.Path(x.transform) + (x.enabled ? "" : " (off)"))));
        o.AppendLine("   Drone.zkq=" + H.Fmt(Drone.zkq) + " zkn=" + Drone.zkn?.Count + " zks=" + Drone.zks + " zkt=" + Drone.zkt + " zku=" + Drone.zku + " zkv=" + Drone.zkv);
        foreach (var m in H.AllAssets<SpawnPointMenu>()) o.AppendLine("== SpawnPointMenu " + H.Path(m.transform) + " active=" + m.isActiveAndEnabled);
    }
}
