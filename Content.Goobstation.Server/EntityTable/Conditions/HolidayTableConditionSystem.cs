using Content.Goobstation.Shared.EntityTable.Conditions;
using Content.Server.Holiday;

namespace Content.Goobstation.Server.EntityTable.Conditions;

/// <summary>
/// Answers <see cref="HolidayTableCheckEvent"/> for <see cref="HolidayTableCondition"/>.
/// </summary>
public sealed partial class HolidayTableConditionSystem : EntitySystem
{
    [Dependency] private HolidaySystem _holiday = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<HolidayTableCheckEvent>(OnCheck);
    }

    private void OnCheck(ref HolidayTableCheckEvent args)
    {
        foreach (var holiday in args.Holidays)
        {
            if (!_holiday.IsCurrentlyHoliday(holiday))
                continue;

            args.Result = true;
            return;
        }
    }
}
