// Jibbers Splitscreen: local splitscreen for up to four players in Jibbers, as a BepInEx 6 IL2CPP plugin.
//
// It adds SPLITSCREEN to the PLAY menu, beside SINGLEPLAYER and MULTIPLAYER. A splitscreen game is a singleplayer game
// in which more players join by pressing a button on a free gamepad. In singleplayer and multiplayer games the mod
// stays out of the way. It refuses to start while FishNet reports a network session, and it never touches networking.
//
// Il2CppInterop's class injection crashes on this Unity build (see docs/NOTES.md), so the plugin defines no IL2CPP classes:
// everything runs from Harmony patches on game methods.
//
// Each game update renames the obfuscated code. At load the plugin reads the game's build from Steam's app manifest and,
// when it isn't the build the mod was written for (GameBuild), warns in the log and on the main menu (UpdateNotice).
// A renamed member must never break the base game, only parts of splitscreen: no patch, class setup or Load names an
// obfuscated member outside a try (tools\names.ps1 checks this after each build), and each part installs on its own.
using System;
using System.IO;
using System.Text.RegularExpressions;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;

namespace JibbersSplitscreen
{
    [BepInPlugin(Guid, "Jibbers Splitscreen", Version)]
    public class Plugin : BasePlugin
    {
        public const string Guid = "jibbers.splitscreen";
        public const string Version = "0.3.0";
        // The Steam build of Jibbers whose obfuscated names this mod uses (docs/NOTES.md).
        public const string GameBuild = "27195833";

        internal static ManualLogSource L;
        internal static Harmony Patcher;
        internal static ConfigEntry<int> MaxPlayers;
        internal static ConfigEntry<Rewired.KeyboardKeyCode> JoinKey;
        internal static ConfigEntry<Rewired.KeyboardKeyCode> LeaveKey;
        internal static ConfigEntry<Rewired.KeyboardKeyCode> SwapKey;
        internal static ConfigEntry<bool> TopBottom;
        internal static ConfigEntry<float> HudScale;
        internal static ConfigEntry<float> SpawnSpacing;
        internal static ConfigEntry<int> PowderWindow;
        internal static ConfigEntry<bool> TraceJoin;
        internal static ConfigEntry<bool> ShowUpdateNotice;

        public override void Load()
        {
            L = Log;
            Patcher = new Harmony(Guid);
            MaxPlayers = Config.Bind("Gameplay", "MaxPlayers", 4, new ConfigDescription(
                "How many players a splitscreen game takes.", new AcceptableValueRange<int>(2, 4)));
            JoinKey = Config.Bind("Controls", "JoinKey", Rewired.KeyboardKeyCode.F9,
                "Adds a player without a gamepad (for testing; the keyboard can drive them with SwapKey).");
            LeaveKey = Config.Bind("Controls", "LeaveKey", Rewired.KeyboardKeyCode.F10,
                "Removes the last player who joined. Players can also leave from their own menu (Back/View button).");
            SwapKey = Config.Bind("Controls", "SwapKey", Rewired.KeyboardKeyCode.F8,
                "Testing aid: moves the keyboard and mouse to the next player, so one keyboard can drive every player in turn.");
            TopBottom = Config.Bind("Display", "TopBottom", false,
                "With two players, split the screen top and bottom instead of left and right.");
            HudScale = Config.Bind("Display", "HudScale", 1f, new ConfigDescription(
                "Size of each player's speed and spawn point display.", new AcceptableValueRange<float>(0.5f, 2f)));
            SpawnSpacing = Config.Bind("Gameplay", "SpawnSpacing", 2.5f,
                "How far apart, in metres, joining players appear, and how far a player is moved if two end up inside each other.");
            PowderWindow = Config.Bind("Gameplay", "PowderWindow", 64, new ConfigDescription(
                "Width, in cells of 16 m, of the area where skis leave tracks in powder in a splitscreen game (the game's own is 16: 256 m). The area follows the players and covers all of them while they are within 16 m times this, less 64 m, of each other (960 m at 64).",
                new AcceptableValueRange<int>(16, 128)));
            TraceJoin = Config.Bind("Debug", "TraceJoin", false,
                "Log where player 1's rider is, frame by frame, while a player joins or leaves.");
            ShowUpdateNotice = Config.Bind("Display", "UpdateNotice", true,
                "When the game has updated since this version of the mod was made, say so on the main menu (parts of splitscreen may not work until the mod is updated).");
            var otherBuild = CheckGameBuild();
            if (otherBuild != null && ShowUpdateNotice.Value) UpdateNotice.Install(otherBuild);
            Hooks.Install();
            Log.LogInfo($"Jibbers Splitscreen {Version} loaded. Pick PLAY > SPLITSCREEN, then press a button on a gamepad to join.");
        }

        // Steam keeps the installed build in steamapps\appmanifest_4314170.acf, two folders above the game's own.
        // Returns the build when it isn't GameBuild, else null (also when it can't tell).
        static string CheckGameBuild()
        {
            try
            {
                var manifest = Path.GetFullPath(Path.Combine(Paths.GameRootPath, "..", "..", "appmanifest_4314170.acf"));
                if (!File.Exists(manifest))
                {
                    L.LogInfo($"can't find Steam's app manifest ({manifest}), so can't tell whether this is game build {GameBuild}, the one this mod was written for");
                    return null;
                }
                var m = Regex.Match(File.ReadAllText(manifest), @"""buildid""\s+""(\d+)""");
                if (!m.Success) { L.LogInfo($"Steam's app manifest has no build id, so can't tell whether this is game build {GameBuild}"); return null; }
                var build = m.Groups[1].Value;
                if (build == GameBuild) { L.LogInfo($"game build {build}, the one this mod was written for"); return null; }
                L.LogWarning($"this is game build {build}, but this mod was written for build {GameBuild}. Each game update renames its code, "
                    + "so parts of splitscreen may not work: the warnings below say which. docs/NOTES.md says how the mod finds what it needs.");
                return build;
            }
            catch (Exception e) { L.LogInfo("couldn't read the game's build from Steam: " + e.Message); return null; }
        }
    }

    internal static class Hooks
    {
        // Each part on its own, so one that fails on a game build (an update renamed what it needs) leaves the others.
        internal static void Install()
        {
            Step("the per-frame hook", () => Postfix(typeof(UnityEngine.EventSystems.EventSystem), "Update", nameof(OnFrame)));
            Step("the physics hooks", InstallPhysics);
            Step("the outfit hooks", InstallGear);
            Step("the input players", InstallInputPlayers);
            Step("the rider reset", InstallRiderReset);
            Step("spawn selection", Drones.InstallHover);
            Step("shared friction", SharedFriction.Install);
            Step("shared props", SharedProps.Install);
            Step("shared snow", SharedSnow.Install);
            Step("shared audio", SharedAudio.Install);
            Step("lifts", Lifts.Install);
            Step("lights", Lights.Install);
            Step("prompts", Prompts.Install);
            Step("rumble", Rumbles.Install);
        }

        static void Step(string what, Action install)
        {
            try { install(); }
            catch (Exception e) { Plugin.L.LogWarning($"couldn't set up {what} on this game build: {e.Message}"); }
        }

        static void InstallPhysics()
        {
            // A finalizer, not a postfix: game code that throws during a rebuild (in its rebuilt-scene handlers) would
            // otherwise skip the restore that puts the other riders back.
            var lateUpdate = AccessTools.Method(typeof(Mujoco.MjScene), "LateUpdate");
            if (lateUpdate == null) Plugin.L.LogError("can't find MjScene.LateUpdate; the mod can't work on this game build");
            else Plugin.Patcher.Patch(lateUpdate, finalizer: new HarmonyMethod(typeof(Hooks), nameof(OnPhysicsLateUpdate)));
            var fixedUpdate = AccessTools.Method(typeof(Mujoco.MjScene), "FixedUpdate");
            if (fixedUpdate == null) Plugin.L.LogError("can't find MjScene.FixedUpdate; riders won't be protected from each other's respawns");
            else Plugin.Patcher.Patch(fixedUpdate, prefix: new HarmonyMethod(typeof(Hooks), nameof(BeforeFixedUpdate)),
                postfix: new HarmonyMethod(typeof(Hooks), nameof(AfterFixedUpdate)));
            var report = AccessTools.Method(typeof(Mujoco.MjScene), "ReportPhysicsException");
            if (report == null) Plugin.L.LogWarning("can't find MjScene.ReportPhysicsException; when one rider's physics blows up, every rider will respawn");
            else Plugin.Patcher.Patch(report, prefix: new HarmonyMethod(typeof(Hooks), nameof(BeforePhysicsCheck)),
                postfix: new HarmonyMethod(typeof(Hooks), nameof(AfterPhysicsCheck)));
        }

        static void InstallGear()
        {
            var gearApply = AccessTools.Method(typeof(GearSpawner), "Apply");
            if (gearApply == null) Plugin.L.LogError("can't find GearSpawner.Apply; joined players won't be dressed");
            else Plugin.Patcher.Patch(gearApply, prefix: new HarmonyMethod(typeof(Hooks), nameof(BeforeGearApply)),
                postfix: new HarmonyMethod(typeof(Hooks), nameof(OnGearApply)));
        }

        // Rewired's players come from its data when its InputManager wakes up, which is after plugins load.
        static void InstallInputPlayers()
        {
            var awake = AccessTools.Method(typeof(Rewired.InputManager_Base), "Awake");
            if (awake == null) Plugin.L.LogWarning("can't find Rewired's InputManager.Awake; splitscreen is limited to the game's 3 input players");
            else Plugin.Patcher.Patch(awake, prefix: new HarmonyMethod(typeof(Hooks), nameof(BeforeRewiredAwake)));
        }

        // RagdollController's reset (fek in build 27195833), which a respawn runs to wipe MuJoCo's state and pose that
        // rider: found as the one instance method that takes (mjData*, mjModel*).
        static unsafe void InstallRiderReset()
        {
            const string why = "when every rider respawns at once (after the simulation blows up), only the last keeps its respawn pose";
            try
            {
                var found = new System.Collections.Generic.List<System.Reflection.MethodInfo>();
                const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
                    | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
                foreach (var m in typeof(RagdollController).GetMethods(F))
                {
                    var ps = m.GetParameters();
                    if (m.ReturnType == typeof(void) && ps.Length == 2
                        && ps[0].ParameterType == typeof(Mujoco.MujocoLib.mjData_*) && ps[1].ParameterType == typeof(Mujoco.MujocoLib.mjModel_*))
                        found.Add(m);
                }
                if (found.Count != 1) { Plugin.L.LogWarning($"can't tell which RagdollController method is its reset ({found.Count} candidates); {why}"); return; }
                var reset = found[0];
                if (!InputRouter.ClaimCode(reset)) { Plugin.L.LogWarning($"RagdollController.{reset.Name} shares code with a method already patched; {why}"); return; }
                Plugin.Patcher.Patch(reset, prefix: new HarmonyMethod(typeof(Hooks), nameof(BeforeRiderReset)),
                    postfix: new HarmonyMethod(typeof(Hooks), nameof(AfterRiderReset)));
                Plugin.L.LogInfo($"respawns: RagdollController.{reset.Name} is the rider reset");
            }
            catch (Exception e) { Plugin.L.LogWarning($"couldn't hook the rider reset: {e.Message}; {why}"); }
        }

        public static void BeforeRiderReset(RagdollController __instance)
        {
            try { Session.BeforeRiderReset(__instance); }
            catch (Exception e) { Plugin.L.LogError("rider reset hook (before): " + e); }
        }

        public static void AfterRiderReset(RagdollController __instance)
        {
            try { Session.AfterRiderReset(__instance); }
            catch (Exception e) { Plugin.L.LogError("rider reset hook: " + e); }
        }

        static void Postfix(Type type, string method, string hook)
        {
            var target = AccessTools.Method(type, method);
            if (target == null) { Plugin.L.LogError($"can't find {type.FullName}.{method}; the mod may not work on this game build"); return; }
            Plugin.Patcher.Patch(target, postfix: new HarmonyMethod(typeof(Hooks), hook));
        }

        // The game defines three Rewired players (Player0-2). A fourth, copied from the third, lets four gamepads play.
        public static void BeforeRewiredAwake(Rewired.InputManager_Base __instance)
        {
            try
            {
                var data = __instance.userData;
                if (data == null) return;
                // The list also holds Rewired's System player.
                int Users()
                {
                    int n = 0;
                    for (int i = 0; i < data.playerCount; i++) { var pe = data.GetPlayer(i); if (pe != null && pe._name != "System") n++; }
                    return n;
                }
                int before = Users();
                if (before >= RiderStatics.Max) return;
                while (Users() < RiderStatics.Max)
                {
                    int count = data.playerCount;
                    data.DuplicatePlayer(count - 1);
                    if (data.playerCount != count + 1) break;
                    var added = data.GetPlayer(count);
                    int n = Users() - 1;
                    added._name = "Player" + n;
                    added._descriptiveName = "Player" + n;
                }
                int after = Users();
                if (after < RiderStatics.Max) Plugin.L.LogWarning($"couldn't add input players: {before} -> {after}; splitscreen takes up to {after}");
                else Plugin.L.LogInfo($"input players: {before} -> {after}, so up to {after} can play splitscreen");
            }
            catch (Exception e) { Plugin.L.LogWarning("couldn't add input players: " + e.Message); }
        }

        static int lastFrame = -1;

        // Once per frame, in Update (EventSystem.Update exists in every scene).
        public static void OnFrame()
        {
            int frame = Time.frameCount;
            if (frame == lastFrame) return;
            lastFrame = frame;
            Diag.Point("update");
            Run("frame", Session.Frame);
            Run("sound report", SharedAudio.Frame);
        }

        // After MjScene.LateUpdate, which is where MuJoCo rebuilds the scene when one was requested. Runs even if it
        // threw, and passes the exception on unchanged.
        public static Exception OnPhysicsLateUpdate(Exception __exception)
        {
            Diag.Point("after MjScene.LateUpdate");
            Run("physics", Session.AfterPhysics);
            Diag.Point("after our restore");
            Diag.EndFrame();
            return __exception;
        }

        // Around MjScene.FixedUpdate, which steps the simulation.
        public static void BeforeFixedUpdate()
        {
            Diag.Point("before MjScene.FixedUpdate");
            Run("before step", Session.BeforeStep);
        }

        public static void AfterFixedUpdate()
        {
            Run("after step", Session.AfterStep);
            Diag.Point("after MjScene.FixedUpdate");
        }

        // Around MjScene.ReportPhysicsException, which (inside the step) raises physicsErrorEvent, the respawn of every
        // rider, when MuJoCo has flagged the simulation as broken. A failure here only leaves the game's own behaviour.
        public static void BeforePhysicsCheck()
        {
            try { Session.BeforePhysicsCheck(); }
            catch (Exception e) { if (errors++ < 20) Plugin.L.LogError("before physics check: " + e); }
        }

        public static void AfterPhysicsCheck()
        {
            try { Session.AfterPhysicsCheck(); }
            catch (Exception e) { if (errors++ < 20) Plugin.L.LogError("after physics check: " + e); }
        }

        // The outfit is typed by its base class: its own type is obfuscated, so a game update renames it (tools\Names.cs).
        public static void BeforeGearApply(GearSpawner __instance, ref Il2CppSystem.Object outfit)
        {
            try { Gear.BeforeApply(__instance, ref outfit); }
            catch (Exception e) { Plugin.L.LogError("gear hook: " + e); }
        }

        public static void OnGearApply(GearSpawner __instance, object outfit, bool notify)
        {
            try { Gear.OnApply(__instance, outfit); }
            catch (Exception e) { Plugin.L.LogError("gear hook: " + e); }
        }

        static int errors;

        static void Run(string what, Action action)
        {
            try { action(); }
            catch (Exception e)
            {
                if (errors++ < 20) Plugin.L.LogError($"{what}: {e}");
                // Ending the session can fail too (on a game build that renamed what it uses); that mustn't leave this
                // hook, which runs in every game.
                try { Session.End($"error in {what}"); }
                catch (Exception e2) { if (errors < 20) Plugin.L.LogError($"ending the session after an error in {what}: {e2}"); }
                // Don't start over and over on an error that comes back.
                if (errors >= 5) Mode.Off("too many errors (see the log above)");
            }
        }
    }
}
