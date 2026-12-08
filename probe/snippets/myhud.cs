// The mod's per-player HUD (SplitscreenHUD) and the game's speed and spawn point displays, active or not.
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
        var comps = t.GetComponents(Il2CppType.Of<Component>()).Select(c => c.GetIl2CppType().Name).Where(n => n != "Transform" && n != "RectTransform" && n != "CanvasRenderer").ToArray();
        string text = "";
        var tmp = t.GetComponent(Il2CppType.Of<TMPro.TMP_Text>());
        if (tmp != null) { var x = tmp.Cast<TMPro.TMP_Text>(); text = $" text=\"{x.text?.Replace("\n", "\\n")}\" size={x.fontSize} color={x.color} alpha={x.alpha}"; }
        string rect = "";
        var rt = t.GetComponent(Il2CppType.Of<RectTransform>());
        if (rt != null) { var r = rt.Cast<RectTransform>(); rect = $" anchor=({r.anchorMin.x:F2},{r.anchorMin.y:F2})-({r.anchorMax.x:F2},{r.anchorMax.y:F2}) pivot={r.pivot} pos={r.anchoredPosition} size={r.sizeDelta} scale={r.localScale} world={r.position}"; }
        var cg = t.GetComponent(Il2CppType.Of<CanvasGroup>());
        string group = cg != null ? $" groupAlpha={cg.Cast<CanvasGroup>().alpha}" : "";
        o.AppendLine(new string(' ', depth * 2) + (t.gameObject.activeSelf ? "" : "(off) ") + t.name + " [" + string.Join(",", comps) + "]" + text + rect + group);
        if (depth >= maxDepth) { if (t.childCount > 0) o.AppendLine(new string(' ', depth * 2 + 2) + $"... {t.childCount} children"); return; }
        for (int i = 0; i < t.childCount; i++) Dump(o, t.GetChild(i), depth + 1, maxDepth);
    }

    public static void Run(StringBuilder o)
    {
        o.AppendLine($"screen {Screen.width}x{Screen.height}");
        var mine = GameObject.Find("SplitscreenHUD");
        if (mine == null) o.AppendLine("no SplitscreenHUD");
        else
        {
            var c = mine.GetComponent(Il2CppType.Of<Canvas>()).Cast<Canvas>();
            o.AppendLine($"== SplitscreenHUD active={mine.activeInHierarchy} enabled={c.enabled} mode={c.renderMode} sort={c.sortingOrder} scale={c.scaleFactor}");
            Dump(o, mine.transform, 0, 6);
        }
        foreach (var name in new[] { "Speed", "SpawnpointHUD", "InGameOverlay" })
            foreach (var t in H.All<RectTransform>().Where(x => x.name == name))
                o.AppendLine($"== game {H.Path(t)} activeSelf={t.gameObject.activeSelf} inHierarchy={t.gameObject.activeInHierarchy} scale={t.localScale}");
    }
}
