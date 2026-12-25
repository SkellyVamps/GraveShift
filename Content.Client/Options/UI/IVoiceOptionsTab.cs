// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Client.UserInterface;

namespace Content.Client.Options.UI;

/// <summary>
/// Makes the Voice tab of the options menu. The voice chat code is in an assembly that this one cannot see.
/// </summary>
public interface IVoiceOptionsTab
{
    Control CreateTab();
}
