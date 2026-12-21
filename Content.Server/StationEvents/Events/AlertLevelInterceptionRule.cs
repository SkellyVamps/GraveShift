// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.StationEvents.Components;
using Content.Shared.AlertLevel;
using Content.Shared.GameTicking.Components;

namespace Content.Server.StationEvents.Events;

public sealed partial class AlertLevelInterceptionRule : StationEventSystem<AlertLevelInterceptionRuleComponent>
{
    [Dependency] private AlertLevelSystem _alertLevel = default!;

    protected override void Started(EntityUid uid, AlertLevelInterceptionRuleComponent component, GameRuleComponent gameRule, GameRuleStartedEvent args) // Goobstation - Changed an indent.
    {
        base.Started(uid, component, gameRule, args);

        if (!TryGetRandomStation(out var chosenStation))
            return;

        if (!component.OverrideAlert // Goobstation
            && (!_alertLevel.TryGetLevel(chosenStation.Value, out var level)
                || !_alertLevel.TryGetDefaultLevel(chosenStation.Value, out var defaultLevel)
                || level != defaultLevel))
            return;

        _alertLevel.SetLevel(chosenStation.Value,
            component.AlertLevel,
            force: true,
            locked: component.Locked); // Goobstation
    }
}