// First look: scene, spawner/rider/camera objects, MuJoCo scene, Rewired players and controllers.
using System;
using System.Text;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        o.AppendLine("scene: " + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name + " frame " + Time.frameCount);

        foreach (var s in H.All<RagdollSpawner>()) { o.AppendLine("RagdollSpawner " + H.Fmt(s)); H.Fields(o, s); }
        foreach (var s in H.All<PlayerSpawner>()) { o.AppendLine("PlayerSpawner " + H.Fmt(s)); H.Fields(o, s); }
        foreach (var s in H.All<RagdollController>()) { o.AppendLine("RagdollController " + H.Fmt(s)); }
        foreach (var s in H.All<FollowCam>()) { o.AppendLine("FollowCam " + H.Fmt(s)); }
        o.AppendLine("PlayerSpawner (incl. inactive/assets): " + H.AllAssets<PlayerSpawner>().Length);

        o.AppendLine("--- MjScene statics");
        H.Statics(o, typeof(Mujoco.MjScene));

        o.AppendLine("--- Rewired");
        try
        {
            o.AppendLine("ReInput.isReady=" + Rewired.ReInput.isReady);
            var players = Rewired.ReInput.players;
            o.AppendLine("playerCount=" + players.playerCount + " allPlayerCount=" + players.allPlayerCount);
            var all = players.GetPlayers(true);
            int n = all.Cast<Il2CppSystem.Collections.Generic.ICollection<Rewired.Player>>().Count;
            for (int i = 0; i < n; i++)
            {
                var p = all[i];
                o.AppendLine("  player id=" + p.id + " name=" + p.name + " desc=" + p.descriptiveName + " joysticks=" + p.controllers.joystickCount + " hasKeyboard=" + p.controllers.hasKeyboard + " hasMouse=" + p.controllers.hasMouse);
            }
            var ctl = Rewired.ReInput.controllers;
            o.AppendLine("joystickCount=" + ctl.joystickCount);
            var js = ctl.GetControllers(Rewired.ControllerType.Joystick);
            for (int i = 0; i < js.Length; i++) o.AppendLine("  joystick id=" + js[i].id + " name=" + js[i].name + " hw=" + js[i].hardwareIdentifier);
        }
        catch (Exception e) { o.AppendLine("rewired error: " + e); }

        o.AppendLine("--- type members");
        foreach (var t in new[] { typeof(RagdollSpawner), typeof(PlayerSpawner), typeof(RagdollController), typeof(FollowCam) })
        {
            o.AppendLine("type " + t.Name + " : " + t.BaseType?.Name);
            H.Methods(o, t);
        }
    }
}

