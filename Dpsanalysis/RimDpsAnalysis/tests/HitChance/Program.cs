using System;
using System.Collections.Generic;
using RimDpsAnalysis;
using Verse;

var tests = new (string Name, Action Run)[]
{
    ("open ground with no cover", () => {
        var t = new Scenario(); t.Allow(t.Source, t.Target); t.Expect(1f);
    }),
    ("fully blocked wall", () => {
        var t = new Scenario(); t.Expect(0f);
    }),
    ("both sides can lean around wall", () => {
        var t = new Scenario();
        var sourceLean = P(3, 2); var targetLean = P(7, 4);
        t.Lean(t.Source, t.Target, sourceLean);
        t.Lean(t.Target, t.Source, P(7, 5));
        t.Lean(t.Target, sourceLean, targetLean);
        t.Allow(sourceLean, targetLean);
        t.Expect(1f);
    }),
    ("turret cannot lean from its own wall", () => {
        var t = new Scenario(turret: true);
        var sourceLean = P(3, 2); var targetLean = P(7, 4);
        t.Lean(t.Source, t.Target, sourceLean);
        t.Lean(t.Target, sourceLean, targetLean);
        t.Allow(sourceLean, targetLean);
        t.Expect(0f);
    }),
    ("real pawn uses CanHitTarget", () => {
        var t = new Scenario(); t.Allow(t.Source, t.Target);
        var target = new Pawn { Map = t.Map, Position = t.Target };
        t.Map.thingGrid.Add(target); t.Verb.CanHitPawn = false;
        var before = ShotReport.Calls;
        t.Expect(0f);
        Assert(ShotReport.Calls == before, "blocked real target must not call ShotReport");
        Assert(t.Verb.PawnTests == 1, "must ask vanilla CanHitTarget");
    }),
    ("real pawn uses vanilla shot report", () => {
        var t = new Scenario();
        t.Map.thingGrid.Add(new Pawn { Map = t.Map, Position = t.Target });
        t.Expect(0.42f);
        Assert(t.Verb.PawnTests == 1, "expected pawn target");
    }),
    ("hypothetical target ignores the real occupant's posture and size", () => {
        var t = new Scenario();
        t.Map.thingGrid.Add(new Pawn { Map = t.Map, Position = t.Target });
        t.Allow(t.Source, t.Target);
        var chance = t.Subject.Calculate(t.Attacker, t.Verb, t.Target, .8f, null);
        Assert(Math.Abs(chance - .8f) < .0001f && t.Verb.PawnTests == 0, "occupied cell used actual target");
    }),
    ("all shooters use the same visible hostile on a shared cell", () => {
        var t = new Scenario();
        var friend = new Pawn { Map = t.Map, Position = t.Target };
        var enemy = new Pawn { Map = t.Map, Position = t.Target, Hostile = true };
        t.Map.thingGrid.Add(friend);
        t.Map.thingGrid.Add(new Pawn { Map = t.Map, Position = t.Target, Hostile = true, Hidden = true });
        t.Map.thingGrid.Add(enemy);
        Assert(DpsHitChance.FindCellPawn(t.Map, t.Target) == enemy, "must prefer visible hostile");
        enemy.Dead = true;
        Assert(DpsHitChance.FindCellPawn(t.Map, t.Target) == friend, "friendly pawn should be used");
        friend.Fog = true;
        Assert(DpsHitChance.FindCellPawn(t.Map, t.Target) == null, "fogged occupants must not leak into the overlay");
    }),
    ("a visible ally is not treated as an empty cell", () => {
        var t = new Scenario();
        var friend = new Pawn { Map = t.Map, Position = t.Target };
        t.Map.thingGrid.Add(friend);
        t.Expect(.42f);
        friend.Spawned = false;
        t.Allow(t.Source, t.Target);
        t.Expect(1f);
    }),
    ("wall cell is never hypothetical pawn", () => {
        var t = new Scenario(); t.Map.Walls.Add(t.Target);
        t.Allow(t.Source, t.Target);
        t.Lean(t.Target, t.Source, P(7, 4)); t.Allow(t.Source, P(7, 4));
        t.Expect(0f);
    }),
    ("out of range", () => {
        var t = new Scenario(); t.Verb.Range = 3; t.Allow(t.Source, t.Target);
        t.Expect(0f);
    }),
    ("cover reduces hypothetical hit chance", () => {
        var t = new Scenario(); t.Map.Cover = .5f; t.Allow(t.Source, t.Target);
        t.Expect(.5f);
    }),
    ("target size modifies hypothetical hit chance", () => {
        var t = new Scenario(); t.Allow(t.Source, t.Target);
        t.Expect(.5f, .5f);
    }),
    ("shooter cannot target itself", () => {
        var t = new Scenario(); t.Allow(t.Source, t.Source);
        Assert(t.Subject.Calculate(t.Attacker, t.Verb, t.Source, 1, (Pawn)t.Attacker) == 0, "self-target must be zero");
    }),
    ("turret can hit target that leans", () => {
        var t = new Scenario(turret: true);
        var targetLean = P(7, 4);
        t.Lean(t.Target, t.Source, targetLean); t.Allow(t.Source, targetLean);
        t.Expect(1f);
    }),
};

var failures = 0;
foreach (var test in tests)
{
    try { test.Run(); Console.WriteLine("PASS " + test.Name); }
    catch (Exception ex) { failures++; Console.WriteLine("FAIL " + test.Name + " " + ex.Message); }
}
Console.WriteLine($"{tests.Length - failures}/{tests.Length} passed");
return failures == 0 ? 0 : 1;

static IntVec3 P(int x, int z) => new(x, 0, z);
static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }

sealed class Scenario
{
    public readonly Map Map = new();
    public readonly IntVec3 Source = new(2, 0, 2);
    public readonly IntVec3 Target = new(8, 0, 5);
    public readonly Thing Attacker;
    public readonly Verb Verb;
    public readonly DpsHitChance Subject = new();
    public Scenario(bool turret = false)
    {
        Attacker = turret ? new Thing() : new Pawn();
        Attacker.Map = Map; Attacker.Position = Source;
        Verb = new Verb { caster = Attacker };
    }
    public void Allow(IntVec3 source, IntVec3 dest) => Map.Sight.Add((source, dest));
    public void Lean(IntVec3 source, IntVec3 target, params IntVec3[] positions) => Map.Leans[(source, target)] = new List<IntVec3>(positions);
    public void Expect(float expected, float bodySize = 1)
    {
        var actual = Subject.Calculate(Attacker, Verb, Target, bodySize, DpsHitChance.FindCellPawn(Map, Target));
        if (Math.Abs(actual - expected) > .0001f) throw new Exception($"expected {expected}, got {actual}");
    }
}
