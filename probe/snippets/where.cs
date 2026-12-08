// Prints where each follow camera's target (the rider's tracked body) is, and where the camera is.
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        foreach (var fc in H.All<FollowCam>())
        {
            var t = fc.target;
            o.AppendLine($"{fc.name}: target {(t == null ? "-" : t.name + " " + t.position.ToString("F1"))} camera {fc.transform.position.ToString("F1")} pitch {fc.transform.eulerAngles.x:F0}");
        }
    }
}
