using System;
using UnityEngine;
using Verse;

namespace RimDpsAnalysis;

public sealed class RimDpsAnalysisSettings : ModSettings
{
    private const int MinOverlayRadius = 1;
    private const int QuickRadiusMax = 64;
    private const int DefaultOverlayRadius = 8;

    public bool Enabled = true;
    public bool IncludePawns = true;
    public bool IncludeTurrets = true;
    // Kept for save compatibility with the first prototype. Individual labels
    // are no longer drawn because the overlay is centered on the cursor cell.
    public bool ShowIndividualLabels;
    public bool ShowSummaryPanel = true;
    public bool ShowCellOverlay;
    public int OverlayRadius = DefaultOverlayRadius;
    public bool UnlimitedRadius;
    public bool EnableDebugLog;
    public DpsTargetMode TargetMode = DpsTargetMode.StrongestEnemy;

    private Vector2 scrollPosition;
    private float contentHeight;
    private string radiusBuffer = null!;

    public override void ExposeData()
    {
        Scribe_Values.Look(ref Enabled, nameof(Enabled), true);
        Scribe_Values.Look(ref IncludePawns, nameof(IncludePawns), true);
        Scribe_Values.Look(ref IncludeTurrets, nameof(IncludeTurrets), true);
        Scribe_Values.Look(ref ShowIndividualLabels, nameof(ShowIndividualLabels), false);
        Scribe_Values.Look(ref ShowSummaryPanel, nameof(ShowSummaryPanel), true);
        Scribe_Values.Look(ref ShowCellOverlay, nameof(ShowCellOverlay), false);
        Scribe_Values.Look(ref OverlayRadius, nameof(OverlayRadius), DefaultOverlayRadius);
        OverlayRadius = Math.Max(OverlayRadius, MinOverlayRadius);
        Scribe_Values.Look(ref UnlimitedRadius, nameof(UnlimitedRadius), false);
        radiusBuffer = null!;
        Scribe_Values.Look(ref EnableDebugLog, nameof(EnableDebugLog), false);
        Scribe_Values.Look(ref TargetMode, nameof(TargetMode), DpsTargetMode.StrongestEnemy);
    }

    public void Draw(Rect rect)
    {
        // Dialog_ModSettings already reserves space for the title and close button.
        // Keep the list in one scrollable column even at high UI scales.
        var contentRect = new Rect(0f, 0f, rect.width - 20f, Mathf.Max(rect.height, contentHeight));
        Widgets.BeginScrollView(rect, ref scrollPosition, contentRect);
        var listing = new Listing_Standard { maxOneColumn = true, verticalSpacing = 5f };
        listing.Begin(contentRect);
        listing.CheckboxLabeled("启用地图 DPS 分析", ref Enabled);
        listing.CheckboxLabeled("显示鼠标周围 DPS 网格", ref ShowCellOverlay,
            "也可用地图右下角的按钮开关网格。");
        listing.CheckboxLabeled("不限半径（整张地图）", ref UnlimitedRadius,
            "以光标格为起点，逐步扫描整张地图。取消勾选后恢复之前的显示半径。");
        if (UnlimitedRadius)
        {
            listing.Label("全图扫描耗时较长，数值会从光标格向外逐步显示。");
        }
        else
        {
            // Limit only the slider position. Repainting must preserve larger typed values.
            var sliderPosition = Math.Min(OverlayRadius, QuickRadiusMax);
            var selected = (int)Math.Round(listing.SliderLabeled($"显示半径　{OverlayRadius} 格",
                sliderPosition, MinOverlayRadius, QuickRadiusMax,
                tooltip: $"滑条可选 {MinOverlayRadius}–{QuickRadiusMax} 格。更大的半径可在下方输入，范围越大刷新越慢。"));
            if (selected != sliderPosition)
            {
                OverlayRadius = selected;
                radiusBuffer = null!;
            }
            listing.TextFieldNumericLabeled("自定义半径（格）", ref OverlayRadius, ref radiusBuffer, min: MinOverlayRadius);
        }
        listing.CheckboxLabeled("显示光标格来源明细", ref ShowSummaryPanel);
        listing.GapLine(18f);
        listing.Label("计算目标");
        if (listing.RadioButton("最强敌人（全网格统一）", TargetMode == DpsTargetMode.StrongestEnemy))
            TargetMode = DpsTargetMode.StrongestEnemy;
        if (listing.RadioButton("逐格小人（含友军）", TargetMode == DpsTargetMode.PerCell))
            TargetMode = DpsTargetMode.PerCell;

        listing.Label(TargetMode == DpsTargetMode.StrongestEnemy
            ? "假设最能抵挡己方火力的可见敌人站在每一格，统一使用其体型和防护。无可用敌人时按 0 护甲、100% 承伤估算。"
            : "按每格小人的实际体型、姿态和防护计算。同格有多人时优先敌人。空格按 0 护甲、100% 承伤估算。");
        listing.GapLine(18f);
        listing.Label("火力来源");
        listing.CheckboxLabeled("纳入已征召的己方小人", ref IncludePawns);
        listing.CheckboxLabeled("纳入己方防御炮台", ref IncludeTurrets);
        listing.GapLine(18f);
        listing.CheckboxLabeled("启用调试日志", ref EnableDebugLog);
        listing.Gap(12f);

        if (listing.ButtonText("恢复默认设置"))
        {
            Enabled = true;
            IncludePawns = true;
            IncludeTurrets = true;
            ShowIndividualLabels = false;
            ShowSummaryPanel = true;
            ShowCellOverlay = false;
            OverlayRadius = DefaultOverlayRadius;
            UnlimitedRadius = false;
            radiusBuffer = null!;
            EnableDebugLog = false;
            TargetMode = DpsTargetMode.StrongestEnemy;
        }

        contentHeight = listing.CurHeight;
        listing.End();
        Widgets.EndScrollView();
    }
}
