// Narrow headless doubles for a single map and a circular overlay.
// The real map component drives all queueing, target selection and rendering.
namespace UnityEngine
{
    public static class Time { public static float realtimeSinceStartup; }
    public enum EventType { Layout, Repaint }
    public sealed class Event { public static readonly Event current = new(); public EventType type = EventType.Repaint; }
    public readonly record struct Color(float r, float g, float b, float a = 1f) { public static Color white => new(1,1,1); }
    public readonly record struct Rect(float x, float y, float width, float height) { public Rect ContractedBy(float _) => this; }
    public readonly record struct Vector2(float x, float y);
    public enum TextAnchor { UpperLeft }
    public static class GUI { public static Color color; public static void DrawTexture(Rect rect, object tex) { } }
    public static class Mathf
    {
        public static float Clamp(float value, float low, float high) => Math.Clamp(value, low, high);
        public static float Max(float x, float y) => Math.Max(x, y);
    }
}

namespace Verse
{
    using UnityEngine;
    using RimWorld;

    public static class BaseContent { public static readonly object WhiteTex = new(); }
    public enum GameFont { Tiny }
    public static class Text
    {
        public static TextAnchor Anchor;
        public static GameFont Font;
        public static float CalcHeight(string label, float width) => 100;
    }
    public static class UI
    {
        public const int screenWidth = 1280, screenHeight = 900;
        public static IntVec3 Cursor;
        public static IntVec3 MouseCell() => Cursor;
    }
    public static class Widgets
    {
        public static string Panel = "";
        public static void Label(Rect rect, string label) => Panel = label;
        public static void BeginScrollView(Rect rect, ref Vector2 pos, Rect content) { }
        public static void EndScrollView() { }
    }
    public class ModSettings { public virtual void ExposeData() { } }
    public static class Scribe_Values
    {
        public static bool Loading;
        public static readonly Dictionary<string,object> Values = new();
        public static void Look<T>(ref T value, string key, T fallback) where T : struct
        {
            if (Loading) value = (T)Values.GetValueOrDefault(key, fallback);
            else Values[key] = value;
        }
    }
    public sealed class Listing_Standard
    {
        public static string Choice = "";
        public static float? SliderValue;
        public static int? NumericInput;
        public static string NumericText = "";
        public float SliderLabeled(string label, float val, float min, float max, float labelPct = .5f, string? tooltip = null)
            => Math.Clamp(SliderValue ?? val, min, max);
        public void TextFieldNumericLabeled(string label, ref int val, ref string buffer, float min = 0f, float max = 1E+09f)
        {
            buffer ??= val.ToString();
            if (NumericInput is int input)
            {
                val = Math.Clamp(input, (int)min, (int)max);
                buffer = val.ToString();
            }
            NumericText = buffer;
        }
        public float CurHeight, verticalSpacing;
        public bool maxOneColumn;
        public void Begin(Rect rect) { }
        public void End() { }
        public void CheckboxLabeled(string label, ref bool value, string tip = "")
        {
            if (label.StartsWith(Choice)) value = !value;
        }
        public void GapLine(float n) { }
        public void Gap(float n) { }
        public void Label(string label) { }
        public bool RadioButton(string label, bool active) => label.StartsWith(Choice);
        public bool ButtonText(string label) => label.StartsWith(Choice);
    }
    public static class GenMapUI
    {
        public static readonly Dictionary<IntVec3, string> Labels = new();
        public static IntVec3 LabelDrawPosFor(IntVec3 cell) => cell;
        public static void DrawThingLabel(IntVec3 cell, string label, Color color) => Labels[cell] = label;
    }
    public readonly record struct IntVec3(int x, int y, int z)
    {
        public static IntVec3 Invalid => new(-1,0,-1);
        public static IntVec3 operator +(IntVec3 a, IntVec3 b) => new(a.x + b.x, 0, a.z + b.z);
        public bool InBounds(Map map) => x >= 0 && x < map.Size.x && z >= 0 && z < map.Size.z;
        public bool InHorDistOf(IntVec3 other, float radius) =>
            (x - other.x) * (x - other.x) + (z - other.z) * (z - other.z) <= radius * radius;
    }
    public class MapComponent(Map map)
    {
        protected readonly Map map = map;
        public virtual void MapComponentTick() { }
        public virtual void MapComponentOnGUI() { }
    }
    public readonly record struct CellRect(int minX, int minZ, int maxX, int maxZ)
    {
        public bool Contains(IntVec3 cell) => cell.x >= minX && cell.x <= maxX && cell.z >= minZ && cell.z <= maxZ;
    }
    public sealed class CameraDriver
    {
        public CellRect CurrentViewRect = new(0, 0, 63, 63);
        public float CellSizePixels = 40f;
    }
    public static class Find
    {
        public static Map CurrentMap = new();
        public static CameraDriver CameraDriver = new();
    }
    public sealed class Map
    {
        public IntVec3 Size = new(64, 1, 64);
        public Map mapPawns => this;
        public Map listerBuildings => this;
        public readonly List<Pawn> AllPawnsSpawned = new();
        public readonly List<Thing> allBuildingsColonist = new();
    }
    public class Thing
    {
        public Faction Faction = Faction.OfPlayer;
        public Map Map = Find.CurrentMap;
        public string LabelCap = "";
        public bool Spawned = true;
        public Thing def => this;
        public Thing building => this;
        public bool IsTurret => false;
        public T? TryGetComp<T>() where T : class => null;
    }
    public sealed class Pawn : Thing
    {
        public IntVec3 Position;
        public bool Dead, Downed, Drafted;
        public float BodySize = 1, Incoming = 1, Firepower;
        public float GetStatValue(int stat) => Incoming;
        public bool HostileTo(Faction faction) => Faction != faction;
        public bool Fogged() => false;
        public bool IsHiddenFromPlayer() => false;
        public bool IsPsychologicallyInvisible() => false;
    }
    public sealed class Verb { }
    public sealed class DamageDef { }
}

namespace RimWorld
{
    public sealed class CompTurretGun { }
    public sealed class Faction { public static readonly Faction OfPlayer = new(); }
    public static class StatDefOf { public const int IncomingDamageFactor = 0, ArmorRating_Sharp = 1, ArmorRating_Blunt = 2, ArmorRating_Heat = 3; }
}

namespace RimDpsAnalysis
{
    using Verse;

    internal static class DpsMapControlsPatch { public static bool IsInstalled => true; public static void DrawFallback() { } }
    internal static class LogUtil { public static void Message(string text) => throw new Exception(text); }
    internal static class RimDpsAnalysisMod
    {
        public static RimDpsAnalysisSettings Settings = new();
    }
    internal static class DpsCalculator
    {
        public static DpsAttackProfile BuildProfile(Thing source)
        {
            var damage = ((Pawn)source).Firepower;
            return new DpsAttackProfile
            {
                Source = source, Verb = new(), DamageDef = new(), DisplayName = source.LabelCap,
                DamagePerShot = damage, TheoreticalDps = damage, DamageAfterDefense = damage,
                ArmorPenetration = 0, BurstCount = 1, CycleSeconds = 1
            };
        }
        public static bool IsStillUsable(DpsAttackProfile attack, Map map) => ((Pawn)attack.Source).Drafted;
    }
    internal static class DpsDefenseCalculator
    {
        public static readonly List<Pawn> Evaluated = new();
        public static float OverallArmor(Pawn pawn, int stat) => 0;
        public static float ExpectedDamage(Pawn pawn, DpsAttackProfile attack)
        {
            Evaluated.Add(pawn);
            return pawn.Incoming * attack.DamagePerShot;
        }
    }
    internal sealed class DpsHitChance
    {
        public static readonly List<(IntVec3 cell, Pawn? target)> Shots = new();
        public static Pawn? FindCellPawn(Map map, IntVec3 cell) =>
            map.AllPawnsSpawned.FirstOrDefault(p => p.Spawned && !p.Dead && p.Position == cell);
        public float Calculate(Thing attacker, Verb verb, IntVec3 cell, float referenceBodySize, Pawn? targetPawn)
        {
            Shots.Add((cell, targetPawn));
            return targetPawn?.BodySize ?? referenceBodySize;
        }
    }
}
