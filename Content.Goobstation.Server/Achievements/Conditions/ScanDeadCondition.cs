using Content.Server.Medical.HealthAnalyzer; // GraveShift - analyzer system moved
using Content.Shared.Item;
using Content.Shared.MedicalScanner;
using Content.Shared.Mobs.Systems;

namespace Content.Goobstation.Server.Achievements.Conditions;

public sealed partial class ScanDeadCondition : AchievementCondition;

public sealed partial class ScanDeadConditionSystem : AchievementConditionSystem<ScanDeadCondition>
{
    [Dependency] private MobStateSystem _mobState = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ItemComponent, HealthAnalyzerDoAfterEvent>(OnScanned, after: [typeof(ServerHealthAnalyzerSystem)]);
    }

    private void OnScanned(Entity<ItemComponent> ent, ref HealthAnalyzerDoAfterEvent args)
    {
        if (!args.Handled || args.Cancelled || args.Target is not { } target || !_mobState.IsDead(target))
            return;

        ProgressAll(args.User);
    }
}
