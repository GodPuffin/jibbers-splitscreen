// Checks the new build: player 2's ski texture, the per-player trick announcer copies (active, owned, position), the
// game's own (scale), and every text mentioning "trick" (a settings toggle for the "trick-tracker" global).
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using SplitProbe;
using TMPro;
using UnityEngine;

public static class Script
{
    static string PathOf(Transform p) { string path = p.name; while (p.parent != null) { p = p.parent; path = p.name + "/" + path; } return path; }

    public static void Run(StringBuilder o)
    {
        foreach (var name in new[] { "Bodies/SkiCharacter(Clone)/LeftSki/Mesh", "Bodies/SkiCharacter(P2)/LeftSki/Mesh" })
        {
            var r = GameObject.Find(name)?.GetComponent<Renderer>();
            var m = r?.sharedMaterial;
            var t = m == null ? null : m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : m.mainTexture;
            o.AppendLine($"{name}: {(m != null ? m.name : "?")} [{(t != null ? t.name : "-")}]");
        }
        var mod = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "JibbersSplitscreen");
        var router = mod?.GetType("JibbersSplitscreen.InputRouter");
        var owner = router?.GetField("owner", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null) as System.Collections.Generic.Dictionary<IntPtr, int>;
        foreach (var rt in UnityEngine.Object.FindObjectsOfType<RectTransform>(true))
        {
            if (rt.name != "TrickTracker") continue;
            var comps = rt.GetComponents<MonoBehaviour>().Select(c => $"{c.GetIl2CppType().Name}{(owner != null && owner.TryGetValue(c.Pointer, out int k) ? "@P" + (k + 1) : "")}");
            o.AppendLine($"{PathOf(rt)} active {rt.gameObject.activeSelf} scale {rt.localScale} pos {rt.anchoredPosition} [{string.Join(",", comps)}]");
        }
        foreach (var t in UnityEngine.Object.FindObjectsOfType<TMP_Text>(true))
        {
            var s = t.text ?? "";
            if (s.IndexOf("trick", StringComparison.OrdinalIgnoreCase) >= 0 && !PathOf(t.transform).Contains("MissionHud") && !PathOf(t.transform).Contains("TrickTracker"))
                o.AppendLine($"text {PathOf(t.transform)} '{s.Replace("\n", " ").Substring(0, Math.Min(80, s.Length))}'");
        }
    }
}
