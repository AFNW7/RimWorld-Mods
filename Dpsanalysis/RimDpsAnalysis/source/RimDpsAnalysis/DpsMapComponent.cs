using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimDpsAnalysis;

public sealed class DpsMapComponent : MapComponent
{
    private const int CacheMargin = 8;
    private const int MinLabelSpacingPixels = 28;
    private const float CursorSettleSeconds = 0.35f;
    private const float FullRefreshSeconds = 5f;
    private const double PreparationBudgetMs = 0.75d;
    private readonly List<DpsAttackProfile> attackers = new();
    private readonly List<Pawn> candidates = new();
    private readonly DpsRadialScan scan = new();
    private readonly Dictionary<IntVec3, DpsCellSummary> cellSummaries = new();
    private readonly Queue<IntVec3> cachedCells = new();
    private int remainingCacheChecks;
    private readonly DpsHitChance hitChance = new();
    private DpsTargetMode targetMode;
    private DpsCellSummary? currentCell;
    private Pawn? cellPawn;
    private float? pendingHitChance;
    private DpsReference currentReference = new();
    private Pawn? referencePawn;
    private DpsReferenceSelector? selector;
    private int scanRadius;
    private long scanPass;
    private int scanAttackerIndex;
    private bool scanInProgress;
    private bool preparingReference;
    private bool referenceReady;
    private int pawnPrepareIndex;
    private int buildingPrepareIndex;
    private int pawnPrepareLimit;
    private int buildingPrepareLimit;
    private float nextReferenceRefreshTime;
    private IntVec3 lastOverlayCenter = IntVec3.Invalid;
    private IntVec3 pendingCenter = IntVec3.Invalid;
    private float pendingCenterSince;
    private float nextFullRefreshTime;
    private DpsCellSummary? panelCell;
    private string panelText = string.Empty;
    private float panelHeight;
    private IntVec3 panelPosition = IntVec3.Invalid;

    public DpsMapComponent(Map map) : base(map) { }

    public override void MapComponentTick()
    {
        if ((!RimDpsAnalysisMod.Settings.Enabled || !RimDpsAnalysisMod.Settings.ShowCellOverlay)
            && (scanInProgress || cellSummaries.Count > 0))
        {
            ClearOverlayCache();
        }
    }

    public override void MapComponentOnGUI()
    {
        if (Find.CurrentMap != map)
        {
            return;
        }

        if (!DpsMapControlsPatch.IsInstalled)
        {
            DpsMapControlsPatch.DrawFallback();
        }

        if (!RimDpsAnalysisMod.Settings.Enabled || !RimDpsAnalysisMod.Settings.ShowCellOverlay)
        {
            // Game ticks are stopped when paused, but the toggle still works.
            if (scanInProgress || cellSummaries.Count > 0) ClearOverlayCache();
            return;
        }
        if (Event.current.type != EventType.Repaint)
        {
            return;
        }

        // An explicit change of target model invalidates even completed cells.
        // Ordinary rescans within one mode still replace results one at a time.
        if (targetMode != RimDpsAnalysisMod.Settings.TargetMode)
        {
            ClearOverlayCache();
            targetMode = RimDpsAnalysisMod.Settings.TargetMode;
        }

        var center = UI.MouseCell();
        if (!center.InBounds(map))
        {
            // Panning past the edge should not discard a long-running scan.
            pendingCenter = IntVec3.Invalid;
            return;
        }

        if (center != pendingCenter)
        {
            pendingCenter = center;
            pendingCenterSince = Time.realtimeSinceStartup;
        }

        var settings = RimDpsAnalysisMod.Settings;
        var radius = settings.UnlimitedRadius || CoversMap(settings.OverlayRadius)
            ? int.MaxValue : settings.OverlayRadius;
        var settled = Time.realtimeSinceStartup - pendingCenterSince >= CursorSettleSeconds;
        if (center == lastOverlayCenter && radius != scanRadius)
        {
            scanRadius = radius;
            if (!scan.TryPeek(radius, out _))
            {
                ResetPendingCell();
                if (scanInProgress) FinishScan();
            }
            else if (!scanInProgress)
            {
                StartScan();
            }
        }
        else if (settled && (center != lastOverlayCenter || (!scanInProgress && Time.realtimeSinceStartup >= nextFullRefreshTime)))
        {
            // Recenter a whole-map pass without repeatedly calculating the
            // same inner disk every time the player moves the cursor.
            if (!scanInProgress || radius != int.MaxValue || scanRadius != radius) scanPass++;
            lastOverlayCenter = center;
            scanRadius = radius;
            scan.Reset(center, map.Size);
            remainingCacheChecks = radius == int.MaxValue ? 0 : cachedCells.Count;
            ResetPendingCell();
            StartScan();
        }

        if (remainingCacheChecks > 0) TrimCacheBatch();
        if (scanInProgress && radius == scanRadius)
        {
            ProcessScanBatch();
        }

        DrawCellOverlay(center, radius);
    }

    private bool CoversMap(int radius)
    {
        // A typed radius that spans the diagonal works like the whole-map
        // switch at every cursor position, including the opposite corner.
        long width = map.Size.x - 1;
        long height = map.Size.z - 1;
        return (long)radius * radius >= width * width + height * height;
    }

    private void TrimCacheBatch()
    {
        // Never walk a whole map of cached cells in one repaint. Cells already
        // completed in this pass remain available if the radius grows again.
        var keepRadius = (float)scanRadius + CacheMargin;
        for (var i = 0; i < 32 && remainingCacheChecks > 0; i++, remainingCacheChecks--)
        {
            var cell = cachedCells.Dequeue();
            if (cell.InHorDistOf(lastOverlayCenter, keepRadius) || cellSummaries[cell].Pass == scanPass)
                cachedCells.Enqueue(cell);
            else
                cellSummaries.Remove(cell);
        }
    }

    private void StartScan()
    {
        scanInProgress = true;
        // Keep the ongoing ranking when the cursor moves. It does not depend
        // on the cursor location and restarting it would prevent results during
        // a large raid. A finished reference is refreshed on the next scan.
        if (!preparingReference && selector == null
            && (!referenceReady || Time.realtimeSinceStartup >= nextReferenceRefreshTime
                || (referencePawn != null && !IsCandidate(referencePawn))))
        {
            BeginReferencePreparation();
        }
    }

    private void BeginReferencePreparation()
    {
        attackers.Clear();
        candidates.Clear();
        // The game can add or remove objects while preparation is spread over
        // frames. Snapshot the initial upper bounds to avoid chasing growth.
        pawnPrepareLimit = map.mapPawns.AllPawnsSpawned.Count;
        buildingPrepareLimit = map.listerBuildings.allBuildingsColonist.Count;
        selector = null;
        referencePawn = null;
        pawnPrepareIndex = 0;
        buildingPrepareIndex = 0;
        preparingReference = true;
        referenceReady = false;
    }

    private void PrepareReferenceBatch()
    {
        // Cheap filtering can discard several walls per frame, but stop at
        // the first weapon, or when the time budget has been spent.
        var start = Stopwatch.GetTimestamp();
        var pawns = map.mapPawns.AllPawnsSpawned;
        var buildings = map.listerBuildings.allBuildingsColonist;
        for (var n = 0; n < 64; n++)
        {
            if (n > 0 && Stopwatch.GetElapsedTime(start).TotalMilliseconds >= PreparationBudgetMs) return;
            Thing source;
            if (pawnPrepareIndex < pawnPrepareLimit && pawnPrepareIndex < pawns.Count)
            {
                var pawn = pawns[pawnPrepareIndex++];
                if (targetMode == DpsTargetMode.StrongestEnemy && IsCandidate(pawn)) candidates.Add(pawn);
                if (!RimDpsAnalysisMod.Settings.IncludePawns || !IsDraftedPlayerPawn(pawn)) continue;
                source = pawn;
            }
            else if (RimDpsAnalysisMod.Settings.IncludeTurrets && buildingPrepareIndex < buildingPrepareLimit
                && buildingPrepareIndex < buildings.Count)
            {
                var building = buildings[buildingPrepareIndex++];
                if (building.Faction != Faction.OfPlayer ||
                    (building.def.building?.IsTurret != true && building.TryGetComp<CompTurretGun>() == null)) continue;
                source = building;
            }
            else
            {
                preparingReference = false;
                if (targetMode == DpsTargetMode.StrongestEnemy)
                    selector = new DpsReferenceSelector(attackers, candidates, IsCandidate);
                else
                    FinishReferenceSelection(null);
                return;
            }
            try
            {
                var profile = DpsCalculator.BuildProfile(source);
                if (profile != null && DpsCalculator.IsStillUsable(profile, map)) attackers.Add(profile);
            }
            catch (Exception ex) { LogUtil.Message($"读取攻击者失败：{ex.Message}"); }
            return;
        }
    }

    private void ProcessScanBatch()
    {
        // One candidate/weapon defense estimate OR one shooter/cell check per
        // repaint. Individual game API calls cannot be preempted.
        if (preparingReference)
        {
            PrepareReferenceBatch();
            return;
        }

        if (selector != null)
        {
            if (!selector.Finished) selector.Step();
            else FinishReferenceSelection(selector.ApplyBest());
            return;
        }

        // Only a recentered scan can encounter cells from this same pass.
        // Bound the skip work even if the previous center was nearly complete.
        IntVec3 cell;
        for (var skipped = 0; ; skipped++)
        {
            if (!scan.TryPeek(scanRadius, out cell))
            {
                FinishScan();
                return;
            }
            if (cell == lastOverlayCenter || !cellSummaries.TryGetValue(cell, out var done) || done.Pass != scanPass)
                break;
            if (skipped >= 64) return;
            scan.Advance();
        }

        var occupant = targetMode == DpsTargetMode.PerCell ? DpsHitChance.FindCellPawn(map, cell) : null;
        // A moving pawn can cross the cell while several shooters are being
        // processed. Discard only the incomplete work, never mix two targets.
        if (cellPawn != occupant) ResetPendingCell();
        if (currentCell == null)
        {
            if (referencePawn != null && !IsCandidate(referencePawn))
            {
                scanPass++;
                scan.Reset(lastOverlayCenter, map.Size);
                BeginReferencePreparation();
                return;
            }
            cellPawn = occupant;
            currentCell = new DpsCellSummary
            {
                Cell = cell,
                Pass = scanPass,
                Mode = targetMode,
                Reference = occupant != null ? ReadReference(occupant) : currentReference,
            };
            // Reading the gear panel gets its own frame.
            if (occupant != null) return;
        }

        if (attackers.Count > 0)
        {
            var attack = attackers[scanAttackerIndex];
            try
            {
                if (!TryCompleteAttack(currentCell, attack, occupant)) return;
            }
            catch (Exception ex) { LogUtil.Message($"计算 {attack.DisplayName} 的攻击贡献失败：{ex.Message}"); }
            pendingHitChance = null;
            scanAttackerIndex++;
        }

        if (scanAttackerIndex >= attackers.Count)
        {
            // Do not remove the previous result until the replacement is ready.
            currentCell.OverlayLabel = DpsNumberFormatter.Format(currentCell.ExpectedDps);
            if (cellSummaries.TryAdd(cell, currentCell)) cachedCells.Enqueue(cell);
            else cellSummaries[cell] = currentCell;
            ResetPendingCell();
            scan.Advance();
            if (!scan.TryPeek(scanRadius, out _)) FinishScan();
        }
    }

    private bool TryCompleteAttack(DpsCellSummary result, DpsAttackProfile attack, Pawn? occupant)
    {
        if (!DpsCalculator.IsStillUsable(attack, map)) return true;

        var chance = pendingHitChance ?? hitChance.Calculate(attack.Source, attack.Verb,
            result.Cell, result.Reference.BodySize, occupant);
        if (chance <= 0f || !float.IsFinite(chance)) return true;

        // Only reachable real targets need per-weapon armor work. Defer that
        // operation so it never shares a repaint with the ray check.
        if (occupant != null && !pendingHitChance.HasValue)
        {
            pendingHitChance = chance;
            return false;
        }

        var damage = result.Mode switch
        {
            DpsTargetMode.StrongestEnemy => attack.DamageAfterDefense,
            DpsTargetMode.PerCell when occupant != null => DpsDefenseCalculator.ExpectedDamage(occupant, attack),
            _ => attack.DamagePerShot,
        };
        var expected = chance * damage * attack.BurstCount / attack.CycleSeconds;
        if (!float.IsFinite(expected) || expected < 0f) return true;

        (result.Snapshots ??= new()).Add(new DpsSnapshot
        {
            DisplayName = attack.DisplayName,
            HitChance = chance,
            TheoreticalDps = attack.TheoreticalDps,
            ExpectedDps = expected,
        });
        result.TheoreticalDps += attack.TheoreticalDps;
        result.ExpectedDps += expected;
        return true;
    }

    private void ResetPendingCell()
    {
        scanAttackerIndex = 0;
        currentCell = null;
        cellPawn = null;
        pendingHitChance = null;
    }

    private void FinishReferenceSelection(Pawn? bestCandidate)
    {
        selector = null;
        candidates.Clear();
        referencePawn = bestCandidate;
        referenceReady = true;
        nextReferenceRefreshTime = Time.realtimeSinceStartup + FullRefreshSeconds;
        if (bestCandidate != null)
            currentReference = ReadReference(bestCandidate);
        else if (targetMode == DpsTargetMode.PerCell)
            currentReference = new DpsReference { DisplayName = "空格，按 0% 护甲、100% 承伤估算" };
        else
        {
            currentReference = new DpsReference();
            if (attackers.Count == 0) currentReference.DisplayName = "暂无可用的远程攻击者";
        }
    }

    private static DpsReference ReadReference(Pawn pawn)
    {
        var result = new DpsReference { DisplayName = "面板属性读取失败" };
        try
        {
            result.BodySize = pawn.BodySize;
            result.DisplayName = pawn.LabelCap;
            result.IncomingDamageFactor = pawn.GetStatValue(StatDefOf.IncomingDamageFactor);
            result.SharpArmor = DpsDefenseCalculator.OverallArmor(pawn, StatDefOf.ArmorRating_Sharp);
            result.BluntArmor = DpsDefenseCalculator.OverallArmor(pawn, StatDefOf.ArmorRating_Blunt);
            result.HeatArmor = DpsDefenseCalculator.OverallArmor(pawn, StatDefOf.ArmorRating_Heat);
            result.HasPawn = true;
        }
        catch (Exception ex)
        {
            LogUtil.Message($"读取参考对象属性失败：{ex.Message}");
        }
        return result;
    }

    private void FinishScan()
    {
        scanInProgress = false;
        nextFullRefreshTime = Time.realtimeSinceStartup + FullRefreshSeconds;
    }

    private void ClearOverlayCache()
    {
        ResetPendingCell();
        cellSummaries.Clear();
        cachedCells.Clear();
        remainingCacheChecks = 0;
        scan.Clear();
        attackers.Clear();
        candidates.Clear();
        lastOverlayCenter = IntVec3.Invalid;
        pendingCenter = IntVec3.Invalid;
        scanInProgress = false;
        selector = null;
        referencePawn = null;
        panelCell = null;
        panelPosition = IntVec3.Invalid;
        preparingReference = false;
        referenceReady = false;
        nextFullRefreshTime = 0f;
    }

    private void DrawCellOverlay(IntVec3 center, int radius)
    {
        // Clip to both the camera and the map before visiting any cells.
        // Clamp axis spans first so even int.MaxValue cannot overflow bounds.
        var camera = Find.CameraDriver;
        var view = camera.CurrentViewRect;
        var maxX = map.Size.x - 1;
        var maxZ = map.Size.z - 1;
        var left = Math.Max(view.minX, center.x - Math.Min(radius, center.x));
        var right = Math.Min(view.maxX, center.x + Math.Min(radius, maxX - center.x));
        var bottom = Math.Max(view.minZ, center.z - Math.Min(radius, center.z));
        var top = Math.Min(view.maxZ, center.z + Math.Min(radius, maxZ - center.z));
        // Drawing thousands of tiny overlapping text labels costs much more
        // than the scan. Keep the old 16-cell overlay density for small areas.
        // Anchor sparse labels to map coordinates so moving the cursor doesn't
        // shift every number on the screen.
        // This never changes which cells are computed or stored.
        var step = 1;
        if ((long)(right - left + 1) * (top - bottom + 1) > 33 * 33)
        {
            step = (int)Math.Ceiling(MinLabelSpacingPixels / Math.Max(1f, camera.CellSizePixels));
            left += (step - left % step) % step;
            bottom += (step - bottom % step) % step;
        }
        var squaredRadius = (long)radius * radius;
        for (var z = bottom; z <= top && cellSummaries.Count != 0; z += step)
        {
            long dz = z - center.z;
            var rowLimit = squaredRadius - dz * dz;
            for (var x = left; x <= right; x += step)
            {
                long dx = x - center.x;
                if (dx * dx > rowLimit || !cellSummaries.TryGetValue(new IntVec3(x, 0, z), out var item)) continue;
                if (step > 1 && Math.Abs(dx) < step && Math.Abs(dz) < step) continue;
                GenMapUI.DrawThingLabel(GenMapUI.LabelDrawPosFor(item.Cell), item.OverlayLabel, ColorForDps(item.ExpectedDps));
            }
        }

        cellSummaries.TryGetValue(center, out var selectedCell);
        if (step > 1 && selectedCell != null && view.Contains(center))
            GenMapUI.DrawThingLabel(GenMapUI.LabelDrawPosFor(center), selectedCell.OverlayLabel, ColorForDps(selectedCell.ExpectedDps));
        if (RimDpsAnalysisMod.Settings.ShowSummaryPanel)
            DrawCellDetailsPanel(center, selectedCell);
    }

    private static Color ColorForDps(float dps)
    {
        if (dps >= 20f) return new Color(1f, 0.35f, 0.2f);
        if (dps >= 5f) return new Color(1f, 0.82f, 0.25f);
        return new Color(0.65f, 1f, 0.65f);
    }

    private string FormatDetails(IntVec3 center, DpsCellSummary? cell)
    {
        var mode = (cell?.Mode ?? targetMode) == DpsTargetMode.PerCell ? "逐格小人" : "最强敌人";
        var text = new StringBuilder().AppendLine($"DPS 分析格 ({center.x}, {center.z})　{mode}");
        if (cell == null) return text.Append("正在计算集火伤害…").ToString();

        text.AppendLine($"计算目标　{cell.Reference.DisplayName}");
        if (cell.Reference.HasPawn)
            text.AppendLine($"整体护甲　锐 {cell.Reference.SharpArmor:0.#%}　钝 {cell.Reference.BluntArmor:0.#%}　热 {cell.Reference.HeatArmor:0.#%}　承伤 ×{cell.Reference.IncomingDamageFactor:0.###}");
        text.Append($"集火期望 DPS　{cell.OverlayLabel}　　理论 DPS　{DpsNumberFormatter.Format(cell.TheoreticalDps)}");
        var lines = cell.Snapshots;
        if (lines == null) return text.AppendLine().Append("当前没有攻击者能命中此格（0 DPS）").ToString();
        lines.Sort(static (a, b) => b.ExpectedDps.CompareTo(a.ExpectedDps));
        const int maxDetails = 12;
        for (var i = 0; i < lines.Count && i < maxDetails; i++)
        {
            var item = lines[i];
            text.AppendLine().Append($"{item.DisplayName}　{DpsNumberFormatter.Format(item.ExpectedDps)}/s（命中 {item.HitChance:0.#%}，理论 {DpsNumberFormatter.Format(item.TheoreticalDps)}/s）");
        }
        if (lines.Count > maxDetails) text.AppendLine().Append($"……另外 {lines.Count - maxDetails} 个攻击者");
        return text.ToString();
    }

    private void DrawCellDetailsPanel(IntVec3 center, DpsCellSummary? cell)
    {
        var oldColor = GUI.color;
        var oldAnchor = Text.Anchor;
        var oldFont = Text.Font;
        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.UpperLeft;
        const float width = 430f;
        if (panelCell != cell || center != panelPosition)
        {
            panelText = FormatDetails(center, cell);
            panelHeight = Text.CalcHeight(panelText, width - 16f) + 20f;
            panelPosition = center;
            panelCell = cell;
        }
        var height = panelHeight;
        var screenPosition = GenMapUI.LabelDrawPosFor(center);
        const float gap = 18f;
        var x = screenPosition.x - width - gap;
        if (x < 8f) x = screenPosition.x + gap;
        var y = screenPosition.y + gap;
        if (y + height > UI.screenHeight - 8f) y = screenPosition.y - height - gap;
        x = Mathf.Clamp(x, 8f, UI.screenWidth - width - 8f);
        y = Mathf.Clamp(y, 8f, UI.screenHeight - height - 8f);
        var rect = new Rect(x, y, width, height);

        GUI.color = new Color(0f, 0f, 0f, 0.84f);
        GUI.DrawTexture(rect, BaseContent.WhiteTex);
        GUI.color = Color.white;
        Widgets.Label(rect.ContractedBy(8f), panelText);
        Text.Font = oldFont;
        Text.Anchor = oldAnchor;
        GUI.color = oldColor;
    }

    private static bool IsDraftedPlayerPawn(Pawn pawn)
    {
        return pawn.Spawned && !pawn.Dead && !pawn.Downed && pawn.Drafted && pawn.Faction == Faction.OfPlayer;
    }

    private bool IsCandidate(Pawn pawn)
    {
        return pawn.Spawned && pawn.Map == map && !pawn.Dead && !pawn.Downed
            && pawn.HostileTo(Faction.OfPlayer) && !pawn.Fogged() && !pawn.IsHiddenFromPlayer()
            && !pawn.IsPsychologicallyInvisible();
    }
}
