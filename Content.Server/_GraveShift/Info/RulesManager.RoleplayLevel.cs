// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common._GraveShift.Roleplay;
using Content.Shared.CCVar;
using Content.Shared.Info;

namespace Content.Server.Info;

public sealed partial class RulesManager
{
    /// <summary>
    /// The roleplay level that the rules name. Everyone gets it together with the rules when they connect.
    /// </summary>
    public RoleplayLevelInfo RoleplayLevel { get; private set; }

    /// <summary>
    /// Changes the level and tells everyone, without asking anyone to accept the rules again.
    /// </summary>
    public void SetRoleplayLevel(RoleplayLevelInfo level)
    {
        if (RoleplayLevel == level)
            return;

        RoleplayLevel = level;
        _netManager.ServerSendToAll(new SendRulesInformationMessage
        {
            CoreRules = _cfg.GetCVar(CCVars.RulesFile),
            ShouldShowRules = false,
            RoleplayLevel = level,
        });
    }
}
