// Every game Button, active or not (label, object name, path, whether it has a click action), and every UIWindow.
using System;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        foreach (var obj in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<Button>(), true))
        {
            var b = obj.Cast<Button>();
            string label = "";
            try { label = b.bdvi != null ? b.bdvi.text.Trim() : ""; } catch { }
            o.AppendLine($"{(b.isActiveAndEnabled ? "ON " : "off")} '{label}' ({b.name}) at {H.Path(b.transform)} scene={b.gameObject.scene.name} click={(b.bdvf != null ? b.bdvf.Method.DeclaringType.Name + "." + b.bdvf.Method.Name : "none")}");
        }
        foreach (var obj in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<UIWindow>(), true))
        {
            var w = obj.Cast<UIWindow>();
            o.AppendLine($"window {w.GetIl2CppType().Name} at {H.Path(w.transform)} active={w.isActiveAndEnabled}");
        }
    }
}
