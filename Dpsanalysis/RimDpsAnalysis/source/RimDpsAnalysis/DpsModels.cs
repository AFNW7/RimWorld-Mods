using System.Collections.Generic;
using Verse;

namespace RimDpsAnalysis;

// Captured once per scan, so weapon stats and defense do not need to be
// recalculated for every map cell.
internal sealed class DpsAttackProfile
{
    public Thing Source = null!;
    public Verb Verb = null!;
    public DamageDef DamageDef = null!;
    public string DisplayName = string.Empty;
    public float DamagePerShot;
    public float ArmorPenetration;
    public int BurstCount;
    public float CycleSeconds;
    public float TheoreticalDps;
    public float DamageAfterDefense;
}

internal sealed class DpsSnapshot
{
    public string DisplayName = string.Empty;
    public float HitChance;
    public float TheoreticalDps;
    public float ExpectedDps;
}

// Keep the reference information with each completed cell. During a refresh,
// old cells must not be labeled with the new scan's target.
internal sealed class DpsReference
{
    public string DisplayName = "无有效敌人，按 0% 护甲、100% 承伤估算";
    public float BodySize = 1f;
    public float IncomingDamageFactor = 1f;
    public float SharpArmor;
    public float BluntArmor;
    public float HeatArmor;
    public bool HasPawn;
}

internal sealed class DpsCellSummary
{
    public IntVec3 Cell;
    public long Pass;
    public DpsTargetMode Mode;
    public required DpsReference Reference;
    // Most cells on a whole map are out of range of every shooter.
    public List<DpsSnapshot>? Snapshots;
    public float TheoreticalDps;
    public float ExpectedDps;
    public string OverlayLabel = "0";
}
