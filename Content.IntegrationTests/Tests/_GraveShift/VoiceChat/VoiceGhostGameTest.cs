// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using Content.Goobstation.Server._GraveShift.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Administration.Managers;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// The living, ordinary ghosts and admin ghosts.
/// </summary>
public abstract class VoiceGhostGameTest : VoiceRadioDeviceGameTest
{
    protected const string AdminGhost = "AdminObserver";
    protected const string CentralCommand = "Central Command";

    protected static readonly VoiceRoute[] Nothing = Array.Empty<VoiceRoute>();
    protected static readonly VoiceRoute[] ByRadio = { VoiceRoute.Radio };
    protected static readonly VoiceRoute[] InPerson = { VoiceRoute.Direct };
    protected static readonly VoiceRoute[] BySpeaker = { VoiceRoute.RadioSpeaker };

    [SidedDependency(Side.Server)] protected IAdminManager Admin = default!;
    [SidedDependency(Side.Server)] protected MobStateSystem Mobs = default!;
    [SidedDependency(Side.Server)] protected VoiceGhostSystem Ghosts = default!;

    [TearDown]
    public async Task ForgetRightsAndName()
    {
        // The next test uses the same client, and the server keeps the name until they disconnect.
        var name = VoiceGhostName.Own;
        await Server.WaitPost(() =>
        {
            SetAdmin(ServerSession!, true);
            name = Ghosts.GetName(ServerSession!.UserId);
        });
        if (name == VoiceGhostName.Own)
            return;

        await Haunt(ServerSession!, AdminGhost);
        await SetName(ServerSession!, VoiceGhostName.Own);
    }

    /// <summary>
    /// Players from the same computer, as all of them are in tests, start as admins. Server thread.
    /// </summary>
    protected void SetAdmin(ICommonSession session, bool active)
    {
        if (Admin.IsAdmin(session) == active)
            return;

        if (active)
            Admin.ReAdmin(session);
        else
            Admin.DeAdmin(session);
    }

    protected async Task ChangeAdmin(ICommonSession session, bool active)
    {
        await Server.WaitPost(() => SetAdmin(session, active));
        await RunTicksSync(5);
    }

    /// <summary>
    /// Moves a player into a new ghost at the place of their body, or far away if they have none.
    /// </summary>
    protected async Task<EntityUid> Haunt(ICommonSession session, string prototype)
    {
        var ghost = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            var at = session.AttachedEntity is { } body
                ? Transforms.GetMapCoordinates(body)
                : new MapCoordinates(Far, 0f, Map);
            ghost = SEntMan.Spawn(prototype, at);
        });
        await Attach(session, ghost);
        return ghost;
    }

    protected async Task Attach(ICommonSession session, EntityUid body)
    {
        await Server.WaitAssertion(() => Assert.That(Players.SetAttachedEntity(session, body, true), Is.True));
        await RunTicksSync(5);
    }

    protected async Task Die(EntityUid body)
    {
        await Server.WaitPost(() => Mobs.ChangeMobState(body, MobState.Dead));
        await RunTicksSync(5);
    }

    protected async Task SetName(ICommonSession admin, VoiceGhostName name)
    {
        await Change(() => Ghosts.TrySetName(admin, name), $"{name} was refused.");
    }
}
