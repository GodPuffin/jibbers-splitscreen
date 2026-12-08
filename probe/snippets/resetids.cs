// Puts RagdollPart's part id counter back to the number of parts player 1's rider has (test for the rejoin failure).
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        int max = -1;
        foreach (var x in Object.FindObjectsOfType(Il2CppType.Of<RagdollPart>(), true))
            max = Mathf.Max(max, x.Cast<RagdollPart>().ymn);
        o.AppendLine($"RagdollPart.ymm was {RagdollPart.ymm}; highest live part id {max}");
        RagdollPart.ymm = max + 1;
        o.AppendLine($"RagdollPart.ymm now {RagdollPart.ymm}");
    }
}
