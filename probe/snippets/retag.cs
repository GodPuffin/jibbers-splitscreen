// Tags player 1's WorldCamera as MainCamera again and reports every camera's tag.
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
            if (c.name == "WorldCamera") c.tag = "MainCamera";
            o.AppendLine($"{c.name} tag={c.tag}");
        }
        o.AppendLine($"Camera.main = {(Camera.main == null ? "null" : Camera.main.name)}");
    }
}
