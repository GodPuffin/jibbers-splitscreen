// Rewired joystick assignment settings, and whether Player1 has default joystick map layouts.
using System;
using System.Text;
using SplitProbe;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        var cfg = Rewired.ReInput.configuration;
        o.AppendLine("autoAssignJoysticks=" + cfg.autoAssignJoysticks + " maxJoysticksPerPlayer=" + cfg.maxJoysticksPerPlayer +
                     " distributeJoysticksEvenly=" + cfg.distributeJoysticksEvenly + " assignJoysticksToPlayingPlayersOnly=" + cfg.assignJoysticksToPlayingPlayersOnly +
                     " reassignJoystickToPreviousOwnerOnReconnect=" + cfg.reassignJoystickToPreviousOwnerOnReconnect);
        o.AppendLine("windowsStandalonePrimaryInputSource=" + cfg.windowsStandalonePrimaryInputSource + " useXInput=" + cfg.useXInput);
        foreach (var pid in new[] { 0, 1, 2 })
        {
            var p = Rewired.ReInput.players.GetPlayer(pid);
            o.AppendLine($"Player{pid} '{p.name}' playing={p.isPlaying}");
        }
        // Default joystick map setup per player lives in the Rewired editor data; check what Player1 would load.
    }
}

