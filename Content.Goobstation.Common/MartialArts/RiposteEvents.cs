// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Goobstation.Common.MartialArts;

[ImplicitDataDefinitionForInheritors]
public abstract partial class BaseRiposteCheckEvent : EntityEventArgs, IHandleableEvent
{
    /// <inheritdoc/>
    public bool Handled { get; set; }
}

public sealed partial class CanDoCQCEvent : BaseRiposteCheckEvent;
