// Lists player 1's keyboard and mouse bindings (element -> action) for every map category.
using System;
using System.Text;
using Rewired;
using SplitProbe;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        var p = ReInput.players.GetPlayer(0);
        foreach (var ct in new[] { ControllerType.Keyboard, ControllerType.Mouse })
        {
            var maps = p.controllers.maps.GetMaps(ct, 0);
            if (maps == null) { o.AppendLine(ct + ": none"); continue; }
            int nm = maps.Cast<Il2CppSystem.Collections.Generic.ICollection<ControllerMap>>().Count;
            for (int i = 0; i < nm; i++)
            {
                var m = maps[i];
                var cat = ReInput.mapping.GetMapCategory(m.categoryId);
                var sb = new StringBuilder();
                var all = m.AllMaps;
                int na = all.Cast<Il2CppSystem.Collections.Generic.ICollection<ActionElementMap>>().Count;
                for (int k = 0; k < na; k++)
                {
                    var e = all[k];
                    var a = ReInput.mapping.GetAction(e.actionId);
                    sb.Append($" {e.elementIdentifierName}={a?.name}{(e.axisContribution == Rewired.Pole.Negative ? "-" : "")}");
                }
                o.AppendLine($"{ct} [{cat?.name} enabled={m.enabled}]{sb}");
            }
        }
    }
}
