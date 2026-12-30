// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.WebSockets;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Threading;
using Content.Client._GraveShift.Lobby;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Goobstation.Common._GraveShift.VoiceChat;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Preferences.Managers;
using Content.Shared.Preferences;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// Choosing the voice of a character in the lobby, and listening to it through the real connections.
/// </summary>
[TestOf(typeof(CharacterVoiceControl))]
public sealed class CharacterVoiceEditorTest : VoiceSoundGameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        DummyTicker = false,
        InLobby = true,
        Destructive = true,
    };

    [SidedDependency(Side.Client)] private IClientPreferencesManager _preferences = default!;
    [SidedDependency(Side.Client)] private ILocalizationManager _loc = default!;
    [SidedDependency(Side.Client)] private IStateManager _states = default!;
    [SidedDependency(Side.Client)] private IUserInterfaceManager _ui = default!;
    [SidedDependency(Side.Client)] private CharacterVoicePreviewSystem _preview = default!;
    [SidedDependency(Side.Client)] private CharacterVoicePreviewListenerSystem _clientListener = default!;
    [SidedDependency(Side.Server)] private CharacterVoicePreviewListenerSystem _serverListener = default!;
    [SidedDependency(Side.Server)] private IServerPreferencesManager _serverPreferences = default!;

    private readonly List<CharacterVoicePreviewRequestEvent> _requests = new();
    private readonly List<CharacterVoicePreviewEnd> _ends = new();
    private int _stops;

    private CharacterSetupGui _setup = default!;
    private HumanoidProfileEditor _editor = default!;

    private CharacterVoiceControl Part => _editor.CharacterVoice;

    public override async Task DoSetup()
    {
        await base.DoSetup();
        await StartVoiceRadio();
        await RunTicksSync(10);
        await Server.WaitPost(() =>
        {
            _serverListener.Requested += _requests.Add;
            _serverListener.StopRequested += () => _stops++;
        });
        await Client.WaitPost(() => _clientListener.Ended += _ends.Add);
        await OpenEditor("Human");
    }

    #region Choosing

    [Test]
    public async Task AReadyMadeVoiceAndTheSliders()
    {
        await Client.WaitAssertion(() =>
        {
            var expected = CProtoMan.EnumeratePrototypes<VoicePresetPrototype>().OrderBy(preset => preset.Order).ToList();
            Assert.That(expected, Has.Count.EqualTo(13));
            Assert.That(Part.Choices.Select(choice => choice.Preset), Is.EqualTo(expected.Prepend(null)));
            Assert.That(Part.VisibleInTree, Is.True);
        });
        await AssertShown(null, "a new character");

        await Pick("Gravelly");
        var gravelly = Preset("Gravelly");
        await AssertVoice(gravelly);
        await AssertShown("Gravelly", "the ready-made voice");
        await Client.WaitAssertion(() =>
        {
            Assert.That(_editor.IsDirty, Is.True);
            Assert.That(Part.Pitch.Value, Is.EqualTo(gravelly.Pitch));
            Assert.That(Part.VoiceSize.Value, Is.EqualTo(-gravelly.Formant), "Large is on the right.");
            Assert.That(Part.PitchValue.Text, Is.EqualTo(_loc.GetString("character-voice-pitch-less", ("amount", "2.0"))));
            Assert.That(Part.SizeValue.Text, Is.EqualTo(_loc.GetString("character-voice-size-more", ("amount", "1.5"))));
            Assert.That(Part.PitchReset.Disabled, Is.True);
        });

        // Only the two numbers of the sliders change.
        await Client.WaitPost(() => Part.Pitch.Value = 1.5f);
        await AssertVoice(gravelly with { Pitch = 1.5f });
        await AssertShown("Custom", "a mix of one's own");
        await Client.WaitPost(() => Part.VoiceSize.Value = -2f);
        await AssertVoice(gravelly with { Pitch = 1.5f, Formant = 2f });
        await Client.WaitAssertion(() =>
        {
            Assert.That(Part.Custom.Text, Is.EqualTo(_loc.GetString("character-voice-custom-from", ("voice", _loc.GetString("voice-preset-gravelly")))));
            Assert.That(Part.SizeValue.Text, Is.EqualTo(_loc.GetString("character-voice-size-less", ("amount", "2.0"))));
        });

        await Press(Part.PitchReset);
        await AssertVoice(gravelly with { Formant = 2f });
        await Press(Part.SizeReset);
        await AssertVoice(gravelly);
        await AssertShown("Gravelly", "after the reset");

        // No further than allowed.
        await Client.WaitPost(() => Part.Pitch.Value = 100f);
        await AssertVoice(gravelly with { Pitch = VoiceProfile.MaxPitch });

        await Press(Part.Choices[0].Button);
        await AssertVoice(VoiceProfile.Neutral);
        await AssertShown(null, "the own voice again");
        await Client.WaitAssertion(() => Assert.That(_editor.IsDirty, Is.False, "It is the same as the saved character."));

        await Client.WaitPost(() => Part.Pitch.Value = 1f);
        await AssertShown("Custom", "a mix from the own voice");
        await Client.WaitAssertion(() => Assert.That(Part.Custom.Text, Is.EqualTo(_loc.GetString("character-voice-custom"))));
    }

    [Test]
    public async Task EveryReadyMadeVoiceIsFoundAgain()
    {
        foreach (var preset in CProtoMan.EnumeratePrototypes<VoicePresetPrototype>().ToList())
        {
            await Pick(preset.ID);
            await AssertShown(preset.ID, preset.ID);
            await AssertVoice(preset.Profile);

            var name = _loc.GetString(preset.Name);
            await Client.WaitAssertion(() =>
            {
                Part.Pitch.Value = 0.3f;
                Part.VoiceSize.Value = 0.4f;
                Assert.That(Part.Custom.Text, Is.EqualTo(_loc.GetString("character-voice-custom-from", ("voice", name))));
            });
        }

        // Numbers that no ready-made voice has, such as from a file.
        await Client.WaitAssertion(() =>
        {
            _editor.SetProfile(_editor.Profile!.WithCharacterVoice(new VoiceProfile(1f, 0f, nasality: 0.33f)), _editor.CharacterSlot);
            Assert.That(Part.Custom.Pressed, Is.True);
            Assert.That(Part.Custom.Text, Is.EqualTo(_loc.GetString("character-voice-custom")));
        });
        await Press(Part.PitchReset);
        await AssertVoice(new VoiceProfile(0f, 0f, nasality: 0.33f));
    }

    [Test]
    public async Task ItIsSavedForEachCharacter()
    {
        await OpenEditor("Reptilian");
        await Pick("Elderly");
        await Client.WaitPost(() => Part.Pitch.Value = 2f);
        await PressEffect(false);
        var voice = Preset("Elderly") with { Pitch = 2f };
        await AssertVoice(voice, false);
        await Press(EditorButton("SaveButton"));
        await RunTicksSync(10);
        await Client.WaitAssertion(() => Assert.That(_editor.IsDirty, Is.False));
        await AssertVoice(voice, false);
        await Server.WaitAssertion(() =>
        {
            var saved = _serverPreferences.GetPreferences(ServerSession!.UserId).SelectedCharacter as HumanoidCharacterProfile;
            Assert.That(saved!.CharacterVoice, Is.EqualTo(voice));
            Assert.That(saved.SpeciesVoiceEffect, Is.False);
        });

        // Another character has a voice of its own.
        var first = 0;
        var second = 0;
        await Client.WaitPost(() =>
        {
            first = _preferences.Preferences!.SelectedCharacterIndex;
            _preferences.CreateCharacter(HumanoidCharacterProfile.DefaultWithSpecies("Moth"));
            second = _preferences.Preferences.Characters.Keys.Single(slot => slot != first);
        });
        await RunTicksSync(10);
        await SelectSlot(second);
        await AssertVoice(VoiceProfile.Neutral, true);
        await AssertShown(null, "the other character");
        await SelectSlot(first);
        await AssertVoice(voice, false);
        await AssertShown("Custom", "the first character again");
        await Client.WaitAssertion(() => Assert.That(Part.Pitch.Value, Is.EqualTo(2f)));

        // The reset of the editor goes back to what was saved.
        await Pick("Deep");
        await PressEffect(true);
        await Press(EditorButton("ResetButton"));
        await AssertVoice(voice, false);
        await AssertShown("Custom", "after the editor's reset");

        // The random button keeps the voice.
        await Press(EditorButton("RandomizeUnlockedButton"));
        await AssertVoice(voice, false);
        await AssertShown("Custom", "a random character");
    }

    [Test]
    public async Task TheServerDecidesWhatIsOffered()
    {
        await Pick("Gravelly");
        await OverrideCVar(Side.Server, CharacterVoiceCVars.MaxPitch, 1f);
        await OverrideCVar(Side.Server, CharacterVoiceCVars.MaxFormant, 0f);
        await RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Part.Pitch.MinValue, Is.EqualTo(-1f));
            Assert.That(Part.Pitch.MaxValue, Is.EqualTo(1f));
            Assert.That(Part.VoiceSize.Parent!.Visible, Is.False, "A slider that cannot move.");
        });
        await AssertShown("Gravelly", "within the new limits");
        await Pick("Squeaky");
        await AssertVoice(Preset("Squeaky") with { Pitch = 1f, Formant = 0f });
        await AssertShown("Squeaky", "as far as allowed");

        foreach (var setting in new[] { CharacterVoiceCVars.Enabled, GoobCVars.VoiceChatEnabled })
        {
            await OverrideCVar(Side.Server, setting, false);
            await RunTicksSync(10);
            await Client.WaitAssertion(() => Assert.That(Part.Visible, Is.False, setting.Name));
            await AssertVoice(Preset("Squeaky") with { Pitch = 1f, Formant = 0f });
            await OverrideCVar(Side.Server, setting, true);
            await RunTicksSync(10);
            await Client.WaitAssertion(() => Assert.That(Part.Visible, Is.True, setting.Name));
        }
    }

    [Test]
    public async Task TheSpecies()
    {
        await Client.WaitAssertion(() =>
        {
            Assert.That(Part.SpeciesEffect.Visible, Is.False);
            Assert.That(Part.SpeciesNote.Text, Is.EqualTo(_loc.GetString("character-voice-species-none")));
            Assert.That(Part.BuiltInNote.Visible, Is.False);
        });

        // Every touch has a text.
        foreach (var colour in Enum.GetValues<VoiceSpeciesColour>())
        {
            Assert.That(_loc.TryGetString($"character-voice-species-{colour.ToString().ToLowerInvariant()}", out _), Is.True, colour.ToString());
        }

        await OpenEditor("Reptilian");
        await Client.WaitAssertion(() =>
        {
            Assert.That(Part.SpeciesEffect.Visible, Is.True);
            Assert.That(Part.SpeciesNote.Text, Is.EqualTo(_loc.GetString("character-voice-species-hiss")));
            Assert.That(Part.SpeciesEffect.SelectedId, Is.EqualTo(1));
        });
        await PressEffect(false);
        await AssertVoice(VoiceProfile.Neutral, false);
        await Client.WaitAssertion(() => Assert.That(_editor.IsDirty, Is.True));

        // An IPC keeps the voice it is built with, and what was picked for another species.
        await Pick("Deep");
        await PickSpecies("IPC");
        await AssertVoice(Preset("Deep"), false);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Part.BuiltInNote.Visible, Is.True);
            Assert.That(Part.BuiltInNote.Text, Does.Contain(_loc.GetString("voice-disguise-voice-robot")));
            Assert.That(Part.SpeciesEffect.VisibleInTree, Is.False);
            Assert.That(Part.SpeciesNote.VisibleInTree, Is.False, "It has no other touch to speak of.");
            Assert.That(Part.Choices.Select(choice => choice.Button.Disabled), Is.All.True);
            Assert.That(Part.Pitch.Disabled && Part.VoiceSize.Disabled && Part.PitchReset.Disabled && Part.SizeReset.Disabled, Is.True);
        });

        await PickSpecies("Moth");
        await Client.WaitAssertion(() =>
        {
            Assert.That(Part.Choices.Select(choice => choice.Button.Disabled), Is.All.False);
            Assert.That(Part.Pitch.Disabled, Is.False);
            Assert.That(Part.SpeciesNote.Text, Is.EqualTo(_loc.GetString("character-voice-species-flutter")));
        });
    }

    [Test]
    public async Task ItFitsIntoTheEditor()
    {
        foreach (var species in new[] { "Human", "Reptilian", "IPC" })
        {
            await OpenEditor(species);
            await Pick("Gravelly");
            await Client.WaitPost(() => Part.Pitch.Value = -3.9f);
            await RunTicksSync(5);
            await Client.WaitAssertion(() =>
            {
                TestContext.Out.WriteLine($"{species}: {Part.Size}");
                Assert.That(Part.Width, Is.GreaterThan(300f));
                var right = Part.GlobalPosition.X + Part.Width + 0.5f;
                foreach (var control in Descendants(Part).Where(control => control.VisibleInTree))
                {
                    Assert.That(control.GlobalPosition.X + control.Width, Is.LessThanOrEqualTo(right), $"{species}: {control} sticks out.");
                    if (control is Label or Button)
                        Assert.That(control.Width + 0.5f, Is.GreaterThanOrEqualTo(control.DesiredSize.X - control.Margin.SumHorizontal), $"{species}: {control} is cut off.");
                }
            });
        }
    }

    [Test]
    public async Task ASliderStaysUnderTheMouse()
    {
        // The voices take another number of rows at each width.
        var rows = new HashSet<float>();
        for (var width = 500f; width <= 1200f; width += 50f)
        {
            await Pick("Gravelly");
            await Client.WaitPost(() => Part.SetWidth = width);
            await RunTicksSync(3);
            var before = Vector2.Zero;
            var length = 0f;
            await Client.WaitPost(() =>
            {
                rows.Add(Part.Voices.Height);
                before = Part.Pitch.Position + Part.Pitch.Parent!.Position;
                length = Part.Pitch.Width;
                Part.Pitch.Value = -3.9f;
            });
            await RunTicksSync(3);
            await Client.WaitAssertion(() =>
            {
                Assert.That(Part.Pitch.Position + Part.Pitch.Parent!.Position, Is.EqualTo(before), $"It moved away at a width of {width}.");
                Assert.That(Part.Pitch.Width, Is.EqualTo(length), $"Its length changed at a width of {width}.");
            });
        }

        Assert.That(rows, Has.Count.GreaterThan(1));
    }

    #endregion

    #region Listening

    [Test]
    public async Task ListeningThroughThePage()
    {
        await OpenEditor("Reptilian");
        await RunFor(200);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Part.Listen.Disabled, Is.True, "Without a microphone there is nothing to listen to.");
            Assert.That(Part.OpenPage.Visible, Is.True);
            Assert.That(Part.OpenPage.Disabled, Is.False, "The editor has to ask for the address of the page.");
            Assert.That(Part.Status.Text, Is.EqualTo(_loc.GetString("character-voice-status-page")));
        });

        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        using var page = await ConnectPage(limit.Token);
        var states = new PageStates(page, limit.Token);
        await RunFor(200);
        Assert.That(states.MicrophoneOpen, Is.False);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Part.OpenPage.Visible, Is.False);
            Assert.That(Part.Status.Text, Is.EqualTo(_loc.GetString("character-voice-status-ready")));
        });

        // The microphone opens although no key is held.
        await StartListening();
        await RunFor(200);
        Assert.That(states.MicrophoneOpen, Is.True, "The page was not told to open the microphone.");
        Assert.That(states.KeyHeld, Is.False);
        Assert.That(_requests.Select(request => request.Start), Is.EqualTo(new[] { true }));

        // A slider that moves all the time, and a voice picked at the end.
        var moving = Stopwatch.StartNew();
        for (var i = 0; i < 60; i++)
        {
            var pitch = i / 20f;
            await Client.WaitPost(() => Part.Pitch.Value = pitch);
            await RunFor(20);
        }

        await Pick("Deep");
        await RunFor(1500);
        Assert.That(_requests.Skip(1).Select(request => request.Start), Is.Not.Empty.And.All.False);
        Assert.That(_requests, Has.Count.LessThan(moving.Elapsed / CharacterVoicePreviewSystem.SendInterval + 2), "More than one for each interval.");
        Assert.That(CharacterVoicePreviewSystem.SendInterval * 5, Is.GreaterThan(TimeSpan.FromSeconds(1)), "The server takes five in a second.");
        Assert.That(_requests[^1].Voice, Is.EqualTo(Preset("Deep")));
        Assert.That((await Now(ServerSession!)).Character, Is.EqualTo(new CharacterVoiceSettings(Preset("Deep"), VoiceSpeciesColour.Hiss)));

        await PressEffect(false);
        await RunFor(500);
        Assert.That((await Now(ServerSession!)).Character, Is.EqualTo(new CharacterVoiceSettings(Preset("Deep"))));

        // Heard, but not as it is.
        var spoken = Encode(MakeVoice(FrameCount));
        var heard = await TalkIntoPreview(page, spoken, limit.Token);
        Assert.That(heard, Has.Count.GreaterThan(FrameCount - 5));
        Assert.That(heard.Any(frame => spoken.Any(own => own.AsSpan().SequenceEqual(frame.Payload))), Is.False);

        await Press(Part.Listen);
        await RunFor(200);
        await AssertOver(CharacterVoicePreviewEnd.Stopped, "the button");
        Assert.That(_stops, Is.EqualTo(1));
        Assert.That(states.MicrophoneOpen, Is.False, "The microphone stayed open.");

        // What the page still sends because it has not heard of the end is for nobody. The test client hears itself in the lobby.
        Assert.That(await TalkIntoPreview(page, spoken.Take(10).ToList(), limit.Token), Is.Empty, "An open microphone was heard by the lobby.");
        Assert.That(await Talk(page, spoken.Take(10).ToList(), limit.Token), Is.Not.Empty);

        await page.CloseAsync(WebSocketCloseStatus.NormalClosure, null, limit.Token);
        await RunTicksSync(5);
    }

    [Test]
    public async Task ASilentMicrophoneIsNoticed()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        using var page = await ConnectPage(limit.Token);
        await StartListening();
        var time = Stopwatch.StartNew();

        // The page sends it all the same: a headset with a switch of its own, or the wrong device.
        var silence = Encode(new short[VoiceCodec.FrameSamples * 175]);
        Assert.That(await TalkIntoPreview(page, silence, limit.Token), Is.Not.Empty);
        await AssertStatus("character-voice-status-silent", "silence");

        // Someone who was heard may pause for a while.
        await TalkIntoPreview(page, Encode(MakeVoice(FrameCount)), limit.Token);
        await AssertStatus("character-voice-status-listening", "someone speaks");
        await RunFor(4000);
        await AssertStatus("character-voice-status-listening", "a pause");

        await page.CloseAsync(WebSocketCloseStatus.NormalClosure, null, limit.Token);
        await RunTicksSync(5);

        async Task AssertStatus(string text, string when)
        {
            await Client.WaitAssertion(() => Assert.That(Part.Status.Text, Is.EqualTo(_loc.GetString(text)), $"{when}, after {time.Elapsed}"));
        }
    }

    [Test]
    [Description("What is said during a slow frame is over again when the next one comes. It counts all the same.")]
    public async Task AWordInASlowFrameIsNoticed()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        using var page = await ConnectPage(limit.Token);
        await StartListening();
        await RunFor(3500);
        await AssertStatus("character-voice-status-silent");

        // Silence comes in the same tick, right behind the word.
        await Server.WaitPost(() =>
        {
            var net = Server.ResolveDependency<IServerNetManager>();
            foreach (var level in new[] { 0.5f, 0f })
            {
                net.ServerSendMessage(new MsgVoiceSelf { Speaker = 1, Levels = new VoiceLevels { Overall = level } }, ServerSession!.Channel);
            }
        });
        await RunTicksSync(5);
        await AssertStatus("character-voice-status-listening");

        await page.CloseAsync(WebSocketCloseStatus.NormalClosure, null, limit.Token);
        await RunTicksSync(5);

        async Task AssertStatus(string text)
        {
            await Client.WaitAssertion(() => Assert.That(Part.Status.Text, Is.EqualTo(_loc.GetString(text))));
        }
    }

    [Test]
    public async Task ItStopsInEveryWay()
    {
        await OpenEditor("Reptilian");
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        using var page = await ConnectPage(limit.Token);
        var states = new PageStates(page, limit.Token);

        // A muted microphone stays muted, and the player is told.
        await Client.WaitPost(() => ClientVoice.SetMicMuted(true));
        await StartListening();
        await RunFor(200);
        Assert.That(states.Muted, Is.True);
        await Client.WaitAssertion(() => Assert.That(Part.Status.Text, Is.EqualTo(_loc.GetString("character-voice-status-muted"))));
        await Client.WaitPost(() => ClientVoice.SetMicMuted(false));

        // Saving is no reason to stop.
        await Pick("Deep");
        await Press(EditorButton("SaveButton"));
        await RunFor(200);
        await Client.WaitAssertion(() => Assert.That(_preview.State, Is.EqualTo(CharacterVoicePreviewState.Listening)));

        await Client.WaitPost(() => _editor.CharacterVoice.Parent!.Parent!.Visible = false);
        await AssertOver(CharacterVoicePreviewEnd.Stopped, "another tab");
        await Client.WaitPost(() => _editor.CharacterVoice.Parent!.Parent!.Visible = true);

        await StartListening();
        await Press(_setup.CloseButton);
        await AssertOver(CharacterVoicePreviewEnd.Stopped, "closing the editor");
        await OpenEditor(null);

        await StartListening();
        var first = 0;
        await Client.WaitPost(() =>
        {
            first = _preferences.Preferences!.SelectedCharacterIndex;
            _preferences.CreateCharacter(HumanoidCharacterProfile.DefaultWithSpecies("Moth"));
        });
        await RunTicksSync(10);
        await SelectSlot(_preferences.Preferences!.Characters.Keys.Single(slot => slot != first));
        await AssertOver(CharacterVoicePreviewEnd.Stopped, "another character");

        await StartListening();
        await RunSeconds(31);
        await AssertOver(CharacterVoicePreviewEnd.TimeUp, "the time");
        await Client.WaitAssertion(() => Assert.That(Part.Status.Text, Is.EqualTo(_loc.GetString("character-voice-status-time-up"))));

        await StartListening();
        await OverrideCVar(Side.Server, CharacterVoiceCVars.Enabled, false);
        await AssertOver(CharacterVoicePreviewEnd.SwitchedOff, "the switch of the server");
        await OverrideCVar(Side.Server, CharacterVoiceCVars.Enabled, true);
        await RunTicksSync(10);

        // A body of their own.
        await StartListening();
        await EmbodyClient(0f);
        await AssertOver(CharacterVoicePreviewEnd.LeftLobby, "joining the round");
        await Client.WaitAssertion(() =>
        {
            Assert.That(Part.Listen.Disabled, Is.True);
            Assert.That(Part.Status.Text, Is.EqualTo(_loc.GetString("character-voice-status-lobby")));
        });
        await Server.WaitPost(() => Players.SetAttachedEntity(ServerSession!, null, true));
        await RunTicksSync(10);
        Assert.That(states.MicrophoneOpen, Is.False);

        await StartListening();
        await page.CloseAsync(WebSocketCloseStatus.NormalClosure, null, limit.Token);
        await AssertOver(CharacterVoicePreviewEnd.Stopped, "closing the page");
    }

    [Test]
    public async Task AQuickStopAndStart()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var page = await ConnectPage(limit.Token);

        // Stopped before the server has answered.
        await RunFor(400);
        await Client.WaitAssertion(() =>
        {
            _preview.Start(new CharacterVoicePreview(Low, "Human", false));
            Assert.That(_preview.State, Is.EqualTo(CharacterVoicePreviewState.Starting));
            _preview.Stop();
            Assert.That(_preview.State, Is.EqualTo(CharacterVoicePreviewState.Stopping));
        });
        await AssertOver(CharacterVoicePreviewEnd.Stopped, "at once");

        // As fast as someone can click, the server refuses none.
        for (var i = 0; i < 6; i++)
        {
            await StartListening();
            await Press(Part.Listen);
            await AssertOver(CharacterVoicePreviewEnd.Stopped, $"round {i}");
        }

        await page.CloseAsync(WebSocketCloseStatus.NormalClosure, null, limit.Token);
        await RunTicksSync(5);
    }

    #endregion

    /// <summary>
    /// Opens the editor as the button in the lobby does, for the saved character or a new one of this species.
    /// </summary>
    private async Task OpenEditor(string? species)
    {
        await Client.WaitPost(() =>
        {
            if (species != null)
                _preferences.UpdateCharacter(HumanoidCharacterProfile.DefaultWithSpecies(species), _preferences.Preferences!.SelectedCharacterIndex);

            ((LobbyState) _states.CurrentState).SwitchState(LobbyGui.LobbyGuiState.CharacterSetup);
            _setup = _ui.GetUIController<LobbyUIController>().ReloadCharacterSetup();
            _editor = Descendants(_setup).OfType<HumanoidProfileEditor>().Single();
        });
        await RunTicksSync(10);
    }

    private async Task SelectSlot(int slot)
    {
        await Client.WaitPost(() =>
        {
            _preferences.SelectCharacter(slot);
            _ui.GetUIController<LobbyUIController>().ReloadCharacterSetup();
        });
        await RunTicksSync(10);
    }

    private Button EditorButton(string name)
    {
        return Descendants(_editor).OfType<Button>().Single(button => button.Name == name);
    }

    private VoiceProfile Preset(string id)
    {
        return CProtoMan.Index<VoicePresetPrototype>(id).Profile;
    }

    private Task Pick(string preset)
    {
        return Press(Part.Choices.Single(choice => choice.Preset?.ID == preset).Button);
    }

    private Task PressEffect(bool on)
    {
        return Press(Part.SpeciesEffect.GetChild(on ? 0 : 1));
    }

    private async Task PickSpecies(string species)
    {
        await Client.WaitPost(() => _editor.SetProfile(_editor.Profile!.WithSpecies(species), _editor.CharacterSlot));
        await RunTicksSync(5);
    }

    private async Task AssertVoice(VoiceProfile voice, bool? effect = null)
    {
        await Client.WaitAssertion(() =>
        {
            Assert.That(_editor.Profile!.CharacterVoice, Is.EqualTo(voice));
            if (effect != null)
                Assert.That(_editor.Profile.SpeciesVoiceEffect, Is.EqualTo(effect));
        });
    }

    /// <summary>
    /// Exactly one voice is marked: a ready-made one, null for the player's own, or "Custom".
    /// </summary>
    private async Task AssertShown(string? preset, string when)
    {
        await Client.WaitAssertion(() =>
        {
            var marked = Part.Choices.Where(choice => choice.Button.Pressed).Select(choice => choice.Preset?.ID).ToList();
            Assert.That(Part.Custom.Visible, Is.True, when);
            Assert.That(Part.Custom.Pressed, Is.EqualTo(preset == "Custom"), when);
            // Nobody can change the voice of an IPC. The random button may pick one.
            var builtIn = CProtoMan.Index(CProtoMan.Index(_editor.Profile!.Species).Prototype).HasComp<VoiceChatEffectComponent>(Client.EntMan.ComponentFactory);
            Assert.That(Part.Custom.Disabled, Is.EqualTo(preset != "Custom" || builtIn), when);
            Assert.That(marked, Is.EqualTo(preset == "Custom" ? [] : new[] { preset }), when);
        });
    }

    private async Task StartListening()
    {
        await RunFor(100);
        await Client.WaitAssertion(() => Assert.That(Part.Listen.Disabled, Is.False));
        await Press(Part.Listen);
        await RunFor(500);
        await Client.WaitAssertion(() =>
        {
            Assert.That(_preview.State, Is.EqualTo(CharacterVoicePreviewState.Listening));
            Assert.That(_preview.TimeLeft, Is.InRange(TimeSpan.FromSeconds(25), TimeSpan.FromSeconds(30)));
            var seconds = (int) Math.Ceiling(_preview.TimeLeft.TotalSeconds);
            Assert.That(Part.Listen.Text, Does.Contain(seconds.ToString()).Or.Contain((seconds + 1).ToString()));
        });
        await Server.WaitAssertion(() => Assert.That(Characters.IsPreviewing(ServerSession!), Is.True));
        _ends.Clear();
    }

    private async Task AssertOver(CharacterVoicePreviewEnd reason, string how)
    {
        await RunFor(300);
        await Server.WaitAssertion(() => Assert.That(Characters.IsPreviewing(ServerSession!), Is.False, how));
        await Client.WaitAssertion(() =>
        {
            Assert.That(_preview.State, Is.EqualTo(CharacterVoicePreviewState.Off), how);
            Assert.That(_ends, Is.EqualTo(new[] { reason }), how);
        });
        _ends.Clear();
    }

    private Task<List<MsgVoiceFrame>> TalkIntoPreview(ClientWebSocket page, List<byte[]> payloads, CancellationToken cancel)
    {
        return Talk(page, payloads, cancel, VoiceCodec.FlagPreview);
    }

    /// <summary>
    /// Lets the game run in real time, on which the requests depend.
    /// </summary>
    private async Task RunFor(int milliseconds)
    {
        var end = DateTime.UtcNow + TimeSpan.FromMilliseconds(milliseconds);
        do
        {
            await Task.Delay(10);
            await RunTicksSync(1);
        } while (DateTime.UtcNow < end);

        await RunTicksSync(5);
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        return control.Children.SelectMany(child => Descendants(child).Prepend(child));
    }

    /// <summary>
    /// What the server tells the page.
    /// </summary>
    private sealed class PageStates
    {
        private volatile string _last = "{}";

        public PageStates(ClientWebSocket page, CancellationToken cancel)
        {
            _ = Task.Run(() => Read(page, cancel), cancel);
        }

        public bool MicrophoneOpen => Is("preview");
        public bool KeyHeld => Is("pushToTalk");
        public bool Muted => Is("selfMuted");

        private bool Is(string name)
        {
            using var state = JsonDocument.Parse(_last);
            return state.RootElement.TryGetProperty(name, out var value) && value.GetBoolean();
        }

        private async Task Read(ClientWebSocket page, CancellationToken cancel)
        {
            var buffer = new byte[4096];
            while (page.State == WebSocketState.Open)
            {
                var result = await page.ReceiveAsync(buffer, cancel);
                if (result.MessageType != WebSocketMessageType.Text)
                    return;

                var text = Encoding.UTF8.GetString(buffer, 0, result.Count);
                if (text.Contains("\"state\""))
                    _last = text;
            }
        }
    }
}
