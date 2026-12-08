// Clicks the game Button whose object name is exactly Name, active or not, by invoking its click action with itself.
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    const string Name = "BackToMenuButton";

    public static void Run(StringBuilder o)
    {
        foreach (var obj in Object.FindObjectsOfType(Il2CppType.Of<Button>(), true))
        {
            var b = obj.Cast<Button>();
            if (b.name != Name || b.bdvf == null) continue;
            o.AppendLine($"clicking {H.Path(b.transform)} (active {b.isActiveAndEnabled})");
            b.bdvf.Invoke(b);
            o.AppendLine("clicked");
            return;
        }
        o.AppendLine($"no button named {Name} with a click action");
    }
}
