using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimDpsAnalysis;

/// <summary>
/// Estimates immediate projectile damage using the target's current defenses.
/// This never calls the live damage worker, which would mutate the target.
/// </summary>
internal static class DpsDefenseCalculator
{
    private struct DamageBranch
    {
        public float Amount;
        public float Probability;
        public DamageDef Def;
    }

    public static float ExpectedDamage(Pawn pawn, DpsAttackProfile attack)
    {
        var damageDef = attack.DamageDef;
        if (pawn == null || damageDef == null || attack.DamagePerShot <= 0f || pawn.health?.hediffSet == null)
        {
            return 0f;
        }

        // Thing.TakeDamage applies these before Pawn.PreApplyDamage. Each entry
        // rounds independently, even when multiple entries match the same type.
        var amount = attack.DamagePerShot;
        if (pawn.def.damageMultipliers != null)
        {
            foreach (var multiplier in pawn.def.damageMultipliers)
            {
                if (multiplier.damageDef == damageDef)
                {
                    amount = Mathf.RoundToInt(amount * multiplier.multiplier);
                }
            }
        }

        // A nonnegative angle avoids consuming Rand in the DamageInfo constructor.
        var damageInfo = new DamageInfo(damageDef, amount, attack.ArmorPenetration, 0f, attack.Source);
        var damageFactor = 1f;
        if (ModsConfig.BiotechActive && pawn.genes != null)
        {
            damageFactor *= pawn.genes.FactorForDamage(damageInfo);
        }
        damageFactor *= pawn.health.FactorForDamage(damageInfo);
        amount *= damageFactor;

        if (amount <= 0f)
        {
            return 0f;
        }

        var parts = new List<BodyPartRecord>();
        var totalWeight = 0f;
        var coverageWeight = 0f;
        foreach (var part in pawn.health.hediffSet.GetNotMissingParts())
        {
            parts.Add(part);
            coverageWeight += part.coverageAbs;
            totalWeight += part.coverageAbs * part.def.GetHitChanceFactorFor(damageDef);
        }

        if (coverageWeight <= 0f)
        {
            return 0f;
        }

        // GetRandomNotMissingPart falls back to coverage when all adjusted
        // weights are zero. Normal projectile impacts have undefined height/depth.
        var useAdjustedWeight = totalWeight > 0f;
        var weightSum = useAdjustedWeight ? totalWeight : coverageWeight;
        var incomingFactor = pawn.GetStatValue(StatDefOf.IncomingDamageFactor);
        var armorStat = damageDef.armorCategory?.armorRatingStat;
        var personalArmor = armorStat == null ? 0f : pawn.GetStatValue(armorStat);
        var apparel = pawn.apparel?.WornApparel;
        var apparelArmor = System.Array.Empty<float>();
        if (apparel != null && armorStat != null)
        {
            apparelArmor = new float[apparel.Count];
            for (var i = 0; i < apparelArmor.Length; i++)
            {
                apparelArmor[i] = apparel[i].GetStatValue(armorStat);
            }
        }
        var branches = new List<DamageBranch>(8);
        var next = new List<DamageBranch>(8);
        var expected = 0f;

        foreach (var part in parts)
        {
            var weight = part.coverageAbs * (useAdjustedWeight ? part.def.GetHitChanceFactorFor(damageDef) : 1f);
            if (weight <= 0f)
            {
                continue;
            }

            branches.Clear();
            branches.Add(new DamageBranch { Amount = amount, Probability = 1f, Def = damageDef });
            if (armorStat != null)
            {
                // ArmorUtility captures the original armor stat once, then
                // processes worn apparel from outermost to innermost and body.
                if (apparel != null)
                {
                    for (var i = apparel.Count - 1; i >= 0 && branches.Count > 0; i--)
                    {
                        var layer = apparel[i];
                        if (layer.def.apparel.CoversBodyPart(part))
                        {
                            ApplyLayer(branches, next, apparelArmor[i], attack.ArmorPenetration);
                        }
                    }
                }

                if (branches.Count > 0)
                {
                    ApplyLayer(branches, next, personalArmor, attack.ArmorPenetration);
                }
            }

            var partDamage = 0f;
            foreach (var branch in branches)
            {
                var factor = branch.Def.ExternalViolenceFor(pawn) ? incomingFactor : 1f;
                partDamage += branch.Probability * branch.Amount * factor;
            }

            expected += weight / weightSum * partDamage;
        }

        return expected;
    }

    /// <summary>Matches the game's gear-tab overall armor display, before penetration.</summary>
    public static float OverallArmor(Pawn pawn, StatDef stat)
    {
        var natural = Mathf.Clamp01(pawn.GetStatValue(stat) / 2f);
        var apparel = pawn.apparel?.WornApparel;
        var apparelArmor = System.Array.Empty<float>();
        if (apparel != null)
        {
            apparelArmor = new float[apparel.Count];
            for (var i = 0; i < apparelArmor.Length; i++)
            {
                apparelArmor[i] = Mathf.Clamp01(apparel[i].GetStatValue(stat) / 2f);
            }
        }
        var overall = 0f;
        foreach (var part in pawn.RaceProps.body.AllParts)
        {
            var remaining = 1f - natural;
            if (apparel != null)
            {
                for (var i = 0; i < apparel.Count; i++)
                {
                    var layer = apparel[i];
                    if (layer.def.apparel.CoversBodyPart(part))
                    {
                        remaining *= 1f - apparelArmor[i];
                    }
                }
            }

            overall += part.coverageAbs * (1f - remaining);
        }

        return Mathf.Clamp(overall * 2f, 0f, 2f);
    }

    private static void ApplyLayer(List<DamageBranch> branches, List<DamageBranch> next, float armor, float penetration)
    {
        var effective = Mathf.Max(armor - penetration, 0f);
        if (effective == 0f && branches.Count == 1 && branches[0].Amount >= 0.001f)
            return;
        var deflectProbability = Mathf.Clamp01(effective * 0.5f);
        var halfProbability = Mathf.Clamp01(effective) - deflectProbability;
        var unchangedProbability = 1f - Mathf.Clamp01(effective);
        next.Clear();

        foreach (var branch in branches)
        {
            AddBranch(next, branch.Amount, branch.Probability * unchangedProbability, branch.Def);

            if (halfProbability <= 0f)
            {
                continue;
            }

            var halfAmount = branch.Amount / 2f;
            var roundedDown = Mathf.FloorToInt(halfAmount);
            var fraction = halfAmount - roundedDown;
            var nextDef = branch.Def.armorCategory == DamageArmorCategoryDefOf.Sharp ? DamageDefOf.Blunt : branch.Def;
            var halfBranchProbability = branch.Probability * halfProbability;
            AddBranch(next, roundedDown, halfBranchProbability * (1f - fraction), nextDef);
            AddBranch(next, roundedDown + 1f, halfBranchProbability * fraction, nextDef);
        }

        branches.Clear();
        branches.AddRange(next);
    }

    private static void AddBranch(List<DamageBranch> branches, float amount, float probability, DamageDef def)
    {
        // ArmorUtility stops processing at this threshold after each layer.
        if (probability <= 0f || amount < 0.001f)
        {
            return;
        }

        for (var i = 0; i < branches.Count; i++)
        {
            var previous = branches[i];
            if (previous.Amount == amount && previous.Def == def)
            {
                previous.Probability += probability;
                branches[i] = previous;
                return;
            }
        }

        branches.Add(new DamageBranch { Amount = amount, Probability = probability, Def = def });
    }
}
