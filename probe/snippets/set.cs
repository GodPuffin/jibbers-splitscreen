// Sets Api.Store entries for the next snippet: edit the lines below before queuing.
using System.Text;
using SplitProbe;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        Api.Store["cloth1.redress"] = true;
        o.AppendLine("store: " + string.Join(", ", System.Linq.Enumerable.Select(Api.Store, kv => kv.Key + "=" + kv.Value)));
    }
}
