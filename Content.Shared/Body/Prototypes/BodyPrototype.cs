// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._GraveShift.Body.Prototypes; // GraveShift
using Robust.Shared.Prototypes;

namespace Content.Shared.Body.Prototypes;

[Prototype]
public sealed partial class BodyPrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;

    [DataField("name", required: true)]
    public string Name { get; private set; } = "";

    [DataField("root", required: true)] public string Root { get; private set; } = string.Empty;

    // GraveShift - only the slots need their own reader
    [DataField("slots", required: true, customTypeSerializer: typeof(BodyPrototypeSlotsSerializer))]
    public Dictionary<string, BodyPrototypeSlot> Slots { get; private set; } = new();
}

[DataRecord]
public sealed partial record BodyPrototypeSlot(EntProtoId? Part, HashSet<string> Connections, Dictionary<string, string> Organs);
