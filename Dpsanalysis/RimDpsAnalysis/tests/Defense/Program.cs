using RimDpsAnalysis;
using RimWorld;
using Verse;

internal static class Program
{
    private static readonly DamageDef Bullet = new() { armorCategory = DamageArmorCategoryDefOf.Sharp };
    private static readonly DamageDef UnarmoredDamage = new();
    private static int failures;
    private static int tests;

    private static void Main()
    {
        Test("unarmored target", () =>
            Close(12f, DpsDefenseCalculator.ExpectedDamage(PawnWithParts(1f), Attack())));

        Test("tough incoming factor", () =>
        {
            var pawn = PawnWithParts(1f);
            pawn.SetStat(StatDefOf.IncomingDamageFactor, 0.5f);
            Close(6f, DpsDefenseCalculator.ExpectedDamage(pawn, Attack()));
        });

        Test("100% armor with 18% penetration", () =>
        {
            var pawn = PawnWithParts(1f);
            pawn.SetStat(StatDefOf.ArmorRating_Sharp, 1f);
            // Effective armor 0.82, P(no reduction)=0.18, P(half)=0.41.
            Close(4.62f, DpsDefenseCalculator.ExpectedDamage(pawn, Attack(penetration: 0.18f)));
        });

        Test("150% armor and capped branches", () =>
        {
            var pawn = PawnWithParts(1f);
            pawn.SetStat(StatDefOf.ArmorRating_Sharp, 1.5f);
            // 75% deflect, 25% half damage.
            Close(1.5f, DpsDefenseCalculator.ExpectedDamage(pawn, Attack()));
            pawn.SetStat(StatDefOf.ArmorRating_Sharp, 3f);
            Close(0f, DpsDefenseCalculator.ExpectedDamage(pawn, Attack()));
            Close(2f, DpsDefenseCalculator.OverallArmor(pawn, StatDefOf.ArmorRating_Sharp));
        });

        Test("covered multi-layer armor and equipment panel", () =>
        {
            var pawn = LayeredPawn();
            // Covered part weight .6 has layers .8, .4 and natural .2.
            // Uncovered part weight .4 has natural .2 only.
            Close(5.7936f, DpsDefenseCalculator.ExpectedDamage(pawn, Attack()));
            Close(0.7616f, DpsDefenseCalculator.OverallArmor(pawn, StatDefOf.ArmorRating_Sharp));
        });

        Test("missing part renormalized, overall armor stays panel value", () =>
        {
            var pawn = LayeredPawn();
            pawn.health.hediffSet.Parts.RemoveAt(0);
            Close(10.2f, DpsDefenseCalculator.ExpectedDamage(pawn, Attack()));
            Close(0.7616f, DpsDefenseCalculator.OverallArmor(pawn, StatDefOf.ArmorRating_Sharp));
        });

        Test("damage-specific hit weights and zero-weight fallback", () =>
        {
            var pawn = LayeredPawn();
            var parts = pawn.health.hediffSet.Parts;
            parts[0].def.HitFactors[Bullet] = 2f;
            Close(4.692f, DpsDefenseCalculator.ExpectedDamage(pawn, Attack()));
            parts[0].def.HitFactors[Bullet] = 0f;
            parts[1].def.HitFactors[Bullet] = 0f;
            Close(5.7936f, DpsDefenseCalculator.ExpectedDamage(pawn, Attack()));
        });

        Test("gene and hediff factors apply to matching damage", () =>
        {
            var pawn = PawnWithParts(1f);
            pawn.genes = new();
            pawn.genes.DamageFactors[Bullet] = 0.5f;
            pawn.health.DamageFactors[Bullet] = 0.8f;
            pawn.SetStat(StatDefOf.IncomingDamageFactor, 0.5f);
            ModsConfig.BiotechActive = true;
            Close(2.4f, DpsDefenseCalculator.ExpectedDamage(pawn, Attack()));
            Close(6f, DpsDefenseCalculator.ExpectedDamage(pawn, Attack(def: UnarmoredDamage)));
            ModsConfig.BiotechActive = false;
            Close(4.8f, DpsDefenseCalculator.ExpectedDamage(pawn, Attack()));
        });

        Test("no armor category bypasses armor but keeps incoming factor", () =>
        {
            var pawn = LayeredPawn();
            pawn.SetStat(StatDefOf.IncomingDamageFactor, 0.5f);
            Close(6f, DpsDefenseCalculator.ExpectedDamage(pawn, Attack(def: UnarmoredDamage)));
        });

        Test("race damage multipliers round after each matching entry", () =>
        {
            var pawn = PawnWithParts(1f);
            pawn.def.damageMultipliers = new()
            {
                new() { damageDef = Bullet, multiplier = 0.45f },
                new() { damageDef = UnarmoredDamage, multiplier = 0f },
                new() { damageDef = Bullet, multiplier = 1.5f },
            };
            Close(8f, DpsDefenseCalculator.ExpectedDamage(pawn, Attack()));
        });

        Test("damage conversion uses external violence of converted type", () =>
        {
            var pawn = PawnWithParts(1f);
            pawn.SetStat(StatDefOf.ArmorRating_Sharp, 1f);
            pawn.SetStat(StatDefOf.IncomingDamageFactor, 0.5f);
            DamageDefOf.Blunt.externalViolence = false;
            Close(2.5f, DpsDefenseCalculator.ExpectedDamage(pawn, Attack(damage: 10f)));
            DamageDefOf.Blunt.externalViolence = true;
            Close(1.25f, DpsDefenseCalculator.ExpectedDamage(pawn, Attack(damage: 10f)));
        });

        Test("odd damage rounds randomly in expectation across layers", () =>
        {
            var pawn = PawnWithParts(1f);
            pawn.SetStat(StatDefOf.ArmorRating_Sharp, 1f);
            Wear(pawn, 1f, pawn.RaceProps.body.AllParts[0]);
            Close(0.1875f, DpsDefenseCalculator.ExpectedDamage(pawn, Attack(damage: 3f)));
        });

        Test("different penetration changes relative defenses", () =>
        {
            var armored = PawnWithParts(1f);
            armored.SetStat(StatDefOf.ArmorRating_Sharp, 1f);
            var tough = PawnWithParts(1f);
            tough.SetStat(StatDefOf.IncomingDamageFactor, 0.5f);
            Close(3f, DpsDefenseCalculator.ExpectedDamage(armored, Attack()));
            Close(6f, DpsDefenseCalculator.ExpectedDamage(tough, Attack()));
            Close(12f, DpsDefenseCalculator.ExpectedDamage(armored, Attack(penetration: 1f)));
            Close(6f, DpsDefenseCalculator.ExpectedDamage(tough, Attack(penetration: 1f)));
        });

        Test("reference follows weighted firepower and applies one pawn to both weapons", () =>
        {
            var armored = PawnWithParts(1f);
            armored.SetStat(StatDefOf.ArmorRating_Sharp, 1f);
            var tough = PawnWithParts(1f);
            tough.SetStat(StatDefOf.IncomingDamageFactor, 0.5f);
            var weapons = new[] { Attack(), Attack(penetration: 1f) };
            weapons[0].TheoreticalDps = 8f;
            weapons[1].TheoreticalDps = 2f;
            foreach (var lowPenFirst in new[] { true, false })
            {
                var selection = new DpsReferenceSelector(weapons, new[] { tough, armored }, _ => true);
                for (var n = 0; n < 4; n++)
                {
                    if (selection.Finished) throw new Exception("premature result");
                    selection.Step();
                }
                if (!selection.Finished || selection.ApplyBest() != (lowPenFirst ? armored : tough))
                    throw new Exception("incorrect reference");
                Close(lowPenFirst ? 3 : 6, weapons[0].DamageAfterDefense);
                Close(lowPenFirst ? 12 : 6, weapons[1].DamageAfterDefense);
                weapons[0].TheoreticalDps = 2f;
                weapons[1].TheoreticalDps = 8f;
            }
        });

        Test("reference lost during ranking falls back to next eligible candidate", () =>
        {
            var first = PawnWithParts(1f);
            first.SetStat(StatDefOf.IncomingDamageFactor, 0.1f);
            var second = PawnWithParts(1f);
            second.SetStat(StatDefOf.IncomingDamageFactor, 0.5f);
            var weapons = new[] { Attack() };
            var firstStillAlive = true;
            var selector = new DpsReferenceSelector(weapons, new[] { first, second }, p => p != first || firstStillAlive);
            selector.Step();
            firstStillAlive = false;
            selector.Step();
            if (selector.ApplyBest() != second) throw new Exception("lost target used");
            Close(6f, weapons[0].DamageAfterDefense);
        });

        Test("no eligible target resets each weapon to unarmored damage", () =>
        {
            var weapons = new[] { Attack(), Attack(damage: 9) };
            var selector = new DpsReferenceSelector(weapons, new[] { PawnWithParts(1f) }, _ => false);
            selector.Step();
            if (!selector.Finished || selector.ApplyBest() != null) throw new Exception("unexpected target");
            Close(12f, weapons[0].DamageAfterDefense);
            Close(9f, weapons[1].DamageAfterDefense);
        });

        Test("no remaining body parts", () =>
        {
            var pawn = PawnWithParts(1f);
            pawn.health.hediffSet.Parts.Clear();
            Close(0f, DpsDefenseCalculator.ExpectedDamage(pawn, Attack()));
        });

        Console.WriteLine($"{tests - failures}/{tests} passed");
        if (failures != 0) Environment.ExitCode = 1;
    }

    private static void Test(string name, Action test)
    {
        tests++;
        try
        {
            test();
            Console.WriteLine($"PASS {name}");
        }
        catch (Exception ex)
        {
            failures++;
            Console.Error.WriteLine($"FAIL {name}: {ex.Message}");
        }
        finally
        {
            ModsConfig.BiotechActive = false;
            DamageDefOf.Blunt.externalViolence = true;
        }
    }

    private static void Close(float expected, float actual)
    {
        if (!float.IsFinite(actual) || Math.Abs(expected - actual) > 0.0001f)
            throw new InvalidOperationException($"expected {expected}, got {actual}");
    }

    private static DpsAttackProfile Attack(float damage = 12f, float penetration = 0f, DamageDef? def = null) => new()
    {
        DamageDef = def ?? Bullet,
        DamagePerShot = damage,
        ArmorPenetration = penetration,
    };

    private static Pawn PawnWithParts(params float[] coverage)
    {
        var pawn = new Pawn();
        foreach (var value in coverage)
        {
            var part = new BodyPartRecord { coverageAbs = value };
            pawn.RaceProps.body.AllParts.Add(part);
            pawn.health.hediffSet.Parts.Add(part);
        }
        return pawn;
    }

    private static Pawn LayeredPawn()
    {
        var pawn = PawnWithParts(0.6f, 0.4f);
        pawn.SetStat(StatDefOf.ArmorRating_Sharp, 0.2f);
        Wear(pawn, 0.4f, pawn.RaceProps.body.AllParts[0]);
        Wear(pawn, 0.8f, pawn.RaceProps.body.AllParts[0]);
        return pawn;
    }

    private static void Wear(Pawn pawn, float armor, BodyPartRecord coveredPart)
    {
        var apparel = new Apparel();
        apparel.SetStat(StatDefOf.ArmorRating_Sharp, armor);
        apparel.def.apparel.Covered.Add(coveredPart);
        (pawn.apparel ??= new()).WornApparel.Add(apparel);
    }
}
