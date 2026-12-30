// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Goobstation.Server._GraveShift.NanoChat;

/// <summary>
/// On a person while they are in a NanoChat call, so that what they say can be passed on.
/// </summary>
[RegisterComponent, Access(typeof(NanoChatCallSystem))]
public sealed partial class NanoChatCallerComponent : Component;
