// Prints what resetwhen has recorded so far, leaving it on.
using System;
using System.Collections.Generic;
using System.Text;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        var records = AppDomain.CurrentDomain.GetData("resetwhen.records") as List<string>;
        if (records == null) { o.AppendLine("not on"); return; }
        o.AppendLine($"{records.Count} resets recorded");
        foreach (var r in records) o.AppendLine(r);
    }
}
