// The saved outfits the game knows: pp's outfit dictionary and array, with each outfit's id and name fields.
using System;
using System.Text;
using SplitProbe;

public static class Script
{
    static string Desc(hv o) => o == null ? "null" : $"xhv='{o.xhv}' xhw='{o.xhw}' blax='{o.blax}' blay='{o.blay}' version={o.version} items={o.xhx?.Count}";

    public static void Run(StringBuilder o)
    {
        var d = pp.bauj;
        o.AppendLine("pp.bauj count=" + d?.Count);
        if (d != null) foreach (var kv in d) o.AppendLine($"  [{kv.Key}] {Desc(kv.Value)}");
        try
        {
            var arr = pp.blmc;
            o.AppendLine("pp.blmc length=" + arr?.Length);
            if (arr != null) foreach (var x in arr) o.AppendLine("  " + Desc(x));
        }
        catch (Exception e) { o.AppendLine("ifm threw " + (e.InnerException ?? e).Message); }
        try { o.AppendLine("ClothEditMenu.blwd = " + Desc(ClothEditMenu.blwd)); } catch (Exception e) { o.AppendLine("nxb threw " + e.Message); }
    }
}
