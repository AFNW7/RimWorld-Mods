using System;
using System.Collections.Generic;
using Verse;

namespace RimDpsAnalysis;

// Compare the same set of weapons against every enemy. Distance, cover and
// posture are deliberately excluded from this ranking and applied per cell.
internal sealed class DpsReferenceSelector
{
    private readonly IReadOnlyList<DpsAttackProfile> attacks;
    private readonly IReadOnlyList<Pawn> candidates;
    private readonly Func<Pawn, bool> isEligible;
    private readonly List<(Pawn pawn, float score, float[] damage)> completed = new();
    private int candidateIndex;
    private int attackIndex;
    private float[] damage = Array.Empty<float>();
    private float score;

    public DpsReferenceSelector(IReadOnlyList<DpsAttackProfile> attacks, IReadOnlyList<Pawn> candidates,
        Func<Pawn, bool> isEligible)
    {
        this.attacks = attacks;
        this.candidates = candidates;
        this.isEligible = isEligible;
    }

    public bool Finished => candidateIndex >= candidates.Count || attacks.Count == 0;

    // At most one weapon/pawn pair per repaint. A bad stat from one mod must
    // not stall the overlay or make that pawn appear immune to all attacks.
    public void Step()
    {
        if (Finished) return;
        var pawn = candidates[candidateIndex];
        try
        {
            if (isEligible(pawn))
            {
                if (attackIndex == 0) damage = new float[attacks.Count];
                var attack = attacks[attackIndex];
                var amount = DpsDefenseCalculator.ExpectedDamage(pawn, attack);
                if (float.IsFinite(amount) && amount >= 0f)
                {
                    damage[attackIndex++] = amount;
                    score += attack.TheoreticalDps * (amount / attack.DamagePerShot);
                    if (attackIndex < attacks.Count) return;
                    completed.Add((pawn, score, damage));
                }
            }
        }
        catch (Exception ex)
        {
            LogUtil.Message($"跳过防护数据异常的候选对象：{ex.Message}");
        }

        candidateIndex++;
        attackIndex = 0;
        score = 0f;
    }

    // A pawn may have died or left the map since its row was calculated.
    // Commit all weapon values from the same surviving pawn together.
    public Pawn? ApplyBest()
    {
        if (!Finished) throw new InvalidOperationException("Target comparison is incomplete.");
        Pawn? best = null;
        var bestScore = float.PositiveInfinity;
        float[]? bestDamage = null;
        foreach (var row in completed)
        {
            if (row.score < bestScore && isEligible(row.pawn))
            {
                best = row.pawn;
                bestDamage = row.damage;
                bestScore = row.score;
            }
        }
        for (var i = 0; i < attacks.Count; i++)
            attacks[i].DamageAfterDefense = bestDamage?[i] ?? attacks[i].DamagePerShot;
        return best;
    }
}
