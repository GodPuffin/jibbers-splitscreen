// Puts the SPLITSCREEN button into the PLAY list's navigation rows, after SINGLEPLAYER's row.
using System;
using System.Text;
using SplitProbe;
using UnityEngine;
using UnityEngine.EventSystems;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        foreach (var vl in H.AllAssets<VerticalList>())
        {
            if (!H.Alive(vl) || vl.name != "VList" || !H.Path(vl.transform).Contains("PlayMenu")) continue;
            var mine = vl.transform.Find("SplitscreenButton").GetComponent<Button>();
            var single = vl.transform.Find("SingleplayerButton").GetComponent<Button>();
            var rows = vl.bdxm;
            int at = -1;
            for (int i = 0; i < rows.Count; i++)
                for (int j = 0; j < rows[i].Count; j++)
                {
                    if (rows[i][j].Pointer == mine.Pointer) { o.AppendLine("already in row " + i); return; }
                    if (rows[i][j].Pointer == single.Pointer) at = i;
                }
            var row = new Il2CppSystem.Collections.Generic.List<UIBehaviour>();
            row.Add(mine);
            rows.Insert(at + 1, row);
            o.AppendLine($"inserted at row {at + 1}; rows now {rows.Count}");
        }
    }
}
