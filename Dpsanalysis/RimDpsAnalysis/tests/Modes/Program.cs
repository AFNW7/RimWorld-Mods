using RimDpsAnalysis;
using RimWorld;
using UnityEngine;
using Verse;

var cases = new (string name, Action test)[]
{
    ("radio selection, persistence, legacy defaults and reset", () =>
    {
        var settings = new RimDpsAnalysisSettings();
        Check(settings.TargetMode == DpsTargetMode.StrongestEnemy, "default mode");
        Choose(settings, "逐格");
        Check(settings.TargetMode == DpsTargetMode.PerCell, "radio selection");
        Scribe_Values.Loading = false;
        settings.ExposeData();
        var loaded = new RimDpsAnalysisSettings();
        Scribe_Values.Loading = true;
        loaded.ExposeData();
        Check(loaded.TargetMode == DpsTargetMode.PerCell, "saved mode missing");
        Scribe_Values.Values.Remove(nameof(settings.TargetMode));
        loaded.ExposeData();
        Check(loaded.TargetMode == DpsTargetMode.StrongestEnemy, "existing save without mode");
        Choose(settings, "恢复默认");
        Check(settings.TargetMode == DpsTargetMode.StrongestEnemy, "reset mode");
    }),
    ("radius slider rounds, persists and loads legacy settings", () =>
    {
        var settings = new RimDpsAnalysisSettings();
        Check(settings.OverlayRadius == 8 && !settings.UnlimitedRadius, "default radius");
        Choose(settings, slider: 12.7f);
        Check(settings.OverlayRadius == 13, "slider rounding");
        Scribe_Values.Loading = false;
        settings.ExposeData();
        Scribe_Values.Loading = true;
        var loaded = new RimDpsAnalysisSettings();
        loaded.ExposeData();
        Check(loaded.OverlayRadius == 13, "saved radius missing");
        var key = nameof(settings.OverlayRadius);
        Scribe_Values.Values.Remove(nameof(settings.UnlimitedRadius));
        loaded.UnlimitedRadius = true;
        loaded.ExposeData();
        Check(!loaded.UnlimitedRadius && loaded.OverlayRadius == 13, "legacy settings with radius");
        Scribe_Values.Values.Remove(key);
        loaded.ExposeData();
        Check(loaded.OverlayRadius == 8, "legacy settings without radius");
        foreach (var (value, limit) in new[] { (-1, 1), (100, 64) })
        {
            Scribe_Values.Values[key] = value;
            loaded.ExposeData();
            Check(loaded.OverlayRadius == Math.Max(1, value), "unexpected radius clamp on load");
            Choose(settings, slider: value);
            Check(settings.OverlayRadius == limit, "slider range");
        }
    }),
    ("custom input survives redraw, unlimited mode, save and reset", () =>
    {
        var settings = new RimDpsAnalysisSettings();
        Choose(settings, numeric: 137);
        Choose(settings);
        Check(settings.OverlayRadius == 137 && Listing_Standard.NumericText == "137", "slider truncated custom input");
        Choose(settings, "不限半径");
        Check(settings.UnlimitedRadius && settings.OverlayRadius == 137, "lost custom radius on toggle");
        Scribe_Values.Loading = false;
        settings.ExposeData();
        Scribe_Values.Loading = true;
        settings = new RimDpsAnalysisSettings();
        settings.ExposeData();
        Check(settings.UnlimitedRadius && settings.OverlayRadius == 137, "unlimited settings not saved");
        Choose(settings, "不限半径");
        Choose(settings);
        Check(!settings.UnlimitedRadius && settings.OverlayRadius == 137, "lost custom radius after toggle");
        Choose(settings, slider: 32);
        Choose(settings);
        Check(settings.OverlayRadius == 32 && Listing_Standard.NumericText == "32", "numeric field out of sync");
        Choose(settings, "不限半径");
        Choose(settings, "恢复默认");
        Choose(settings);
        Check(!settings.UnlimitedRadius && settings.OverlayRadius == 8 && Listing_Standard.NumericText == "8", "reset radius");
    }),
    ("paused expansion fills the new ring without flashing existing results", () =>
    {
        var s = new Scenario(DpsTargetMode.PerCell, radius: 1);
        s.Until(() => GenMapUI.Labels.Count == 5);
        var old = GenMapUI.Labels.ToArray();
        Choose(RimDpsAnalysisMod.Settings, slider: 2);
        s.Until(() =>
        {
            Check(old.All(p => GenMapUI.Labels.GetValueOrDefault(p.Key) == p.Value), "inner disk disappeared");
            return GenMapUI.Labels.Count == 13;
        });
        Check(DpsHitChance.Shots.Count == 2 * 13, "rescanned completed inner cells");
        s.Expect("12", "6", "30", "Local");
    }),
    ("shrinking immediately clips labels and cancels pending outer armor work", () =>
    {
        var s = new Scenario(DpsTargetMode.PerCell);
        s.Tank.Position = new(12, 0, 10);
        s.Until(() => DpsHitChance.Shots.Any(shot => shot.target == s.Tank));
        Check(GenMapUI.Labels.Count > 5, "no completed outer cells");
        DpsHitChance.Shots.Clear();
        Choose(RimDpsAnalysisMod.Settings, slider: 1);
        for (var i = 0; i < 30; i++)
        {
            s.Frame();
            Check(GenMapUI.Labels.Count == 5 && GenMapUI.Labels.Keys.All(c => c.InHorDistOf(UI.MouseCell(), 1)),
                "wrong visible disk after shrinking");
        }
        Check(!DpsDefenseCalculator.Evaluated.Contains(s.Tank), "continued pending outer defense");
        Check(DpsHitChance.Shots.All(shot => shot.cell.InHorDistOf(UI.MouseCell(), 1)), "continued outer rays");
    }),
    ("radius changes preserve partial strongest enemy selection", () =>
    {
        var s = new Scenario(DpsTargetMode.StrongestEnemy, radius: 1);
        s.Until(() => DpsDefenseCalculator.Evaluated.Count == 1);
        Choose(RimDpsAnalysisMod.Settings, slider: 2);
        s.WaitForGrid();
        Check(DpsDefenseCalculator.Evaluated.Count == 4, "repeated candidate or weapon");
        s.Expect("3", "3", "3", "Tank");
    }),
    ("moving and resizing together retires old work and scans the settled center first", () =>
    {
        var s = new Scenario(DpsTargetMode.StrongestEnemy);
        s.Until(() => DpsHitChance.Shots.Count == 1);
        UI.Cursor = new(25, 0, 25);
        Choose(RimDpsAnalysisMod.Settings, slider: 1);
        for (var i = 0; i < 10; i++) s.Frame();
        Check(DpsHitChance.Shots.Count == 1, "computed rays before cursor settled");
        s.Until(() => GenMapUI.Labels.Count == 5);
        Check(DpsHitChance.Shots[1].cell == UI.Cursor && GenMapUI.Labels.Keys.All(c => c.InHorDistOf(UI.Cursor, 1)),
            "wrong scan center or extent");
    }),
    ("map bounds constrain rays and camera bounds constrain labels", () =>
    {
        var s = new Scenario(DpsTargetMode.StrongestEnemy);
        UI.Cursor = new(0, 0, 0);
        s.Until(() => GenMapUI.Labels.Count == 6);
        Find.CameraDriver.CurrentViewRect = new(0, 0, 0, 1);
        s.Frame();
        Check(GenMapUI.Labels.Count == 2 && GenMapUI.Labels.Keys.All(Find.CameraDriver.CurrentViewRect.Contains),
            "drew labels outside camera");
        Find.CameraDriver = new();
        s.Frame();
        Check(GenMapUI.Labels.Count == 6 && DpsHitChance.Shots.Count == 12 &&
            DpsHitChance.Shots.All(shot => shot.cell.InBounds(Find.CurrentMap)), "off-map ray or discarded hidden cell");
    }),
    ("radius 16 still covers the full disk under the same per-frame budget", () =>
    {
        var s = new Scenario(DpsTargetMode.StrongestEnemy, radius: 16);
        UI.Cursor = new(32, 0, 32);
        s.Until(() => GenMapUI.Labels.Count == 797, frames: 1700);
        Check(DpsHitChance.Shots.Count == 2 * 797 && GenMapUI.Labels.Keys.All(c => c.InHorDistOf(UI.MouseCell(), 16)),
            "missing or excessive radius-16 work");
    }),
    ("unlimited expands outward and switching back immediately clips the old grid", () =>
    {
        var s = new Scenario(DpsTargetMode.PerCell, radius: 1);
        s.Until(() => GenMapUI.Labels.Count == 5);
        var old = GenMapUI.Labels.ToArray();
        Choose(RimDpsAnalysisMod.Settings, "不限半径");
        s.Until(() =>
        {
            Check(old.All(p => GenMapUI.Labels.GetValueOrDefault(p.Key) == p.Value), "inner disk disappeared");
            return GenMapUI.Labels.Count == 13;
        });
        Check(DpsHitChance.Shots.Count == 26 && GenMapUI.Labels.Keys.All(c => c.InHorDistOf(UI.Cursor, 2)),
            "repeated inner work or skipped nearby cells");
        Choose(RimDpsAnalysisMod.Settings, "不限半径");
        s.Frame();
        Check(GenMapUI.Labels.Count == 5 && old.All(p => GenMapUI.Labels.GetValueOrDefault(p.Key) == p.Value),
            "did not restore finite disk");
    }),
    ("custom radius beyond the native table, extreme radius and unlimited cover the correct rectangle", () =>
    {
        foreach (var (radius, unlimited) in new[] { (99, false), (int.MaxValue, false), (1, true) })
        {
            var s = new Scenario(DpsTargetMode.StrongestEnemy, radius);
            RimDpsAnalysisMod.Settings.UnlimitedRadius = unlimited;
            Find.CurrentMap.Size = new(104, 1, 2);
            UI.Cursor = new(0, 0, 0);
            Find.CameraDriver.CurrentViewRect = new(-2, -2, 1, 1);
            // At radius 99 the final axis cell (99,0) is included, but (99,1) is outside.
            var expected = radius == 99 ? 199 : 208;
            s.Until(() => DpsHitChance.Shots.Count == 2 * expected, frames: 600);
            s.Frame();
            Check(GenMapUI.Labels.Count == 4 && GenMapUI.Labels.Keys.All(Find.CameraDriver.CurrentViewRect.Contains),
                "outside camera or missing labels");
            Find.CameraDriver.CurrentViewRect = new(0, 0, 103, 1);
            s.Frame();
            Check(GenMapUI.Labels.Count == expected && DpsHitChance.Shots.Count == 2 * expected &&
                DpsHitChance.Shots.GroupBy(shot => shot.cell).All(g => g.Count() == 2 && GenMapUI.Labels.ContainsKey(g.Key)) &&
                GenMapUI.Labels.Keys.All(c => c.InBounds(Find.CurrentMap) && (unlimited || c.InHorDistOf(UI.Cursor, radius))),
                $"incorrect coverage or duplicate work for radius {radius}, unlimited={unlimited}");
        }
    }),
    ("whole-map progress survives the cursor leaving the map and moving to a new center", () =>
    {
        var s = new Scenario(DpsTargetMode.StrongestEnemy);
        RimDpsAnalysisMod.Settings.UnlimitedRadius = true;
        Find.CurrentMap.Size = new(12, 1, 12);
        s.Until(() => GenMapUI.Labels.Count == 10);
        var initial = GenMapUI.Labels.Keys.ToHashSet();
        UI.Cursor = IntVec3.Invalid;
        for (var i = 0; i < 20; i++) s.Frame();
        Check(DpsHitChance.Shots.Count == 20, "scan ran outside the map");
        UI.Cursor = new(0, 0, 0);
        s.Frame();
        Check(initial.All(GenMapUI.Labels.ContainsKey), "lost completed cells at the map edge");
        s.Until(() => GenMapUI.Labels.ContainsKey(UI.Cursor), frames: 30);
        s.Until(() => GenMapUI.Labels.Count == 144, frames: 320);
        Check(DpsHitChance.Shots.Count(shot => initial.Contains(shot.cell)) == 20, "repeated completed inner disk");
    }),
    ("zoomed-out labels stay sparse while all cells are calculated and the cursor is always shown", () =>
    {
        var s = new Scenario(DpsTargetMode.StrongestEnemy);
        RimDpsAnalysisMod.Settings.UnlimitedRadius = true;
        Find.CameraDriver.CellSizePixels = 10;
        UI.Cursor = new(31, 0, 31);
        s.Until(() => DpsHitChance.Shots.Count == 2 * 197, frames: 500);
        Check(GenMapUI.Labels.Count is > 1 and < 197 && GenMapUI.Labels.ContainsKey(UI.Cursor),
            "zoomed-out clutter or missing cursor");
        Find.CameraDriver.CellSizePixels = 40;
        s.Frame();
        Check(GenMapUI.Labels.Count == 197, "zooming back in did not restore cached labels");
    }),
    ("a 250 by 250 map scans in distance order without gaps, duplicates or a native table limit", () =>
    {
        var scan = new DpsRadialScan();
        var origin = new IntVec3(71, 0, 120);
        scan.Reset(origin, new IntVec3(250, 1, 250));
        var seen = new HashSet<IntVec3>();
        var lastDistance = 0;
        foreach (var radius in new[] { 8, 64, 100, int.MaxValue })
        {
            while (scan.TryPeek(radius, out var cell))
            {
                var dx = cell.x - origin.x;
                var dz = cell.z - origin.z;
                var distance = dx * dx + dz * dz;
                Check(cell.x is >= 0 and < 250 && cell.z is >= 0 and < 250 && seen.Add(cell), "duplicate or invalid cell");
                Check(distance >= lastDistance && distance <= (long)radius * radius, "out-of-order or out-of-radius cell");
                lastDistance = distance;
                scan.Advance();
            }
            if (radius == 8) Check(seen.Count == 197, "default radius changed");
            if (radius == 64) Check(seen.Count == 12853, "slider maximum incomplete");
        }
        Check(seen.Count == 62500, "full map incomplete");
    }),
    ("strongest enemy has the same body size and protection across all cells", () =>
    {
        var s = new Scenario(DpsTargetMode.StrongestEnemy);
        s.WaitForGrid();
        s.Expect("3", "3", "3", "Tank");
        Check(DpsHitChance.Shots.All(shot => shot.target == null), "real occupant affected hypothetical shot");
    }),
    ("unreachable cells need no contribution list and still display zero", () =>
    {
        var s = new Scenario(DpsTargetMode.StrongestEnemy, radius: 1);
        RimDpsAnalysisMod.Settings.IncludePawns = false;
        s.Until(() => GenMapUI.Labels.Count == 5);
        Check(GenMapUI.Labels.Values.All(value => value == "0") && Widgets.Panel.Contains("0 DPS"),
            "empty contributions broke the zero-DPS label or panel");
    }),
    ("per-cell uses real enemy, friendly and standard unarmored targets", () =>
    {
        var s = new Scenario(DpsTargetMode.PerCell);
        s.WaitForGrid();
        s.Expect("12", "6", "30", "Local");
        Check(!DpsDefenseCalculator.Evaluated.Contains(s.Tank), "per-cell mode ranked a distant enemy");
    }),
    ("no enemies means standard hypothetical target even on occupied cells", () =>
    {
        var s = new Scenario(DpsTargetMode.StrongestEnemy);
        s.Local.Dead = true;
        s.Tank.Downed = true;
        s.WaitForGrid();
        s.Expect("30", "30", "30", "100%");
    }),
    ("switch both ways without moving cursor or ticking game", () =>
    {
        var s = new Scenario(DpsTargetMode.StrongestEnemy);
        s.WaitForGrid();
        Choose(RimDpsAnalysisMod.Settings, "逐格");
        s.Frame();
        Check(GenMapUI.Labels.Count == 0 && !Widgets.Panel.Contains("Tank"), "old global values after switch");
        s.WaitForGrid();
        s.Expect("12", "6", "30", "Local");
        Choose(RimDpsAnalysisMod.Settings, "最强");
        s.Frame();
        Check(GenMapUI.Labels.Count == 0 && !Widgets.Panel.Contains("Local"), "old local values after switch");
        s.WaitForGrid();
        s.Expect("3", "3", "3", "Tank");
    }),
    ("switch during ranking discards partial ranking", () =>
    {
        var s = new Scenario(DpsTargetMode.StrongestEnemy);
        s.Until(() => DpsDefenseCalculator.Evaluated.Count > 0);
        Choose(RimDpsAnalysisMod.Settings, "逐格");
        s.WaitForGrid();
        s.Expect("12", "6", "30", "Local");
    }),
    ("replacing pawn between two shooters never publishes mixed DPS", () =>
    {
        foreach (var afterDamage in new[] { false, true })
        {
            var s = new Scenario(DpsTargetMode.PerCell);
            s.Until(() => afterDamage ? DpsDefenseCalculator.Evaluated.Count == 1 : DpsHitChance.Shots.Count == 1);
            Check(!GenMapUI.Labels.ContainsKey(UI.MouseCell()), "published partial first shot");
            s.Local.Position = new(25, 0, 20);
            s.Tank.Position = UI.MouseCell();
            s.Until(() => GenMapUI.Labels.ContainsKey(UI.MouseCell()));
            Check(GenMapUI.Labels[UI.MouseCell()] == "3" && Widgets.Panel.Contains("Tank"), "mixed or stale target");
        }
    }),
    ("normal refresh keeps old result until the replacement is complete", () =>
    {
        var s = new Scenario(DpsTargetMode.PerCell);
        s.WaitForGrid();
        s.Local.Position = new(25, 0, 20);
        DpsHitChance.Shots.Clear();
        Time.realtimeSinceStartup += 6f;
        s.Until(() => DpsHitChance.Shots.Count == 1);
        s.Expect("12", "6", "30", "Local");
        s.Until(() => GenMapUI.Labels.GetValueOrDefault(UI.MouseCell()) == "30");
        Check(!Widgets.Panel.Contains("Local") && Widgets.Panel.Contains("100%"), "empty tile did not replace panel");
    }),
    ("changing mode between the ray and defense calculation cancels the real shot", () =>
    {
        var s = new Scenario(DpsTargetMode.PerCell);
        s.Until(() => DpsHitChance.Shots.Count == 1);
        Check(DpsDefenseCalculator.Evaluated.Count == 0, "armor was evaluated in the ray frame");
        Choose(RimDpsAnalysisMod.Settings, "最强");
        s.WaitForGrid();
        s.Expect("3", "3", "3", "Tank");
        Check(Widgets.Panel.Contains("最强敌人"), "wrong mode in detail panel");
    }),
    ("arrival on an empty cell restarts all attackers for the live pawn", () =>
    {
        var s = new Scenario(DpsTargetMode.PerCell);
        s.Local.Position = new(25, 0, 20);
        s.Until(() => DpsHitChance.Shots.Count == 1);
        s.Local.Position = UI.MouseCell();
        s.WaitForGrid();
        s.Expect("12", "6", "30", "Local");
        Check(Widgets.Panel.Contains("逐格小人"), "missing per-cell panel label");
    }),
    ("downed occupant remains a real target in per-cell mode", () =>
    {
        var s = new Scenario(DpsTargetMode.PerCell);
        s.Local.Downed = true;
        s.WaitForGrid();
        s.Expect("12", "6", "30", "Local");
        Check(DpsHitChance.Shots[0].target == s.Local, "downed pawn replaced by empty cell");
    }),
    ("closing overlay stops work and reopening re-evaluates targets", () =>
    {
        var s = new Scenario(DpsTargetMode.PerCell);
        s.Until(() => DpsHitChance.Shots.Count == 1);
        RimDpsAnalysisMod.Settings.ShowCellOverlay = false;
        for (var i = 0; i < 20; i++) s.Frame();
        Check(GenMapUI.Labels.Count == 0 && DpsHitChance.Shots.Count == 1, "work continued when closed");
        s.Local.Position = new(25, 0, 20);
        RimDpsAnalysisMod.Settings.ShowCellOverlay = true;
        s.WaitForGrid();
        s.Expect("30", "6", "30", "100%");
    }),
};

var failures = 0;
foreach (var (name, test) in cases)
{
    try { test(); Console.WriteLine($"PASS {name}"); }
    catch (Exception ex) { failures++; Console.Error.WriteLine($"FAIL {name}: {ex.Message}"); }
}
Console.WriteLine($"{cases.Length - failures}/{cases.Length} passed");
return failures == 0 ? 0 : 1;

static void Choose(RimDpsAnalysisSettings settings, string prefix = "-", float? slider = null, int? numeric = null)
{
    Listing_Standard.Choice = prefix;
    Listing_Standard.SliderValue = slider;
    Listing_Standard.NumericInput = numeric;
    settings.Draw(new Rect(0,0,560,420));
}
static void Check(bool ok, string error) { if (!ok) throw new Exception(error); }

sealed class Scenario
{
    private readonly DpsMapComponent component;
    public Pawn Tank { get; }
    public Pawn Local { get; }

    public Scenario(DpsTargetMode mode, int radius = 2)
    {
        var map = Find.CurrentMap = new Map();
        Find.CameraDriver = new();
        UI.Cursor = new(10, 0, 10);
        component = new DpsMapComponent(map);
        RimDpsAnalysisMod.Settings = new() { ShowCellOverlay = true, TargetMode = mode, OverlayRadius = radius };
        DpsHitChance.Shots.Clear();
        DpsDefenseCalculator.Evaluated.Clear();
        GenMapUI.Labels.Clear();
        var enemy = new Faction();
        // Combined raw DPS 30. Hit chance is the supplied body size in this fixture.
        Tank = new() { LabelCap = "Tank", Faction = enemy, Position = new(21,0,10), Incoming = .2f, BodySize = .5f };
        Local = new() { LabelCap = "Local", Faction = enemy, Position = UI.MouseCell(), Incoming = .5f, BodySize = .8f };
        map.AllPawnsSpawned.AddRange([
            new() { Drafted = true, Firepower = 10, LabelCap = "A" },
            new() { Drafted = true, Firepower = 20, LabelCap = "B" },
            Tank, Local, new() { LabelCap = "Ally", Position = new(11,0,10), Incoming = .2f }
        ]);
    }

    public void Frame()
    {
        Time.realtimeSinceStartup += .025f;
        GenMapUI.Labels.Clear();
        Widgets.Panel = "";
        var shots = DpsHitChance.Shots.Count;
        var defenseChecks = DpsDefenseCalculator.Evaluated.Count;
        component.MapComponentOnGUI();
        if (DpsHitChance.Shots.Count - shots + DpsDefenseCalculator.Evaluated.Count - defenseChecks > 1)
            throw new Exception("more than one ray or defense check per repaint");
    }

    public void Until(Func<bool> ready, int frames = 100)
    {
        for (var i = 0; i < frames; i++)
        {
            Frame();
            if (ready()) return;
        }
        throw new Exception($"timed out: {Widgets.Panel}");
    }

    public void WaitForGrid() => Until(() => GenMapUI.Labels.Count == 13); // Full radius-2 disk.

    public void Expect(string first, string second, string third, string panel)
    {
        var values = Enumerable.Range(0, 3).Select(x => GenMapUI.Labels[UI.MouseCell() + new IntVec3(x, 0, 0)]).ToArray();
        if (!values.SequenceEqual([first, second, third]) || !Widgets.Panel.Contains(panel))
            throw new Exception($"unexpected labels {string.Join(", ", values)} and panel {Widgets.Panel}");
    }
}
