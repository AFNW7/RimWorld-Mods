using UnityEngine;
using Verse;

namespace RimDpsAnalysis;

public sealed class RimDpsAnalysisMod : Mod
{
    public static RimDpsAnalysisSettings Settings { get; private set; } = null!;

    public RimDpsAnalysisMod(ModContentPack content) : base(content)
    {
        Settings = GetSettings<RimDpsAnalysisSettings>();
        DpsMapControlsPatch.Install();
        LogUtil.Message("已加载。使用地图控制栏中的 DPS 显示按钮开启网格。");
    }

    public override string SettingsCategory() => "RimDpsAnalysis";

    public override void DoSettingsWindowContents(Rect inRect)
    {
        // RimWorld calls WriteSettings when the settings dialog closes.
        Settings.Draw(inRect.ContractedBy(12f));
    }
}
