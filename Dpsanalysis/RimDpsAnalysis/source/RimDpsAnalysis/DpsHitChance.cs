using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimDpsAnalysis;

// Never move a live pawn. A null target means a standing hypothetical pawn
// even if a different pawn currently occupies the cell.
internal sealed class DpsHitChance
{
    private readonly List<IntVec3> leanSources = new();
    private readonly List<IntVec3> leanDestinations = new();

    // Pick one subject for the whole cell, independent of the current shooter.
    // Downed pawns still have a real posture and armor in per-cell mode.
    public static Pawn? FindCellPawn(Map map, IntVec3 cell)
    {
        Pawn? fallback = null;
        var things = map.thingGrid.ThingsListAtFast(cell);
        for (var i = 0; i < things.Count; i++)
        {
            if (things[i] is not Pawn pawn || !pawn.Spawned || pawn.Map != map || pawn.Dead
                || pawn.Fogged() || pawn.IsHiddenFromPlayer() || pawn.IsPsychologicallyInvisible())
            {
                continue;
            }
            if (pawn.HostileTo(Faction.OfPlayer)) return pawn;
            fallback ??= pawn;
        }
        return fallback;
    }

    public float Calculate(Thing attacker, Verb verb, IntVec3 cell, float referenceBodySize, Pawn? targetPawn)
    {
        var map = attacker.Map;
        if (map == null || !attacker.Spawned || !cell.InBounds(map)
            || attacker.OccupiedRect().Contains(cell))
        {
            return 0f;
        }

        if (targetPawn != null)
        {
            var target = new LocalTargetInfo(targetPawn);
            if (!verb.CanHitTarget(target))
            {
                return 0f;
            }

            return Mathf.Clamp01(ShotReport.HitReportFor(attacker, verb, target).TotalEstimatedHitChance);
        }

        var cellTarget = new LocalTargetInfo(cell);
        if (verb.OutOfRange(attacker.Position, cellTarget, CellRect.SingleCell(cell)))
        {
            return 0f;
        }

        // A hypothetical standing enemy cannot be shot at adjacent range by
        // most pawn-held projectile weapons (VerbUtility.AllowAdjacentShot).
        var enemyMinRange = verb.verbProps.EffectiveMinRange(attacker is not Pawn);
        if (attacker.Position.DistanceTo(cell) < enemyMinRange)
        {
            return 0f;
        }

        // A pawn cannot stand inside an impassable wall. This also prevents a
        // target-side lean from incorrectly making the wall cell hittable.
        if (!cell.Standable(map)
            || (verb.verbProps.mustCastOnOpenGround && map.thingGrid.CellContains(cell, ThingCategory.Pawn)))
        {
            return 0f;
        }

        if (!TryFindPawnShootLine(attacker, verb, cellTarget, out var line))
        {
            return 0f;
        }

        return CalculateStandingPawnChance(attacker, verb, cellTarget, line, referenceBodySize);
    }

    private bool TryFindPawnShootLine(Thing attacker, Verb verb, LocalTargetInfo target, out ShootLine line)
    {
        // Fast path handles normal visibility and the shooter's own lean.
        if (verb.TryFindShootLineFromTo(attacker.Position, target, out line))
        {
            return true;
        }

        // A cell target cannot lean. Test the positions vanilla would consider
        // for a Pawn at the cell, preserving the shooter's real firing points.
        if (attacker is Pawn)
        {
            if (TryFindLeaningDestination(attacker.Position, target.Cell, attacker.Map, verb, out line))
            {
                return true;
            }

            ShootLeanUtility.LeanShootingSourcesFromTo(attacker.Position, target.Cell, attacker.Map, leanSources);
            for (var i = 0; i < leanSources.Count; i++)
            {
                if (TryFindLeaningDestination(leanSources[i], target.Cell, attacker.Map, verb, out line))
                {
                    return true;
                }
            }
        }
        else
        {
            foreach (var source in attacker.OccupiedRect())
            {
                if (TryFindLeaningDestination(source, target.Cell, attacker.Map, verb, out line))
                {
                    return true;
                }
            }
        }

        line = default;
        return false;
    }

    private bool TryFindLeaningDestination(IntVec3 source, IntVec3 cell, Map map, Verb verb, out ShootLine line)
    {
        ShootLeanUtility.LeanShootingSourcesFromTo(cell, source, map, leanDestinations);
        for (var i = 0; i < leanDestinations.Count; i++)
        {
            var destination = leanDestinations[i];
            if ((!verb.verbProps.mustCastOnOpenGround
                    || (destination.Standable(map) && !map.thingGrid.CellContains(destination, ThingCategory.Pawn)))
                && GenSight.LineOfSight(source, destination, map, skipFirstCell: true))
            {
                line = new ShootLine(source, destination);
                return true;
            }
        }

        line = default;
        return false;
    }

    private static float CalculateStandingPawnChance(Thing attacker, Verb verb, LocalTargetInfo target,
        ShootLine line, float bodySize)
    {
        var map = attacker.Map;
        var distance = attacker.Position.DistanceTo(target.Cell);
        var ignoreMaluses = verb.EquipmentSource?.TryGetComp<CompUniqueWeapon>()?.IgnoreAccuracyMaluses == true;
        var shooter = verb.verbProps.canGoWild ? ShotReport.HitFactorFromShooter(attacker, distance) : 1f;
        var equipment = verb.verbProps.GetHitChanceFactor(verb.EquipmentSource, distance);
        var weather = !ignoreMaluses && (!attacker.Position.Roofed(map) || !target.Cell.Roofed(map))
            ? map.weatherManager.CurWeatherAccuracyMultiplier : 1f;
        var gas = 1f;
        if (!ignoreMaluses)
        {
            foreach (var point in line.Points())
            {
                if (point.AnyGas(map, GasType.BlindSmoke))
                {
                    gas = 0.7f;
                    break;
                }
            }
        }

        var aim = Mathf.Max(shooter * equipment * weather * gas + DarknessOffset(attacker, target.Cell, map), 0.0201f);
        var coverChance = CoverUtility.CalculateOverallBlockChance(target, attacker.Position, map);
        return Mathf.Clamp01(aim * Mathf.Clamp(bodySize, 0.5f, 2f) * (1f - coverChance));
    }

    private static float DarknessOffset(Thing attacker, IntVec3 cell, Map map)
    {
        if (!ModsConfig.IdeologyActive)
        {
            return 0f;
        }

        var roof = cell.GetRoof(map);
        var outdoors = (roof == null || (!roof.isNatural && !roof.isThickRoof))
            && (cell.GetRoom(map)?.PsychologicallyOutdoors ?? false);
        if (outdoors)
        {
            return attacker.GetStatValue(map.skyManager.CurSkyGlow > 0.35f
                ? StatDefOf.ShootingAccuracyOutdoorsLitOffset
                : StatDefOf.ShootingAccuracyOutdoorsDarkOffset);
        }

        var glow = map.glowGrid.PsychGlowAt(cell);
        var darklight = DarklightUtility.IsDarklightAt(cell, map);
        if (glow == PsychGlow.Dark || darklight)
        {
            return attacker.GetStatValue(StatDefOf.ShootingAccuracyIndoorsDarkOffset);
        }

        return glow == PsychGlow.Lit
            ? attacker.GetStatValue(StatDefOf.ShootingAccuracyIndoorsLitOffset)
            : 0f;
    }
}
