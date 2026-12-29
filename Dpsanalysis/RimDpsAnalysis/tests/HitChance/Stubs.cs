using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public static class Mathf
    {
        public static float Clamp01(float x) => Math.Clamp(x, 0f, 1f);
        public static float Clamp(float x, float min, float max) => Math.Clamp(x, min, max);
        public static float Max(float a, float b) => Math.Max(a, b);
    }
}

namespace Verse
{
    using RimWorld;
    public readonly record struct IntVec3(int x, int y, int z)
    {
        public bool InBounds(Map map) => x >= 0 && z >= 0 && x < 30 && z < 30;
        public float DistanceTo(IntVec3 other) => MathF.Sqrt((x-other.x)*(x-other.x) + (z-other.z)*(z-other.z));
        public bool Standable(Map map) => !map.Walls.Contains(this);
        public bool Roofed(Map map) => false;
        public RoofDef GetRoof(Map map) => null;
        public Room GetRoom(Map map) => null;
        public bool AnyGas(Map map, GasType type) => map.Smoke.Contains(this);
    }
    public enum GasType { BlindSmoke }
    public enum PsychGlow { Dark, Lit, Overlit }
    public enum ThingCategory { Pawn }
    public class RoofDef { public bool isNatural, isThickRoof; }
    public class Room { public bool PsychologicallyOutdoors; }
    public sealed class GlowGrid { public PsychGlow PsychGlowAt(IntVec3 p) => PsychGlow.Lit; }
    public sealed class SkyManager { public float CurSkyGlow = 1; }
    public sealed class WeatherManager { public float CurWeatherAccuracyMultiplier = 1; }
    public sealed class Map
    {
        public readonly HashSet<IntVec3> Walls = new();
        public readonly HashSet<IntVec3> Smoke = new();
        public readonly HashSet<(IntVec3, IntVec3)> Sight = new();
        public readonly Dictionary<(IntVec3, IntVec3), List<IntVec3>> Leans = new();
        public readonly ThingGrid thingGrid = new();
        public readonly GlowGrid glowGrid = new();
        public readonly SkyManager skyManager = new();
        public readonly WeatherManager weatherManager = new();
        public float Cover;
    }
    public sealed class ThingGrid
    {
        private readonly Dictionary<IntVec3, List<Thing>> cells = new();
        public List<Thing> ThingsListAtFast(IntVec3 c) => cells.TryGetValue(c, out var list) ? list : new List<Thing>();
        public void Add(Thing t) { if (!cells.TryGetValue(t.Position, out var list)) cells[t.Position] = list = new(); list.Add(t); }
        public bool CellContains(IntVec3 c, ThingCategory category) => ThingsListAtFast(c).Exists(x => x is Pawn);
    }
    public class Thing
    {
        public Map Map;
        public IntVec3 Position;
        public bool Spawned = true;
        public float StatValue = 0;
        public CellRect OccupiedRect() => CellRect.SingleCell(Position);
        public virtual bool HostileTo(Thing other) => false;
        public T TryGetComp<T>() where T : class => null;
        public float GetStatValue(StatDef stat) => StatValue;
    }
    public class Pawn : Thing
    {
        public bool Dead, Invisible, Hostile, Hidden, Fog; public bool Fogged() => Fog;
        public bool HostileTo(Faction other) => Hostile;
    }
    public readonly struct CellRect
    {
        private readonly IntVec3 cell;
        private CellRect(IntVec3 c) => cell = c;
        public static CellRect SingleCell(IntVec3 c) => new(c);
        public bool Contains(IntVec3 c) => cell == c;
        public IEnumerator<IntVec3> GetEnumerator() { yield return cell; }
    }
    public readonly struct LocalTargetInfo
    {
        public Thing Thing { get; }
        private readonly IntVec3 cell;
        public IntVec3 Cell => Thing?.Position ?? cell;
        public LocalTargetInfo(IntVec3 c) { cell = c; Thing = null; }
        public LocalTargetInfo(Thing thing) { Thing = thing; cell = default; }
    }
    public readonly struct ShootLine
    {
        public IntVec3 Source { get; }
        public IntVec3 Dest { get; }
        public ShootLine(IntVec3 source, IntVec3 dest) { Source = source; Dest = dest; }
        public IEnumerable<IntVec3> Points() { yield return Source; yield return Dest; }
    }
    public sealed class VerbProperties
    {
        public bool mustCastOnOpenGround, canGoWild = true;
        public float Accuracy = 1, MinRange = 0;
        public float EffectiveMinRange(bool allowAdjacentShot) => Math.Max(MinRange, allowAdjacentShot ? 0f : 1.421f);
        public float GetHitChanceFactor(Thing weapon, float distance) => Accuracy;
    }
    public sealed class Verb
    {
        public Thing caster, EquipmentSource;
        public VerbProperties verbProps = new();
        public float Range = 20;
        public bool CanHitPawn = true;
        public int PawnTests;
        public bool OutOfRange(IntVec3 source, LocalTargetInfo t, CellRect rect) => source.DistanceTo(t.Cell) > Range || source.DistanceTo(t.Cell) < verbProps.MinRange;
        public bool CanHitTarget(LocalTargetInfo t) { PawnTests++; return CanHitPawn; }
        public bool TryFindShootLineFromTo(IntVec3 source, LocalTargetInfo target, out ShootLine line)
        {
            if (GenSight.LineOfSight(source, target.Cell, caster.Map, true))
            { line = new(source, target.Cell); return true; }
            if (caster is Pawn)
            {
                var leans = new List<IntVec3>();
                ShootLeanUtility.LeanShootingSourcesFromTo(source, target.Cell, caster.Map, leans);
                foreach (var src in leans)
                    if (GenSight.LineOfSight(src, target.Cell, caster.Map, true)) { line = new(src, target.Cell); return true; }
            }
            line = default;
            return false;
        }
    }
    public static class ShootLeanUtility
    {
        public static void LeanShootingSourcesFromTo(IntVec3 source, IntVec3 target, Map map, List<IntVec3> list)
        {
            list.Clear();
            if (map.Leans.TryGetValue((source, target), out var positions)) list.AddRange(positions);
        }
    }
    public static class GenSight
    {
        public static bool LineOfSight(IntVec3 source, IntVec3 dest, Map map, bool skipFirstCell = false) => map.Sight.Contains((source, dest));
    }
    public readonly struct ShotReport
    {
        public static float Chance = 0.42f;
        public static int Calls;
        public float TotalEstimatedHitChance => Chance;
        public static ShotReport HitReportFor(Thing caster, Verb verb, LocalTargetInfo target) { Calls++; return new(); }
        public static float HitFactorFromShooter(Thing caster, float distance) => 1;
    }
    public static class CoverUtility
    {
        public static float CalculateOverallBlockChance(LocalTargetInfo target, IntVec3 shooter, Map map) => map.Cover;
    }
    public static class DarklightUtility { public static bool IsDarklightAt(IntVec3 c, Map m) => false; }
    public static class ModsConfig { public static bool IdeologyActive; }
}
namespace RimWorld
{
    using Verse;
    public sealed class Faction { public static readonly Faction OfPlayer = new(); }
    public class StatDef {}
    public static class StatDefOf
    {
        public static readonly StatDef ShootingAccuracyOutdoorsLitOffset = new(), ShootingAccuracyOutdoorsDarkOffset = new(),
            ShootingAccuracyIndoorsDarkOffset = new(), ShootingAccuracyIndoorsLitOffset = new();
    }
    public class CompUniqueWeapon { public bool IgnoreAccuracyMaluses; }
    public static class InvisibilityUtility { public static bool IsPsychologicallyInvisible(this Pawn pawn) => pawn.Invisible; public static bool IsHiddenFromPlayer(this Pawn pawn) => pawn.Hidden; }
}
