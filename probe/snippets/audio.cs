// The game's sound: AudioManager (instances, their fields with collection sizes), FMOD Studio's command buffer usage
// (stalls), and the event descriptions with the most live instances. Reads only.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static string Size(object v)
    {
        if (v == null) return "null";
        var t = v.GetType();
        var count = t.GetProperty("Count") ?? t.GetProperty("Length");
        if (count != null) { try { return $"{t.Name} ({count.GetValue(v)})"; } catch { } }
        return v is UnityEngine.Object u ? $"{u.name} ({u.GetIl2CppType().Name})" : v.ToString();
    }

    public static void Run(StringBuilder o)
    {
        var am = typeof(RagdollController).Assembly.GetType("AudioManager");
        o.AppendLine($"AudioManager : {am?.BaseType?.Name}");
        if (am != null)
        {
            foreach (var x in UnityEngine.Object.FindObjectsOfType(Il2CppInterop.Runtime.Il2CppType.From(am), true))
            {
                var c = x.Cast<Component>();
                var inst = Activator.CreateInstance(am, x.Pointer);
                string path = c.transform.name; for (var p = c.transform.parent; p != null; p = p.parent) path = p.name + "/" + path;
                o.AppendLine($"  live: {path}");
                foreach (var p in am.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (p.GetMethod == null || p.GetIndexParameters().Length > 0) continue;
                    string v; try { v = Size(p.GetValue(inst)); } catch (Exception e) { v = "!" + e.GetType().Name; }
                    o.AppendLine($"    {p.PropertyType.Name} {p.Name} = {v}");
                }
            }
            foreach (var p in am.GetProperties(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (p.GetMethod == null) continue;
                string v; try { v = Size(p.GetValue(null)); } catch (Exception e) { v = "!" + e.GetType().Name; }
                o.AppendLine($"  static {p.PropertyType.Name} {p.Name} = {v}");
            }
        }
        try
        {
            var studio = FMODUnity.RuntimeManager.StudioSystem;
            FMOD.Studio.BUFFER_USAGE usage;
            studio.getBufferUsage(out usage);
            o.AppendLine($"FMOD command queue: current {usage.studiocommandqueue.currentusage}, peak {usage.studiocommandqueue.peakusage}, capacity {usage.studiocommandqueue.capacity}, stalls {usage.studiocommandqueue.stallcount}, stall time {usage.studiocommandqueue.stalltime:F2} s");
            o.AppendLine($"FMOD handle queue: current {usage.studiohandle.currentusage}, peak {usage.studiohandle.peakusage}, capacity {usage.studiohandle.capacity}, stalls {usage.studiohandle.stallcount}, stall time {usage.studiohandle.stalltime:F2} s");
            Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<FMOD.Studio.Bank> banks;
            studio.getBankList(out banks);
            var counts = new List<(int, string)>();
            int total = 0;
            foreach (var bank in banks)
            {
                Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<FMOD.Studio.EventDescription> evs;
                bank.getEventList(out evs);
                if (evs == null) continue;
                foreach (var ev in evs)
                {
                    ev.getInstanceCount(out int n);
                    if (n <= 0) continue;
                    ev.getPath(out string path);
                    counts.Add((n, path));
                    total += n;
                }
            }
            o.AppendLine($"FMOD event instances: {total} live");
            foreach (var (n, path) in counts.OrderByDescending(x => x.Item1).Take(15)) o.AppendLine($"  {n,6} {path}");
        }
        catch (Exception e) { o.AppendLine("FMOD: " + e.GetType().Name + " " + e.Message); }
    }
}
