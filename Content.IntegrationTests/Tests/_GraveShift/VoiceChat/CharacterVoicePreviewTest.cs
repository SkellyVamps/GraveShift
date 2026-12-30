// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Content.Goobstation.Common._GraveShift.VoiceChat;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Server._GraveShift.VoiceChat;
using Content.Goobstation.Server.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Administration.Managers;
using Content.Server.GameTicking;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// Listening to a character's voice in the lobby. Only the player hears it.
/// </summary>
[TestOf(typeof(CharacterVoiceSystem))]
public sealed class CharacterVoicePreviewTest : CharacterVoiceGameTest
{
    // The recordings of this server cannot be opened a second time.
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Destructive = true,
    };

    [SidedDependency(Side.Server)] private IAdminManager _admins = default!;
    [SidedDependency(Side.Server)] private ServerGameTicker _ticker = default!;
    [SidedDependency(Side.Server)] private ILogManager _log = default!;
    [SidedDependency(Side.Server)] private VoiceLogManager _logs = default!;

    private static readonly VoiceEffectSettings Real = default;

    public override async Task DoSetup()
    {
        await base.DoSetup();
        await StartVoiceRadio();
        await Server.WaitPost(() => Players.SetAttachedEntity(ServerSession!, null, true));
        await RunVoiceRefresh();
    }

    [Test]
    public async Task OnlyThePlayerHearsIt()
    {
        var other = await AddLobbyPlayer();
        Assert.That(await Speak(other, Real), Has.Count.EqualTo(1));

        // Someone else's preview is silent for the lobby.
        await Start(other, Low);
        var theirs = await Now(other);
        Assert.That(theirs, Is.EqualTo(Changed(Low, VoiceSpeciesColour.Hiss) with { Preview = true }));
        Assert.That(await Speak(other, theirs), Is.Empty);
        Assert.That(await Speak(other, Real), Is.Empty, "The lobby heard someone who believes to be alone.");

        // One's own comes back, but never the real voice.
        await Start(ServerSession!, High);
        var own = await Now(ServerSession!);
        Assert.That(await Speak(ServerSession!, Real), Is.Empty);
        var frames = await Speak(ServerSession!, own);
        Assert.That(frames.Select(frame => (frame.Global, frame.Route)), Is.EqualTo(new[] { (true, VoiceRoute.Lobby) }));

        // Frames changed with the last position of a slider are still played.
        await Start(ServerSession!, Low);
        Assert.That(await Speak(ServerSession!, own), Has.Count.EqualTo(1));

        await Stop(other);
        Assert.That(await Speak(other, theirs), Is.Empty, "The last frames of the preview went to the lobby.");
        Assert.That(await Speak(other, Real), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task TheVoiceOfGodDoesNotCarryIt()
    {
        var god = await AddLobbyPlayer();
        await Server.WaitPost(() => _admins.PromoteHost(god));
        await RunTicksSync(10);
        await Server.WaitPost(() => Voice.StartGodVoice(god, Voice.GodTargetPlayer(ServerSession!)));
        await Start(god, Low);
        var preview = await Now(god);
        Assert.That(await Speak(god, preview), Is.Empty);
        await Stop(god);
        Assert.That(await Speak(god, preview), Is.Empty, "The last frames of the preview were sent as the voice of god.");

        // It is still on, so this test would have heard them.
        Assert.That((await Speak(god, Real)).Select(frame => frame.Route), Is.Not.Empty.And.All.EqualTo(VoiceRoute.God));
        await Server.WaitPost(() => Voice.StopGodVoice(god));
    }

    [Test]
    public async Task AChangeStartsNothing()
    {
        var session = await AddLobbyPlayer();
        await Refuse(() => Slide(High), "A change started a preview.");
        Assert.That(await IsOn(session), Is.False);

        await Start(session, Low);
        await Change(() => Slide(High), "The change was refused.");
        Assert.That((await Now(session)).Character.Voice, Is.EqualTo(High));

        // The slider still moves when the time is up.
        await RunSeconds(31);
        await Refuse(() => Slide(Low), "A change that came too late started a new preview.");
        Assert.That(await IsOn(session), Is.False);

        bool Slide(VoiceProfile voice)
        {
            return Characters.TryPreview(session, voice, "Reptilian", true, false);
        }
    }

    [Test]
    public async Task TheLastChangeIsNotLost()
    {
        var session = await AddLobbyPlayer();
        await Start(session, Low);

        // After a hang, all that a moving slider sent arrives at once.
        await Hang(1f);
        await Server.WaitAssertion(() => Assert.That(Voice.GetEffect(session.UserId).Character.Voice.Pitch, Is.Not.EqualTo(1f)));
        await Task.Delay(1100);
        await RunTicksSync(5);
        Assert.That((await Now(session)).Character.Voice.Pitch, Is.EqualTo(1f));

        // One that is still waiting at the end starts nothing.
        await Hang(2f);
        await Stop(session);
        await Task.Delay(1100);
        await RunTicksSync(5);
        Assert.That(await IsOn(session), Is.False);

        Task Hang(float last)
        {
            return Server.WaitPost(() =>
            {
                for (var i = 9; i >= 0; i--)
                {
                    Characters.TryPreview(session, new VoiceProfile(last - i * 0.1f, 0f), "Reptilian", true, false);
                }
            });
        }
    }

    [Test]
    public async Task ItEndsInEveryWay()
    {
        var session = await AddLobbyPlayer();

        // By itself, however often the voice is changed.
        await Start(session, Low);
        await RunSeconds(20);
        await Start(session, High);
        Assert.That(await IsOn(session), Is.True);
        await RunSeconds(11);
        Assert.That(await IsOn(session), Is.False, "It did not end by itself.");
        Assert.That(await Now(session), Is.EqualTo(Real));

        await Start(session, Low);
        await Stop(session);
        Assert.That(await IsOn(session), Is.False);

        // The round starts for them.
        await Start(session, Low);
        await Server.WaitPost(() => Players.SetAttachedEntity(session, SpawnBody(Human, 0f), true));
        await RunTicksSync(5);
        Assert.That(await IsOn(session), Is.False);
        await Refuse(() => Request(session, Low), "Somebody in the round listened to themselves.");
        await Server.WaitPost(() => Players.SetAttachedEntity(session, null, true));

        await Start(session, Low);
        await OverrideCVar(Side.Server, CharacterVoiceCVars.Enabled, false);
        await RunTicksSync(5);
        Assert.That(await IsOn(session), Is.False);
        await Refuse(() => Request(session, Low), "It started although the server has no character voices.");
        await OverrideCVar(Side.Server, CharacterVoiceCVars.Enabled, true);

        await Start(session, Low);
        await OverrideCVar(Side.Server, GoobCVars.VoiceChatEnabled, false);
        await RunTicksSync(5);
        Assert.That(await IsOn(session), Is.False);
        await Refuse(() => Request(session, Low), "It started without voice chat.");
    }

    [Test]
    public async Task ItEndsWithTheConnection()
    {
        var session = await AddLobbyPlayer();
        await Start(session, Low);
        await Server.RemoveDummySession(session);
        await RunTicksSync(5);
        Assert.That(await IsOn(session), Is.False);
    }

    [Test]
    public async Task TheClientIsTold()
    {
        var started = new List<TimeSpan>();
        var ended = new List<CharacterVoicePreviewEnd>();
        var listener = CEntMan.System<CharacterVoicePreviewListenerSystem>();
        await Client.WaitPost(() =>
        {
            listener.Started += started.Add;
            listener.Ended += ended.Add;
        });
        try
        {
            // A change without a preview has nothing to change.
            await Send(new CharacterVoicePreviewRequestEvent(High, "Reptilian", true, false));
            Assert.That(await IsOn(ServerSession!), Is.False);
            Assert.That(ended, Is.Empty);

            await Send(new CharacterVoicePreviewRequestEvent(Low, "Reptilian", true, true));
            Assert.That(started, Is.EqualTo(new[] { CharacterVoiceSystem.PreviewDuration }));

            // A change is no second start.
            await Send(new CharacterVoicePreviewRequestEvent(High, "Reptilian", false, false));
            Assert.That(started, Has.Count.EqualTo(1));
            Assert.That(await Now(ServerSession!), Is.EqualTo(Changed(High) with { Preview = true }));

            // Pressing the button again gives no extra time.
            await Send(new CharacterVoicePreviewRequestEvent(High, "Reptilian", false, true));
            Assert.That(started, Has.Count.EqualTo(2));
            Assert.That(started[1], Is.LessThan(CharacterVoiceSystem.PreviewDuration));

            await Send(new CharacterVoicePreviewStopEvent());
            Assert.That(ended, Is.EqualTo(new[] { CharacterVoicePreviewEnd.Stopped }));

            await OverrideCVar(Side.Server, CharacterVoiceCVars.Enabled, false);
            await Task.Delay(1100);
            await Send(new CharacterVoicePreviewRequestEvent(Low, "Reptilian", true, true));
            Assert.That(ended, Is.EqualTo(new[] { CharacterVoicePreviewEnd.Stopped, CharacterVoicePreviewEnd.SwitchedOff }));
            Assert.That(started, Has.Count.EqualTo(2));
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                listener.Started -= started.Add;
                listener.Ended -= ended.Add;
            });
        }

        async Task Send(EntityEventArgs message)
        {
            await Client.WaitPost(() => listener.Send(message));
            await RunTicksSync(10);
        }
    }

    [Test]
    public async Task BadRequestsDoNoHarm()
    {
        var session = await AddLobbyPlayer();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Request(session, new VoiceProfile(float.NaN, 100f, float.NegativeInfinity, 9f, -9f, 9f, 9f)), Is.True);
            var voice = Voice.GetEffect(session.UserId).Character.Voice;
            Assert.That(voice, Is.EqualTo(voice.Clamped()));
            Assert.That(Characters.TryPreview(session, Low, "NoSuchSpecies", true), Is.True);

            // Five changes in a second, two of which are used up.
            Assert.That(Enumerable.Range(0, 10).Count(_ => Request(session, Low)), Is.EqualTo(3));
        });

        // An IPC would never be heard with the voice that was picked.
        await Change(() => Characters.TryPreview(session, Low, "IPC", true));
        var settings = await Now(session);
        Assert.That(settings.Effect, Is.Not.EqualTo(VoiceEffect.None));
        Assert.That(settings.Character, Is.EqualTo(default(CharacterVoiceSettings)));
    }

    [Test]
    public async Task ItIsNotRecorded()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"graveshift-voice-logs-{Guid.NewGuid()}");
        Directory.CreateDirectory(directory);
        try
        {
            var session = await AddLobbyPlayer();
            await Server.WaitPost(() => _logs.Open(directory, _log.GetSawmill("voice.logs")));
            await OverrideCVar(Side.Server, GoobCVars.VoiceLogEnabled, true);

            // Loud in the preview and silent otherwise. The other one is loud all the time, which has to be noticed.
            var loud = Loud();
            var other = await AddLobbyPlayer();
            await Speak(other, payload: loud);
            await Speak(session);
            await Start(session, Low);
            await Speak(session, payload: loud);
            await Speak(session, payload: loud);
            var preview = await Now(session);
            await Stop(session);

            // Said before the end, handled after it: in the lobby, and in the round.
            await Speak(session, preview, payload: loud);
            await Speak(session);
            await Server.WaitPost(() => Players.SetAttachedEntity(session, SpawnBody(Human, 0f), true));
            await RunTicksSync(5);
            await Speak(session, preview, payload: loud);
            await Speak(session);

            // Writes what is left.
            var round = 0;
            await Server.WaitPost(() =>
            {
                _logs.Shutdown();
                round = _ticker.RoundId;
            });
            Assert.That(await Levels(session), Is.Not.Empty.And.All.Zero);
            Assert.That(await Levels(other), Has.Some.GreaterThan(0));

            async Task<List<int>> Levels(ICommonSession speaker)
            {
                var track = await _logs.ReadTrack(round, speaker.UserId.UserId);
                Assert.That(track, Is.Not.Null);
                return track!.Value.Segments.SelectMany(segment => segment.Levels).Select(level => (int) level).ToList();
            }
        }
        finally
        {
            await Server.WaitPost(() => _logs.Shutdown());
            Directory.Delete(directory, true);
        }
    }

    private static byte[] Loud()
    {
        var samples = Enumerable.Range(0, VoiceCodec.FrameSamples).Select(i => (short) (20000 * Math.Sin(i * 0.1))).ToArray();
        var predictor = 0;
        var index = 40;
        var payload = new byte[VoiceCodec.FrameBytes];
        VoiceCodec.Encode(samples, ref predictor, ref index, payload);
        return payload;
    }

    private async Task<ICommonSession> AddLobbyPlayer()
    {
        var session = await Server.AddDummySession();
        await Server.WaitPost(() => Players.JoinGame(session));
        await RunTicksSync(5);
        return session;
    }

    private bool Request(ICommonSession session, VoiceProfile voice)
    {
        return Characters.TryPreview(session, voice, "Reptilian", true);
    }

    private Task Start(ICommonSession session, VoiceProfile voice)
    {
        return Change(() => Request(session, voice), "The preview was refused.");
    }

    private async Task Stop(ICommonSession session)
    {
        await Server.WaitPost(() => Characters.StopPreview(session));
        await RunTicksSync(5);
    }

    private async Task<bool> IsOn(ICommonSession session)
    {
        var on = false;
        await Server.WaitPost(() => on = Characters.IsPreviewing(session));
        return on;
    }
}
