// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Client.News.Conditions;
using Content.Shared.CCVar;
using Robust.Shared.Configuration;

namespace Content.Goobstation.Client._GraveShift.News;

/// <summary>
/// The server has a Patreon link, so asking for support makes sense.
/// </summary>
public sealed partial class PatreonLinkSet : NewsCondition
{
    public override bool Check(IDependencyCollection deps)
    {
        return !string.IsNullOrWhiteSpace(deps.Resolve<IConfigurationManager>().GetCVar(CCVars.InfoLinksPatreon));
    }
}
