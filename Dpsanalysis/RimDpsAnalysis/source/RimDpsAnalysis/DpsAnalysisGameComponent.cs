using Verse;

namespace RimDpsAnalysis;

public sealed class DpsAnalysisGameComponent : GameComponent
{
    public static DpsAnalysisGameComponent? Instance { get; private set; }
    public Thing? Target { get; private set; }

    public DpsAnalysisGameComponent(Game game)
    {
        Instance = this;
    }

    public void SetTarget(Thing target) => Target = target;

    public void ClearTarget() => Target = null;

    public override void ExposeData()
    {
        Thing? target = Target;
        Scribe_References.Look(ref target, "dpsTarget");
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            Target = target;
        }
        Instance = this;
    }
}
