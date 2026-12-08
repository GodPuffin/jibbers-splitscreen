// Which Unity scenes are loaded, and what's in them that the mod cares about, each time that changes: every loaded
// scene (name, build index, root object count), the active scene, and how many MainMenu, CustomizationMenu, FollowCam
// and enabled Camera objects exist, with each FollowCam's scene. Logged under source "scenes". Runs for Minutes.
using System;
using System.Linq;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class Script
{
    const float Minutes = 15;
    static BepInEx.Logging.ManualLogSource log;
    static string last = "";
    static float nextLook;

    static string State()
    {
        var sb = new StringBuilder();
        sb.Append("scenes: ");
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            var s = SceneManager.GetSceneAt(i);
            sb.Append($"{s.name}#{s.buildIndex}{(s.isLoaded ? "" : "(loading)")} ");
        }
        sb.Append($"| active {SceneManager.GetActiveScene().name}");
        int menus = H.All<MainMenu>().Count(m => m.isActiveAndEnabled);
        int custom = UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<CustomizationMenu>(), true).Length;
        int customOn = UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<CustomizationMenu>(), false).Length;
        var cams = H.All<FollowCam>().ToList();
        int enabledCams = Camera.allCamerasCount;
        sb.Append($" | MainMenu active {menus}, CustomizationMenu {custom} (active {customOn}), FollowCam {cams.Count} [");
        sb.Append(string.Join(", ", cams.Select(c => $"{c.gameObject.scene.name}:{c.name} target={(c.targetRagdoll == null ? "none" : c.targetRagdoll.gameObject.scene.name)}")));
        sb.Append($"], cameras on {enabledCams}");
        return sb.ToString();
    }

    public static void Run(StringBuilder o)
    {
        log = BepInEx.Logging.Logger.CreateLogSource("scenes");
        float end = Time.realtimeSinceStartup + Minutes * 60;
        Api.Frame["scenes"] = () =>
        {
            if (Time.realtimeSinceStartup < nextLook) return;
            nextLook = Time.realtimeSinceStartup + 0.25f;
            string now;
            try { now = State(); } catch (Exception e) { now = "error " + e.Message; }
            if (now != last) { last = now; log.LogInfo(now); }
            if (Time.realtimeSinceStartup > end) { Api.Frame.Remove("scenes"); log.LogInfo("stopped"); }
        };
        o.AppendLine(State());
    }
}
