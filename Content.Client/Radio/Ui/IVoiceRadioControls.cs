// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Client.UserInterface;

namespace Content.Client.Radio.Ui;

/// <summary>
/// Makes the voice chat part of a handheld radio's or intercom's window. The voice chat code is in an assembly that
/// this one cannot see.
/// </summary>
public interface IVoiceRadioControls
{
    Control Create(BoundUserInterface ui);
}
