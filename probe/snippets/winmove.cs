// Can the snow painter's window be centred elsewhere? Wraps TerrainPainter.LateUpdate: the prefix moves the camera it
// follows (wet) to player K's root, the postfix puts it back, so nothing renders from there. Logs the window origin and
// player K's cell for 3 s, then removes the patch (Mode "off" removes it at once).
using System;
using System.Reflection;
using System.Text;
using HarmonyLib;
using SplitProbe;
using UnityEngine;

public static class Script
{
    const int K = 1;
    static Vector3 saved;
    static bool moved;
    static Vector3 target;

    public static void Pre(TerrainPainter __instance)
    {
        var cam = __instance.wet;
        if (cam == null) return;
        var t = cam.transform;
        saved = t.position;
        t.position = target;
        moved = true;
    }

    public static void Post(TerrainPainter __instance)
    {
        if (!moved) return;
        moved = false;
        __instance.wet.transform.position = saved;
    }

    public static void Run(StringBuilder o)
    {
        Type session = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) if (a.GetName().Name == "JibbersSplitscreen") session = a.GetType("JibbersSplitscreen.Session");
        var rk = session.GetMethod("Get", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { K });
        var phys = rk.GetType().GetField("Phys", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(rk);
        target = ((Vector3?)phys.GetType().GetMethod("RootPosition").Invoke(phys, null)).Value;
        var tp = TerrainPainter._wcx_k__BackingField;
        o.AppendLine($"before: window origin {tp.wdx}, camera {tp.wet.transform.position}; player {K + 1} at {target}, cell ({Mathf.FloorToInt(target.x / 16)}, {Mathf.FloorToInt(target.z / 16)})");
        var h = new Harmony("probe.winmove");
        var lu = typeof(TerrainPainter).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        h.Patch(lu, prefix: new HarmonyMethod(typeof(Script).GetMethod(nameof(Pre))), postfix: new HarmonyMethod(typeof(Script).GetMethod(nameof(Post))));
        var log = BepInEx.Logging.Logger.CreateLogSource("winmove");
        float start = Time.realtimeSinceStartup, next = start + 0.5f;
        Api.Frame["winmove"] = () =>
        {
            float t = Time.realtimeSinceStartup;
            if (t < next) return;
            next += 0.5f;
            int resident = 0;
            var map = tp.wdo;
            for (int i = 0; i < map.Length; i++) if (map[i] >= 0) resident++;
            log.LogInfo($"t {t - start:F1}: window origin {tp.wdx}, {resident} cells with a tile, focus {tp.wec}, camera {tp.wet.transform.position}");
            if (t - start < 3) return;
            Api.Frame.Remove("winmove");
            h.UnpatchSelf();
            log.LogInfo("patch removed");
        };
    }
}
