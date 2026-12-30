// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Shared._Shitmed.Body.Events;
[ByRefEvent]
public readonly record struct BodyPartEnableChangedEvent(bool Enabled);
