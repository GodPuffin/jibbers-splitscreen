// What the game's input sees of the gamepads: Rewired's input settings, every joystick (name, hardware, input source,
// which Rewired players have it and its maps), every Rewired player's controllers, the game's input player list, window
// focus, and Unity's Input System gamepads. The first run also starts a 10-minute sampler (a frame callback) that records,
// for each joystick and Input System gamepad, the frames on which any button or stick was active; later runs print the
// sampler's findings so far.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Rewired;
using SplitProbe;
using UnityEngine;

public static class Script
{
    const string Key = "pads.sampler";

    public static void Run(StringBuilder o)
    {
        o.AppendLine($"frame {Time.frameCount}; window focused {Application.isFocused}; runInBackground {Application.runInBackground}; Rewired ready {ReInput.isReady}");
        if (!ReInput.isReady) return;
        var c = ReInput.configuration;
        o.AppendLine($"Rewired: windows source {c.windowsStandalonePrimaryInputSource}, XInput {c.useXInput}, Windows Gaming Input {c.useWindowsGamingInput}, always Unity input {c.alwaysUseUnityInput}, native input off {c.disableNativeInput}, enhanced devices {c.enhancedDeviceSupport}");
        o.AppendLine($"  auto-assign {c.autoAssignJoysticks}, max per player {c.maxJoysticksPerPlayer}, evenly {c.distributeJoysticksEvenly}, playing players only {c.assignJoysticksToPlayingPlayersOnly}, ignore when unfocused {c.ignoreInputWhenAppNotInFocus}, update loop {c.updateLoop}");
        var joysticks = ReInput.controllers.Joysticks;
        int nj = ReInput.controllers.joystickCount;
        o.AppendLine($"joysticks: {nj}");
        for (int j = 0; j < nj; j++)
        {
            var js = joysticks[j];
            var owners = new List<string>();
            for (int p = 0; p < ReInput.players.allPlayerCount; p++)
            {
                var pl = ReInput.players.AllPlayers[p];
                if (pl.controllers.ContainsController(js)) owners.Add(pl.name);
            }
            o.AppendLine($"  [{js.id}] '{js.name}' hardware '{js.hardwareName}' type {js.type} guid {js.hardwareTypeGuid} source {js.inputSource} connected {js.isConnected} enabled {js.enabled} buttons {js.buttonCount} axes {js.axisCount} templates {js.templateCount}; players: {(owners.Count > 0 ? string.Join(", ", owners) : "none")}");
        }
        for (int p = 0; p < ReInput.players.allPlayerCount; p++)
        {
            var pl = ReInput.players.AllPlayers[p];
            var sb = new StringBuilder($"player {pl.id} '{pl.name}' playing {pl.isPlaying}: joysticks {pl.controllers.joystickCount}, keyboard {pl.controllers.hasKeyboard}, mouse {pl.controllers.hasMouse}");
            var pjs = pl.controllers.Joysticks;
            for (int j = 0; j < pl.controllers.joystickCount; j++)
            {
                var js = pjs[j];
                var maps = pl.controllers.maps.GetMaps(ControllerType.Joystick, js.id);
                sb.Append($"; joystick {js.id} maps:");
                int n = maps == null ? 0 : maps.Cast<Il2CppSystem.Collections.Generic.ICollection<Rewired.ControllerMap>>().Count;
                for (int m = 0; m < n; m++)
                {
                    var map = maps[m];
                    var cat = ReInput.mapping.GetMapCategory(map.categoryId);
                    sb.Append($" {(cat != null ? cat.name : map.categoryId.ToString())}{(map.enabled ? "" : "(off)")}");
                }
            }
            o.AppendLine(sb.ToString());
        }
        try
        {
            var bxo = typeof(RagdollController).Assembly.GetType("bxo");
            var list = bxo?.GetProperty("bjkd", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null) as Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Player>;
            var names = new List<string>();
            if (list != null) foreach (var pl in list) names.Add(pl?.name ?? "null");
            o.AppendLine($"game input players (bxo.bjkd): {(list == null ? "null" : string.Join(", ", names))}");
        }
        catch (Exception e) { o.AppendLine("game input players: " + e.Message); }
        try
        {
            var pads = UnityEngine.InputSystem.Gamepad.all;
            o.AppendLine($"Input System gamepads: {pads.Count}");
            for (int i = 0; i < pads.Count; i++) o.AppendLine($"  '{pads[i].displayName}' layout {pads[i].layout} enabled {pads[i].enabled}");
            var devices = UnityEngine.InputSystem.InputSystem.devices;
            var names = new List<string>();
            for (int i = 0; i < devices.Count; i++) names.Add($"{devices[i].displayName} ({devices[i].layout})");
            o.AppendLine($"Input System devices: {string.Join("; ", names)}");
        }
        catch (Exception e) { o.AppendLine("Input System: " + e.Message); }

        if (Api.Store.TryGetValue(Key, out var s)) { o.Append(((Sampler)s).Report()); return; }
        var sampler = new Sampler();
        Api.Store[Key] = sampler;
        Api.Frame[Key] = sampler.Frame;
        o.AppendLine("sampler started: press buttons and move the sticks on every gamepad in the next 10 minutes, then run this again");
    }

    class Sampler
    {
        readonly float until = Time.realtimeSinceStartup + 600;
        readonly Dictionary<string, (int frames, int first, int last, string what)> seen = new Dictionary<string, (int, int, int, string)>();
        int frames, unfocused;

        void Note(string who, string what)
        {
            int f = Time.frameCount;
            seen[who] = seen.TryGetValue(who, out var e) ? (e.frames + 1, e.first, f, e.what.Length < 120 && !e.what.Contains(what) ? e.what + " " + what : e.what) : (1, f, f, what);
        }

        public void Frame()
        {
            if (Time.realtimeSinceStartup > until) { Api.Frame.Remove(Key); return; }
            frames++;
            if (!Application.isFocused) unfocused++;
            if (ReInput.isReady)
            {
                var joysticks = ReInput.controllers.Joysticks;
                for (int j = 0; j < ReInput.controllers.joystickCount; j++)
                {
                    var js = joysticks[j];
                    for (int b = 0; b < js.buttonCount; b++) if (js.GetButton(b)) Note($"Rewired joystick {js.id} '{js.name}'", "b" + b);
                    for (int a = 0; a < js.axisCount; a++) if (Math.Abs(js.GetAxis(a)) > 0.3f) Note($"Rewired joystick {js.id} '{js.name}'", "a" + a);
                }
                if (ReInput.controllers.Keyboard.GetAnyButton()) Note("Rewired keyboard", "key");
            }
            try
            {
                var pads = UnityEngine.InputSystem.Gamepad.all;
                for (int i = 0; i < pads.Count; i++)
                {
                    var g = pads[i];
                    if (g.buttonSouth.isPressed || g.buttonEast.isPressed || g.buttonWest.isPressed || g.buttonNorth.isPressed || g.startButton.isPressed)
                        Note($"Input System gamepad '{g.displayName}'", "face/start");
                    if (g.leftStick.ReadValue().magnitude > 0.3f) Note($"Input System gamepad '{g.displayName}'", "stick");
                }
            }
            catch { }
        }

        public string Report()
        {
            var sb = new StringBuilder($"sampler: {frames} frames ({unfocused} with the window unfocused), {(Time.realtimeSinceStartup < until ? $"{until - Time.realtimeSinceStartup:F0} s left" : "finished")}\n");
            if (seen.Count == 0) sb.AppendLine("  no input seen from any device");
            foreach (var kv in seen) sb.AppendLine($"  {kv.Key}: active on {kv.Value.frames} frames ({kv.Value.first}-{kv.Value.last}): {kv.Value.what}");
            return sb.ToString();
        }
    }
}
