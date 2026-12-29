// Minimal stand-ins for the game types used by the linked calculator.
// They supply fixture data only. The damage calculation is production code.
namespace UnityEngine
{
    public static class Mathf
    {
        public static float Max(float a, float b) => Math.Max(a, b);
        public static float Clamp01(float value) => Math.Clamp(value, 0f, 1f);
        public static float Clamp(float value, float min, float max) => Math.Clamp(value, min, max);
        public static int FloorToInt(float value) => (int)Math.Floor(value);
        public static int RoundToInt(float value) => (int)Math.Round(value, MidpointRounding.ToEven);
    }
}

namespace Verse
{
    public sealed class StatDef { }
    public class Thing
    {
        public ThingDef def = new();
        private readonly Dictionary<StatDef, float> stats = new();
        public float GetStatValue(StatDef stat) => stats.GetValueOrDefault(stat, ReferenceEquals(stat, RimWorld.StatDefOf.IncomingDamageFactor) ? 1f : 0f);
        public void SetStat(StatDef stat, float value) => stats[stat] = value;
    }
    public sealed class ThingDef
    {
        public List<DamageMultiplier>? damageMultipliers;
        public ApparelProperties apparel = new();
    }
    public sealed class DamageMultiplier { public DamageDef damageDef = null!; public float multiplier; }
    public sealed class DamageArmorCategoryDef { public StatDef armorRatingStat = null!; }
    public sealed class DamageDef
    {
        public DamageArmorCategoryDef? armorCategory;
        public bool externalViolence = true;
        public bool ExternalViolenceFor(Thing _) => externalViolence;
    }
    public readonly struct DamageInfo
    {
        public readonly DamageDef Def;
        public DamageInfo(DamageDef def, float amount, float armorPenetration, float angle, Thing instigator)
        {
            if (angle < 0f) throw new InvalidOperationException("DamageInfo would consume game RNG");
            Def = def;
        }
    }
    public sealed class BodyPartDef
    {
        public readonly Dictionary<DamageDef, float> HitFactors = new();
        public float GetHitChanceFactorFor(DamageDef damage) => HitFactors.GetValueOrDefault(damage, 1f);
    }
    public sealed class BodyPartRecord { public float coverageAbs; public BodyPartDef def = new(); }
    public sealed class BodyDef { public List<BodyPartRecord> AllParts = new(); }
    public sealed class RaceProperties { public BodyDef body = new(); }
    public sealed class ApparelProperties
    {
        public readonly HashSet<BodyPartRecord> Covered = new();
        public bool CoversBodyPart(BodyPartRecord part) => Covered.Contains(part);
    }
    public sealed class Apparel : Thing { }
    public sealed class PawnApparelTracker { public List<Apparel> WornApparel = new(); }
    public sealed class HediffSet
    {
        public List<BodyPartRecord> Parts = new();
        public IEnumerable<BodyPartRecord> GetNotMissingParts() => Parts;
    }
    public sealed class PawnHealthTracker
    {
        public HediffSet hediffSet = new();
        public Dictionary<DamageDef, float> DamageFactors = new();
        public float FactorForDamage(DamageInfo info) => DamageFactors.GetValueOrDefault(info.Def, 1f);
    }
    public sealed class PawnGeneTracker
    {
        public Dictionary<DamageDef, float> DamageFactors = new();
        public float FactorForDamage(DamageInfo info) => DamageFactors.GetValueOrDefault(info.Def, 1f);
    }
    public sealed class Pawn : Thing
    {
        public PawnHealthTracker health = new();
        public PawnGeneTracker? genes;
        public PawnApparelTracker? apparel;
        public RaceProperties RaceProps = new();
    }
    public static class ModsConfig { public static bool BiotechActive; }
}

namespace RimWorld
{
    using Verse;
    public static class StatDefOf
    {
        public static readonly StatDef IncomingDamageFactor = new();
        public static readonly StatDef ArmorRating_Sharp = new();
    }
    public static class DamageArmorCategoryDefOf
    {
        public static readonly DamageArmorCategoryDef Sharp = new() { armorRatingStat = StatDefOf.ArmorRating_Sharp };
    }
    public static class DamageDefOf
    {
        public static readonly DamageDef Blunt = new();
    }
}

namespace RimDpsAnalysis
{
    using Verse;
    internal sealed class DpsAttackProfile
    {
        public Thing Source = new();
        public DamageDef DamageDef = null!;
        public float DamagePerShot;
        public float ArmorPenetration;
        public float TheoreticalDps = 1f;
        public float DamageAfterDefense;
    }

    internal static class LogUtil
    {
        public static void Message(string text) => Console.WriteLine(text);
    }
}
