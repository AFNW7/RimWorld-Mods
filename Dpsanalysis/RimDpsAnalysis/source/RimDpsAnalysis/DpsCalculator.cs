using System;
using RimWorld;
using Verse;

namespace RimDpsAnalysis;

internal static class DpsCalculator
{
    public static DpsAttackProfile? BuildProfile(Thing attacker)
    {
        if (!attacker.Spawned)
        {
            return null;
        }

        var verb = ResolveRangedVerb(attacker);
        if (verb == null || verb.ApparelPreventsShooting())
        {
            return null;
        }

        var projectile = verb is Verb_LaunchProjectile launch ? launch.Projectile : verb.verbProps.defaultProjectile;
        var properties = projectile?.projectile;
        var damageDef = properties?.damageDef;
        if (properties == null || damageDef == null)
        {
            return null;
        }

        var weapon = verb.EquipmentSource ?? attacker;
        var damage = properties.GetDamageAmount(weapon);
        var penetration = properties.GetArmorPenetration(weapon);
        var burst = Math.Max(verb.BurstShotCount, 1);
        var cycle = ComputeCycleSeconds(attacker, verb);
        if (damage <= 0f || cycle <= 0f)
        {
            return null;
        }

        return new DpsAttackProfile
        {
            Source = attacker,
            Verb = verb,
            DamageDef = damageDef,
            DisplayName = attacker.LabelCap,
            DamagePerShot = damage,
            ArmorPenetration = penetration,
            BurstCount = burst,
            CycleSeconds = cycle,
            TheoreticalDps = damage * burst / cycle,
            DamageAfterDefense = damage,
        };
    }

    public static bool IsStillUsable(DpsAttackProfile profile, Map map)
    {
        var attacker = profile.Source;
        if (!attacker.Spawned || attacker.Map != map || profile.Verb.caster != attacker
            || attacker.Faction != Faction.OfPlayer)
        {
            return false;
        }

        if (attacker is Pawn pawn && (pawn.Dead || pawn.Downed || !pawn.Drafted)) return false;
        if (attacker is Building_TurretGun turret
            && (!turret.Active || turret.TryGetComp<CompStunnable>()?.StunHandler?.Stunned == true
                || turret.TryGetComp<CompMannable>()?.MannedNow == false)) return false;
        return ResolveRangedVerb(attacker) == profile.Verb && profile.Verb.Available()
            && !profile.Verb.ApparelPreventsShooting();
    }

    private static Verb? ResolveRangedVerb(Thing attacker)
    {
        if (attacker is Pawn pawn)
        {
            var primary = pawn.equipment?.PrimaryEq?.PrimaryVerb;
            if (IsRanged(primary))
            {
                return primary;
            }

            if (IsRanged(pawn.CurrentEffectiveVerb))
            {
                return pawn.CurrentEffectiveVerb;
            }

            if (pawn.VerbTracker != null)
            {
                foreach (var verb in pawn.VerbTracker.AllVerbs)
                {
                    if (IsRanged(verb) && !verb.verbProps.onlyManualCast)
                    {
                        return verb;
                    }
                }
            }
        }

        if (attacker is Building_TurretGun turretGun)
        {
            return turretGun.AttackVerb ?? turretGun.GunCompEq?.PrimaryVerb;
        }

        var turretComp = attacker.TryGetComp<CompTurretGun>();
        if (turretComp != null)
        {
            return turretComp.CurrentEffectiveVerb ?? turretComp.AttackVerb;
        }

        return attacker.TryGetComp<CompEquippable>()?.PrimaryVerb;
    }

    private static bool IsRanged(Verb? verb)
    {
        return verb != null && verb.verbProps != null && !verb.verbProps.IsMeleeAttack && verb.EffectiveRange > 1.5f;
    }

    private static float ComputeCycleSeconds(Thing attacker, Verb verb)
    {
        var props = verb.verbProps;
        var warmupSeconds = verb.WarmupTime;
        var cooldownSeconds = props.defaultCooldownTime;
        var burstIntervalTicks = Math.Max(verb.TicksBetweenBurstShots, 0);

        if (attacker is Pawn pawn)
        {
            try
            {
                warmupSeconds *= pawn.GetStatValue(StatDefOf.AimingDelayFactor);
                var adjustedCooldownTicks = props.AdjustedCooldownTicks(verb, pawn);
                var adjustedCycleTicks = warmupSeconds.SecondsToTicks()
                    + adjustedCooldownTicks
                    + Math.Max(verb.BurstShotCount - 1, 0) * burstIntervalTicks;
                return Math.Max(adjustedCycleTicks / 60f, 0.01f);
            }
            catch (Exception ex)
            {
                LogUtil.Message($"读取 {pawn.LabelShort} 的完整攻击周期失败，使用基础周期：{ex.Message}");
            }
        }

        if (attacker is Building_TurretGun
            && attacker.def.building?.IsTurret == true
            && attacker.def.building.turretBurstCooldownTime >= 0f)
        {
            cooldownSeconds = attacker.def.building.turretBurstCooldownTime;
        }

        var cycleTicks = warmupSeconds.SecondsToTicks()
            + cooldownSeconds.SecondsToTicks()
            + Math.Max(verb.BurstShotCount - 1, 0) * burstIntervalTicks;
        return Math.Max(cycleTicks / 60f, 0.01f);
    }
}
