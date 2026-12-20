using Content.Shared.EntityTable;
using Content.Shared.EntityTable.Conditions;
using Content.Shared.EntityTable.EntitySelectors;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared.EntityTable.Conditions;

/// <summary>
/// Condition that passes only if any of the listed holidays is currently active.
/// Lives in Shared so that the client can read entity tables that use it; the
/// actual holiday check is answered on the server through <see cref="HolidayTableCheckEvent"/>.
/// </summary>
public sealed partial class HolidayTableCondition : EntityTableCondition
{
    /// <summary>
    /// IDs of holiday prototypes (server-side <c>HolidayPrototype</c>).
    /// </summary>
    [DataField]
    public List<string> Holidays = [];

    protected override bool EvaluateImplementation(EntityTableSelector root,
        IEntityManager entMan,
        IPrototypeManager proto,
        EntityTableContext ctx)
    {
        var ev = new HolidayTableCheckEvent(Holidays);
        entMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
        return ev.Result;
    }
}

/// <summary>
/// Raised to ask whether any of <see cref="Holidays"/> is currently active.
/// </summary>
[ByRefEvent]
public record struct HolidayTableCheckEvent(List<string> Holidays, bool Result = false);
