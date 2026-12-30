// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.GameTicking.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.GameTicking;

public sealed partial class ServerGameTicker
{
    /// <summary>
    /// Every game rule of the given prototype that was added this round, including rules that already ended.
    /// An ended rule no longer has a <see cref="GameRuleComponent"/>, so component queries miss it;
    /// the event schedulers (SecretPlus, game director) use this for occurrence limits and reoccurrence delays.
    /// </summary>
    public IEnumerable<GameRule> GetRoundGameRules(EntProtoId proto)
    {
        foreach (var rule in AllRoundGameRules)
        {
            if (Deleted(rule.Uid) || MetaData(rule.Uid).EntityPrototype is not { } id || id != proto)
                continue;

            yield return rule;
        }
    }
}
