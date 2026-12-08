// Lists every Camera with its tag, enabled/active state, viewport rect, depth and position.
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        foreach (var x in Object.FindObjectsOfType(Il2CppType.Of<Camera>(), true))
        {
            var c = x.Cast<Camera>();
            o.AppendLine($"{c.name} tag={c.tag} enabled={c.enabled} active={c.gameObject.activeInHierarchy} rect={c.rect} depth={c.depth} pos={c.transform.position.ToString("F1")} parent={(c.transform.parent == null ? "-" : c.transform.parent.name)}");
        }
        o.AppendLine($"Camera.main = {(Camera.main == null ? "null" : Camera.main.name)}; allCamerasCount={Camera.allCamerasCount}");
    }
}
