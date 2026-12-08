// The PLAY menu's buttons: click actions, and the navigation rows of their list.
using System;
using System.Linq;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static string Act(Il2CppSystem.Delegate d)
    {
        if (d == null) return "null";
        try { return d.Method?.DeclaringType?.FullName + "." + d.Method?.Name + " ptr=" + d.Pointer.ToString("X"); } catch (Exception e) { return "<" + e.GetType().Name + ">"; }
    }

    public static void Run(StringBuilder o)
    {
        foreach (var vl in H.AllAssets<VerticalList>())
        {
            if (!H.Alive(vl) || vl.name != "VList" || !H.Path(vl.transform).Contains("PlayMenu")) continue;
            o.AppendLine("list " + H.Path(vl.transform) + " active=" + vl.isActiveAndEnabled);
            for (int i = 0; i < vl.transform.childCount; i++)
            {
                var c = vl.transform.GetChild(i);
                var b = c.GetComponent<Button>();
                var lab = c.Find("LabelText")?.GetComponent<TMPro.TMP_Text>();
                var rt = c.GetComponent<RectTransform>();
                o.AppendLine($"  [{i}] {c.name} active={c.gameObject.activeSelf} click={Act(b?.bdvf)} label='{lab?.text}' bdvi={H.Path(b?.bdvi?.transform)} pos={rt.anchoredPosition} size={rt.sizeDelta}");
            }
            var rows = vl.bdxm;
            o.AppendLine("  nav rows: " + (rows == null ? "null" : rows.Count.ToString()));
            if (rows != null) for (int i = 0; i < rows.Count; i++) { var r = rows[i]; o.AppendLine($"    row {i}: " + (r == null ? "null" : string.Join(", ", Enumerable.Range(0, r.Count).Select(j => r[j] == null ? "null" : r[j].name)))); }
        }
        var mod = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "JibbersSplitscreen");
        foreach (var m in HarmonyLib.Harmony.GetAllPatchedMethods())
        {
            var info = HarmonyLib.Harmony.GetPatchInfo(m);
            if (info.Prefixes.Any(p => p.PatchMethod.Name == "OnPlay")) o.AppendLine("OnPlay patched on " + m.DeclaringType.FullName + "." + m.Name);
        }
    }
}
