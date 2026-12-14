// Which of these Rewired input action names exist in the game (the menus' actions), with their ids. Reads only.
using System.Text;
using Rewired;

public static class Script
{
    static readonly string[] Names = { "UI Up", "UI Down", "UI Left", "UI Right", "UI Horizontal", "UI Vertical", "UI Select", "UI Submit", "UI Back", "UI Cancel", "UI Tab Left", "UI Tab Right", "UI Previous Tab", "UI Next Tab", "UI Page Left", "UI Page Right", "UI LB", "UI RB", "Select" };

    public static void Run(StringBuilder o)
    {
        foreach (var n in Names)
        {
            var a = ReInput.mapping.GetAction(n);
            o.AppendLine(a == null ? $"{n}: none" : $"{n}: {a.id} ({a.type})");
        }
        for (int id = 0; id < 200; id++)
        {
            var a = ReInput.mapping.GetAction(id);
            if (a != null && a.name.StartsWith("UI")) o.AppendLine($"  id {id}: {a.name}");
        }
    }
}
