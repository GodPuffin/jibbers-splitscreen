// What memory is growing: Unity's allocator totals, graphics memory, and counts of loaded objects by type (textures,
// render textures, meshes, materials, game objects, ...), with the change since the previous run of this probe.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SplitProbe;
using UnityEngine;
using UnityEngine.Profiling;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        var now = new Dictionary<string, double>();
        now["unity allocated MB"] = Profiler.GetTotalAllocatedMemoryLong() / 1048576.0;
        now["unity reserved MB"] = Profiler.GetTotalReservedMemoryLong() / 1048576.0;
        now["graphics driver MB"] = Profiler.GetAllocatedMemoryForGraphicsDriver() / 1048576.0;
        now["mono/il2cpp heap MB"] = Profiler.GetMonoHeapSizeLong() / 1048576.0;
        now["texture memory MB"] = Texture.currentTextureMemory / 1048576.0;
        now["textures (count)"] = Texture.nonStreamingTextureCount + Texture.streamingTextureCount;
        foreach (var (name, type) in new[] {
            ("Texture2D", Il2CppInterop.Runtime.Il2CppType.Of<Texture2D>()), ("RenderTexture", Il2CppInterop.Runtime.Il2CppType.Of<RenderTexture>()),
            ("Mesh", Il2CppInterop.Runtime.Il2CppType.Of<Mesh>()), ("Material", Il2CppInterop.Runtime.Il2CppType.Of<Material>()),
            ("GameObject", Il2CppInterop.Runtime.Il2CppType.Of<GameObject>()), ("ComputeShader", Il2CppInterop.Runtime.Il2CppType.Of<ComputeShader>()),
            ("TerrainData", Il2CppInterop.Runtime.Il2CppType.Of<TerrainData>()) })
        {
            var all = Resources.FindObjectsOfTypeAll(type);
            now[name + " (count)"] = all.Length;
            if (name == "RenderTexture")
            {
                long bytes = 0;
                foreach (var x in all) { var rt = x.Cast<RenderTexture>(); bytes += (long)rt.width * rt.height * 4 * Math.Max(1, rt.volumeDepth); }
                now["RenderTexture approx MB"] = bytes / 1048576.0;
            }
            if (name == "Mesh")
            {
                long bytes = 0;
                foreach (var x in all) { try { bytes += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(x); } catch { } }
                now["Mesh runtime MB"] = bytes / 1048576.0;
            }
            if (name == "Texture2D")
            {
                long bytes = 0;
                foreach (var x in all) { try { bytes += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(x); } catch { } }
                now["Texture2D runtime MB"] = bytes / 1048576.0;
            }
        }
        var prev = AppDomain.CurrentDomain.GetData("mem.prev") as Dictionary<string, double>;
        var prevT = AppDomain.CurrentDomain.GetData("mem.t") as float?;
        float t = Time.realtimeSinceStartup;
        o.AppendLine($"t {t:F0} s{(prevT.HasValue ? $" ({t - prevT.Value:F0} s since last)" : "")}");
        foreach (var kv in now)
            o.AppendLine($"  {kv.Key}: {kv.Value:F1}{(prev != null && prev.TryGetValue(kv.Key, out var p) ? $" ({kv.Value - p:+0.0;-0.0;0})" : "")}");
        AppDomain.CurrentDomain.SetData("mem.prev", now);
        AppDomain.CurrentDomain.SetData("mem.t", (float?)t);
    }
}
