// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Server.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Administration.Managers;
using Content.Server.Doors.Systems;
using Content.Shared.Administration;
using Content.Shared.Atmos.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using ServerVoiceSystem = Content.Goobstation.Server.VoiceChat.VoiceChatSystem;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// What walls, doors, windows, vacuum and containers do to who hears whom. The speaker stands on tile 0 of a
/// three tiles wide corridor, and obstacles go across it at tile 3.
/// </summary>
[TestOf(typeof(ServerVoiceSystem))]
public sealed class VoiceAcousticsTest : VoiceGameTest
{
    private const int Obstacle = 3;

    [SidedDependency(Side.Server)] private DoorSystem _doors = default!;
    [SidedDependency(Side.Server)] private SharedEntityStorageSystem _storage = default!;
    [SidedDependency(Side.Server)] private SharedMapSystem _maps = default!;
    [SidedDependency(Side.Server)] private IAdminManager _admins = default!;

    [Test]
    public async Task AWallStopsAVoiceButNotForGhosts()
    {
        await BuildCorridor();
        var (speaker, _) = await AddSpeaker();
        var (listener, _) = await AddListener(5);
        var (ghost, _) = await AddPlayer(5.5f, 0.5f, Ghost);
        var (ghostSpeaker, _) = await AddPlayer(0.5f, 0.5f, Ghost);
        AssertClean(await Audience(speaker, listener), "open corridor");

        await BuildAcross("WallSolid");
        Assert.That(await Audience(speaker, listener), Is.Empty, "Heard through a wall.");
        AssertClean(await Audience(speaker, ghost), "ghost behind a wall");
        AssertClean(await Audience(ghostSpeaker, ghost), "ghost to ghost through a wall");

        // With the setting off it goes by distance alone again, and nothing is judged.
        await OverrideCVar(Side.Server, GoobCVars.VoiceChatAcoustics, false);
        var entries = await Audience(speaker, listener);
        Assert.That(entries, Has.Count.EqualTo(1));
        Assert.That(entries[0].Route, Is.EqualTo(VoiceRoute.Direct));
        Assert.That(entries[0].Acoustic, Is.Null);

        await Server.WaitPost(() => SetVacuum(Map));
        await RunTicksSync(60);
        Assert.That(await Audience(speaker, listener), Has.Count.EqualTo(1), "Vacuum mattered with the setting off.");
    }

    [Test]
    public async Task AClosedDoorMufflesAndShortensUntilItIsOpened()
    {
        await BuildCorridor();
        var listenerBody = await EmbodyClient(5.5f, 0.5f);
        var listener = ServerSession!;
        var (speaker, _) = await AddSpeaker();
        var door = await BuildAcross("Airlock");

        AssertMuffled(await Audience(speaker, listener), "5 tiles, door closed");

        // What the server judged reaches the client.
        var frames = await Speak(speaker);
        Assert.That(frames, Has.Count.EqualTo(1));
        Assert.That(frames[0].Acoustic, Is.Not.Null);
        Assert.That(frames[0].Acoustic!.Value.MuffleFactor, Is.GreaterThan(0.5f));
        Assert.That(frames[0].Acoustic!.Value.GainFactor, Is.LessThan(1f));

        await MoveAlong(listenerBody, 9);
        Assert.That(await Audience(speaker, listener), Is.Empty, "A closed door did not shorten the reach.");

        await Server.WaitPost(() => _doors.StartOpening(door));
        var open = false;
        for (var i = 0; i < 200 && !open; i++)
        {
            await RunTicksSync(1);
            await Server.WaitPost(() => open = SEntMan.GetComponent<DoorComponent>(door).State == DoorState.Open);
        }

        Assert.That(open, Is.True, "The door did not open.");
        AssertClean(await Audience(speaker, listener), "9 tiles, door open");
    }

    [Test]
    public async Task AWindowMufflesAndShortens()
    {
        await BuildCorridor();
        var (speaker, _) = await AddSpeaker();
        var (listener, listenerBody) = await AddListener(5);
        await BuildAcross("Window");

        AssertMuffled(await Audience(speaker, listener), "5 tiles");

        await MoveAlong(listenerBody, 9);
        Assert.That(await Audience(speaker, listener), Is.Empty, "A window did not shorten the reach.");
    }

    [Test]
    public async Task VacuumCarriesNothingInPerson()
    {
        await BuildCorridor();
        var (speaker, _) = await AddSpeaker();
        var (listener, _) = await AddListener(2);
        var (ghost, _) = await AddPlayer(2.5f, 0.5f, Ghost);
        AssertClean(await Audience(speaker, listener), "with air");

        // Pressure is looked at again after half a second.
        await Server.WaitPost(() => SetVacuum(Map));
        await RunTicksSync(60);
        Assert.That(await Audience(speaker, listener), Is.Empty, "Heard through vacuum.");
        AssertClean(await Audience(speaker, ghost), "ghost in vacuum");

        await Server.WaitPost(() => SetAir(Map));
        await RunTicksSync(60);
        AssertClean(await Audience(speaker, listener), "air again");
    }

    [Test]
    public async Task AChannelMemberGetsTheRadioCopyWhenTheAirOrTheWayFails()
    {
        await StartVoiceRadio();
        await BuildCorridor();

        var (speaker, speakerBody) = await AddSpeaker();
        var (member, memberBody) = await AddListener(2);
        var (stranger, strangerBody) = await AddPlayer(2.5f, 1.5f);
        await WearHeadsets(speakerBody, memberBody);
        await Tune(speakerBody);

        AssertRoute(await Audience(speaker, member), VoiceRoute.Direct, "open corridor");

        // About 18 kPa: a stranger still hears it faintly, a member gets the radio instead.
        await Server.WaitPost(() => SetAir(Map, 0.18f));
        await RunTicksSync(60);
        AssertRoute(await Audience(speaker, member), VoiceRoute.Radio, "thin air");
        var faint = await Audience(speaker, stranger);
        AssertRoute(faint, VoiceRoute.Direct, "stranger in thin air");
        Assert.That(faint[0].Acoustic!.Value.GainFactor, Is.LessThan(0.5f));

        await Server.WaitPost(() => SetVacuum(Map));
        await RunTicksSync(60);
        AssertRoute(await Audience(speaker, member), VoiceRoute.Radio, "vacuum");
        Assert.That(await Audience(speaker, stranger), Is.Empty);

        await Server.WaitPost(() => SetAir(Map));
        await RunTicksSync(60);
        var door = await BuildAcross("Airlock");
        await MoveAlong(memberBody, 5);
        var near = await Audience(speaker, member);
        AssertRoute(near, VoiceRoute.Direct, "behind a door, within reach");
        AssertMuffled(near, "behind a door, within reach");

        await MoveAlong(memberBody, 9);
        await Move(strangerBody, 9.5f, 1.5f);
        AssertRoute(await Audience(speaker, member), VoiceRoute.Radio, "behind a door, past the reach");
        Assert.That(await Audience(speaker, stranger), Is.Empty);

        // A shout gets that far through the door, but a member still has one copy, by radio.
        await SetMode(speaker, VoiceTalkMode.Shout);
        AssertRoute(await Audience(speaker, stranger), VoiceRoute.Direct, "shout");
        AssertRoute(await Audience(speaker, member), VoiceRoute.Radio, "shout");
        await SetMode(speaker, VoiceTalkMode.Talk);

        await Server.WaitPost(() => SEntMan.DeleteEntity(door));
        await Place("WallSolid", Obstacle, 0);
        await MoveAlong(memberBody, 5);
        AssertRoute(await Audience(speaker, member), VoiceRoute.Radio, "behind a wall");
    }

    [Test]
    public async Task SpeakingIntoARadioWorksInVacuum()
    {
        await StartVoiceRadio();
        await BuildCorridor();

        var member = await EmbodyClient(2.5f, 0.5f);
        var (speaker, speakerBody) = await AddSpeaker();
        await WearHeadsets(speakerBody, member);
        await Tune(speakerBody);
        await Server.WaitPost(() => SetVacuum(Map));
        await RunTicksSync(60);

        await ForgetFrames();
        // The radio mixer waits for a second frame and a short real delay before it sends.
        await Server.WaitPost(() =>
        {
            for (var i = 0; i < 4; i++)
                HandleFrame(speaker);
        });

        var frames = new List<MsgVoiceFrame>();
        for (var i = 0; i < 100 && frames.Count == 0; i++)
        {
            await Task.Delay(20);
            await RunTicksSync(2);
            frames = await Frames();
        }

        Assert.That(frames, Is.Not.Empty, "Nothing came over the radio.");
        Assert.That(frames, Has.All.Matches<MsgVoiceFrame>(frame => frame.Route == VoiceRoute.Radio));
    }

    [Test]
    public async Task VoiceOfGodIgnoresWallsAndVacuum()
    {
        await BuildCorridor();
        await EmbodyClient(5.5f, 0.5f);
        var (god, _) = await AddSpeaker();
        await BuildAcross("WallSolid");
        await Server.WaitPost(() => SetVacuum(Map));
        await RunTicksSync(60);
        Assert.That(await Speak(god), Is.Empty);

        await Server.WaitPost(() => _admins.PromoteHost(god));
        await RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(_admins.HasAdminFlag(god, AdminFlags.Admin), Is.True);
            Voice.StartGodVoice(god, Voice.GodTargetPlayer(ServerSession!));
        });

        var frames = await Speak(god);
        await Server.WaitPost(() => Voice.StopGodVoice(god));

        Assert.That(frames, Is.Not.Empty);
        Assert.That(frames[0].Route, Is.EqualTo(VoiceRoute.God));
        Assert.That(frames[0].Acoustic, Is.Null);
    }

    [Test]
    public async Task AClosedLockerShortensTheReachButNeverStopsAVoiceNearBy()
    {
        await BuildCorridor();
        var (speaker, body) = await AddSpeaker();
        var (listener, listenerBody) = await AddListener(9);
        // 9.8 tiles off: within reach in the open, and past it with the locker's share added.
        await Move(listenerBody, 10.3f, 0.5f);
        AssertClean(await Audience(speaker, listener), "outside the locker");

        var locker = await Place("ClosetEmergency", 0, 0, false);
        await Server.WaitAssertion(() =>
        {
            Assert.That(_storage.Insert(body, locker), Is.True);
            _storage.CloseStorage(locker);
        });
        await RunTicksSync(5);

        Assert.That(await Audience(speaker, listener), Is.Empty, "The locker did not shorten the reach.");

        await MoveAlong(listenerBody, 2);
        var entries = await Audience(speaker, listener);
        AssertRoute(entries, VoiceRoute.Direct, "beside the locker");
        Assert.That(entries[0].Acoustic!.Value.GainFactor, Is.LessThan(1f));

        await SetMode(speaker, VoiceTalkMode.Whisper);
        await MoveAlong(listenerBody, 1);
        AssertRoute(await Audience(speaker, listener), VoiceRoute.Direct, "a whisper beside the locker");
    }

    /// <summary>
    /// Floor from tile -1 to 14, three wide. It has no atmosphere of its own, so the air on it is the map's.
    /// </summary>
    private async Task BuildCorridor()
    {
        var grid = Pair.TestMap!.Grid;
        var tile = Pair.TestMap.Tile.Tile;
        await Server.WaitPost(() =>
        {
            for (var x = -1; x <= 14; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    _maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), tile);
                }
            }
        });
        await RunTicksSync(5);

        // A grid of this size is given an atmosphere, which would start out without any air.
        await Server.WaitPost(() => SEntMan.RemoveComponent<GridAtmosphereComponent>(grid.Owner));
        await RunTicksSync(5);
    }

    private async Task<EntityUid> Place(string prototype, int x, int y, bool anchored = true)
    {
        var uid = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            var coordinates = new EntityCoordinates(Pair.TestMap!.Grid.Owner, new Vector2(x + 0.5f, y + 0.5f));
            uid = SEntMan.SpawnAttachedTo(prototype, coordinates);
            if (anchored)
                Assert.That(SEntMan.GetComponent<TransformComponent>(uid).Anchored, Is.True, prototype);
        });
        await RunTicksSync(5);
        return uid;
    }

    /// <summary>
    /// Closes the corridor with walls at the sides and the given structure in the middle, which is returned.
    /// </summary>
    private async Task<EntityUid> BuildAcross(string middle)
    {
        await Place("WallSolid", Obstacle, -1);
        await Place("WallSolid", Obstacle, 1);
        return await Place(middle, Obstacle, 0);
    }

    private Task<(ICommonSession Session, EntityUid Body)> AddSpeaker()
    {
        return AddListener(0);
    }

    private Task<(ICommonSession Session, EntityUid Body)> AddListener(int tile)
    {
        return AddPlayer(tile + 0.5f, 0.5f);
    }

    private Task MoveAlong(EntityUid body, int tile)
    {
        return Move(body, tile + 0.5f, 0.5f);
    }

    private static void AssertRoute(List<VoiceAudienceEntry> entries, VoiceRoute route, string when)
    {
        Assert.That(entries, Has.Count.EqualTo(1), $"Exactly one copy: {when}.");
        Assert.That(entries[0].Route, Is.EqualTo(route), when);
    }

    private static void AssertClean(List<VoiceAudienceEntry> entries, string when)
    {
        AssertRoute(entries, VoiceRoute.Direct, when);
        Assert.That(entries[0].Acoustic, Is.EqualTo(VoiceAcoustic.Clean), when);
    }

    private static void AssertMuffled(List<VoiceAudienceEntry> entries, string when)
    {
        AssertRoute(entries, VoiceRoute.Direct, when);
        Assert.That(entries[0].Acoustic, Is.Not.Null, when);
        Assert.That(entries[0].Acoustic!.Value.MuffleFactor, Is.GreaterThan(0.5f), when);
        Assert.That(entries[0].Acoustic!.Value.GainFactor, Is.LessThan(1f), when);
    }
}
