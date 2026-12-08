// Every ClothManager in the scene: its instance fields and ClothManager's statics (the cloth simulation that draws
// the jacket and trousers).
using System;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        foreach (var x in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<ClothManager>(), true))
        {
            var c = x.Cast<ClothManager>();
            o.AppendLine("== ClothManager " + H.Path(c.transform) + " active=" + c.gameObject.activeInHierarchy + " enabled=" + c.enabled);
            H.Fields(o, c);
        }
        o.AppendLine("== statics");
        H.Statics(o, typeof(ClothManager));
    }
}
