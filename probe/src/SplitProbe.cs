// SplitProbe: a feasibility-test BepInEx 6 IL2CPP plugin for Jibbers.
//
// It injects no IL2CPP classes (Il2CppInterop's class injection crashes on Unity 6000.3, see docs/NOTES.md).
// Instead it Harmony-patches per-frame game methods and runs, on Unity's main thread:
//   * Api.Frame callbacks registered by snippets, every frame;
//   * any snippet DLL dropped into BepInEx\probe\in\ (a static Script.Run(StringBuilder) method),
//     writing its output to BepInEx\probe\out\<name>.txt.
// Snippets are compiled outside the game with build\build.ps1 -Snippet (or build\run.ps1), so code can be tried
// without restarting.
using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

namespace SplitProbe
{
    [BepInPlugin("splitprobe", "SplitProbe", "0.1.0")]
    public class Plugin : BasePlugin
    {
        public static Plugin Instance;
        public static string Dir;
        public static Harmony H;

        public override void Load()
        {
            Instance = this;
            Dir = Path.Combine(Paths.BepInExRootPath, "probe");
            foreach (var sub in new[] { "in", "out", "loaded" }) Directory.CreateDirectory(Path.Combine(Dir, sub));
            H = new Harmony("splitprobe");
            TryPatch(typeof(UnityEngine.EventSystems.EventSystem), "Update");
            TryPatch(typeof(Mujoco.MjScene), "LateUpdate");
            Log.LogInfo("SplitProbe ready, watching " + Path.Combine(Dir, "in"));
        }

        void TryPatch(Type t, string m)
        {
            try
            {
                var mi = AccessTools.Method(t, m);
                H.Patch(mi, postfix: new HarmonyMethod(typeof(Plugin).GetMethod(nameof(Tick), BindingFlags.Static | BindingFlags.Public)));
                Log.LogInfo("patched " + t.FullName + "." + m);
            }
            catch (Exception e) { Log.LogError("patch " + t.FullName + "." + m + " failed: " + e); }
        }

        static int lastFrame = -1;
        static float nextScan;
        static bool announced;

        public static void Tick()
        {
            int f = UnityEngine.Time.frameCount;
            if (f == lastFrame) return;
            lastFrame = f;
            if (!announced) { announced = true; Instance.Log.LogInfo("SplitProbe tick running (frame " + f + ")"); }
            Api.RunFrame();
            float now = UnityEngine.Time.realtimeSinceStartup;
            if (now < nextScan) return;
            nextScan = now + 0.25f;
            Scan();
        }

        static void Scan()
        {
            string[] files;
            try { files = Directory.GetFiles(Path.Combine(Dir, "in"), "*.dll"); } catch { return; }
            foreach (var file in files)
            {
                var name = Path.GetFileNameWithoutExtension(file);
                var outPath = Path.Combine(Dir, "out", name + ".txt");
                var sb = new StringBuilder();
                try
                {
                    var bytes = File.ReadAllBytes(file);
                    File.Move(file, Path.Combine(Dir, "loaded", Path.GetFileName(file)), true);
                    var asm = Assembly.Load(bytes);
                    var t = asm.GetType("Script") ?? throw new Exception("no type Script");
                    var run = t.GetMethod("Run", BindingFlags.Static | BindingFlags.Public) ?? throw new Exception("no static Run");
                    run.Invoke(null, new object[] { sb });
                    sb.AppendLine("[ok]");
                }
                catch (Exception e)
                {
                    sb.AppendLine("[exception] " + (e is TargetInvocationException tie && tie.InnerException != null ? tie.InnerException : e));
                }
                try { File.WriteAllText(outPath, sb.ToString()); } catch { }
                Instance.Log.LogInfo("snippet " + name + " ran");
            }
        }
    }

    public static class Api
    {
        public static readonly Dictionary<string, Action> Frame = new Dictionary<string, Action>();
        public static readonly Dictionary<string, object> Store = new Dictionary<string, object>();
        public static readonly List<string> FrameErrors = new List<string>();

        public static void Log(string s) => Plugin.Instance.Log.LogInfo(s);

        internal static void RunFrame()
        {
            if (Frame.Count == 0) return;
            foreach (var kv in new List<KeyValuePair<string, Action>>(Frame))
            {
                try { kv.Value(); }
                catch (Exception e)
                {
                    Frame.Remove(kv.Key);
                    var msg = "frame callback " + kv.Key + " removed: " + e;
                    FrameErrors.Add(msg);
                    Plugin.Instance.Log.LogError(msg);
                }
            }
        }
    }
}
