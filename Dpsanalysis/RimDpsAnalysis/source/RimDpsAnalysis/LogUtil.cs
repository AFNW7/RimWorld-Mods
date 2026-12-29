using Verse;

namespace RimDpsAnalysis;

internal static class LogUtil
{
    private const string Prefix = "[RimDpsAnalysis] ";

    public static void Message(string text)
    {
        if (RimDpsAnalysisMod.Settings?.EnableDebugLog == true)
        {
            Log.Message(Prefix + text);
        }
    }

    public static void Warning(string text) => Log.Warning(Prefix + text);

    public static void Error(string text) => Log.Error(Prefix + text);
}
