// The drone's on-screen parts: active UI objects near the screen centre or named like a crosshair, and the drone
// HUD canvases, to find what draws the "-+-" in the middle of the screen during the spawn selector.
using System;
using System.Linq;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        var center = new Vector2(Screen.width / 2f, Screen.height / 2f);
        foreach (var rt in H.All<RectTransform>())
        {
            if (!rt.gameObject.activeInHierarchy) continue;
            var n = rt.name.ToLowerInvariant();
            bool named = n.Contains("cross") || n.Contains("reticle") || n.Contains("aim") || n.Contains("center") || n.Contains("drone") || n.Contains("selector");
            var p = (Vector2)rt.position;
            bool near = (p - center).sqrMagnitude < 40 * 40 && rt.rect.width < 200 && rt.rect.height < 200;
            if (!named && !near) continue;
            var comps = rt.GetComponents(Il2CppType.Of<Component>()).Select(c => c.GetIl2CppType().Name).Where(x => x != "RectTransform" && x != "CanvasRenderer");
            var canvas = rt.GetComponentInParent(Il2CppType.Of<Canvas>())?.Cast<Canvas>();
            o.AppendLine($"{H.Path(rt)} [{string.Join(",", comps)}] pos={p} size={rt.rect.size} canvas={(canvas == null ? "-" : canvas.rootCanvas.name + " " + canvas.rootCanvas.renderMode + " cam=" + (canvas.rootCanvas.worldCamera == null ? "null" : canvas.rootCanvas.worldCamera.name))}");
        }
        foreach (var d in H.All<Drone>())
        {
            o.AppendLine($"drone {H.Path(d.transform)} enabled={d.enabled}");
            foreach (var c in d.GetComponentsInChildren(Il2CppType.Of<Canvas>(), true))
            {
                var cv = c.Cast<Canvas>();
                o.AppendLine($"  canvas {H.Path(cv.transform)} mode={cv.renderMode} cam={(cv.worldCamera == null ? "null" : cv.worldCamera.name)} active={cv.isActiveAndEnabled}");
            }
        }
    }
}
