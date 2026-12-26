// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using Content.IntegrationTests.Tests.Helpers;
using Content.Server._GraveShift.Construction;

namespace Content.IntegrationTests.Tests._GraveShift.Construction;

/// <summary>
/// Remembers how the crafting and building of an entity ended.
/// </summary>
public sealed partial class InitialConstructionListenerSystem : TestListenerSystem<InitialConstructionEndedEvent>;
