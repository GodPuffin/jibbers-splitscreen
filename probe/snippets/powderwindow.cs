// Sets the mod's PowderWindow setting for this run of the game only (not saved to the config file), for comparing
// powder window sizes: a level loaded afterwards gets a window of Cells cells. Prints the value before and after.
using System;
using System.Linq;
using System.Reflection;
using System.Text;

public static class Script
{
    const int Cells = 64;

    public static void Run(StringBuilder o)
    {
        var mod = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "JibbersSplitscreen");
        var entry = (BepInEx.Configuration.ConfigEntry<int>)mod.GetType("JibbersSplitscreen.Plugin").GetField("PowderWindow", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        int was = entry.Value;
        bool save = entry.ConfigFile.SaveOnConfigSet;
        entry.ConfigFile.SaveOnConfigSet = false;
        entry.Value = Cells;
        entry.ConfigFile.SaveOnConfigSet = save;
        o.AppendLine($"PowderWindow {was} -> {entry.Value} for this run (config file not saved)");
    }
}
