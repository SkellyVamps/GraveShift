// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.UserInterface.Fragments;
using Content.Goobstation.Client._GraveShift.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Input;
using Content.Shared.Radio;
using Robust.Client.GameObjects;
using Robust.Client.Input;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// The data behind the voice panel: channels, icons, the PDA program and the second radio key.
/// </summary>
[TestOf(typeof(VoiceChannels))]
public sealed class VoiceChannelDataTest : GameTest
{
    private static readonly EntProtoId Program = "HeadsetChannelsCartridge";

    [SidedDependency(Side.Client)] private IInputManager _input = default!;
    [SidedDependency(Side.Client)] private ILocalizationManager _loc = default!;
    [SidedDependency(Side.Client)] private SpriteSystem _sprites = default!;

    [Test]
    public async Task VoiceOnlyChannelsAreComplete()
    {
        await Client.WaitAssertion(() =>
        {
            var channels = CProtoMan.EnumeratePrototypes<VoiceChannelPrototype>().ToList();
            Assert.That(channels, Is.Not.Empty);
            Assert.Multiple(() =>
            {
                foreach (var channel in channels)
                {
                    Assert.That(channel.ID, Does.StartWith("Voice"));
                    Assert.That(channel.ID, Has.Length.LessThanOrEqualTo(VoiceChannels.MaxIdLength));
                    Assert.That(CProtoMan.HasIndex<RadioChannelPrototype>(channel.ID), Is.False, $"{channel.ID} is a radio channel too.");
                    Assert.That(CProtoMan.HasIndex(channel.Parent), Is.True, $"{channel.ID} has no radio channel.");
                    Assert.That(_loc.HasString(channel.Name), Is.True, $"{channel.ID} has no name.");
                }
            });
        });
    }

    /// <summary>
    /// The voice-only channels the owner asked for, in the order they are listed.
    /// </summary>
    [TestCase("Common", "Common 1", "Common 2", "Common 3", "Common 4")]
    [TestCase("Command", "Command 1", "Command 2")]
    [TestCase("Security", "Security 1", "Security 2", "Brig", "Investigation")]
    [TestCase("Engineering", "Engineering 1", "Engineering 2", "Atmospherics")]
    [TestCase("Medical", "Medical 1", "Medical 2", "Chemistry", "Paramedics")]
    [TestCase("Science", "Science 1", "Science 2", "Robotics", "Anomalies", "Artifacts")]
    [TestCase("Supply", "Supply 1", "Supply 2", "Salvage")]
    [TestCase("Service", "Service 1", "Service 2", "Kitchen and Bar", "Botany")]
    public async Task ARadioChannelHasItsVoiceOnlyChannels(string radio, params string[] names)
    {
        await Client.WaitAssertion(() =>
        {
            var channels = new List<string>();
            VoiceChannels.AddWithVoiceOnly(CProtoMan, new ProtoId<RadioChannelPrototype>[] { radio }, channels);
            Assert.That(channels[0], Is.EqualTo(radio));
            Assert.That(channels.Skip(1).Select(id => VoiceChannels.GetInfo(CProtoMan, id).Name), Is.EqualTo(names));
        });
    }

    [Test]
    public async Task EveryChannelHasAnIcon()
    {
        await Client.WaitAssertion(() =>
        {
            var ids = CProtoMan.EnumeratePrototypes<RadioChannelPrototype>().Select(channel => channel.ID)
                .Concat(CProtoMan.EnumeratePrototypes<VoiceChannelPrototype>().Select(channel => channel.ID))
                .ToList();
            Assert.Multiple(() =>
            {
                foreach (var id in ids)
                {
                    var icon = VoiceChannels.GetInfo(CProtoMan, id).Icon;
                    Assert.That(icon, Is.Not.Null, id);
                    if (icon != null)
                        Assert.That(_sprites.Frame0(icon), Is.Not.Null, id);
                }

                foreach (var icon in CProtoMan.EnumeratePrototypes<VoiceRadioIconPrototype>())
                {
                    Assert.That(CProtoMan.HasIndex<RadioChannelPrototype>(icon.ID), Is.True, $"{icon.ID} is no radio channel.");
                }
            });
        });
    }

    /// <summary>
    /// Alt+M comes first, because that is the one the panel shows. The mouse button must not be a default of anything else,
    /// not even together with another key.
    /// </summary>
    [Test]
    public async Task TheSecondKeyIsKnownAndHasADefaultOfItsOwn()
    {
        await Client.WaitAssertion(() =>
        {
            var key = ContentKeyFunctions.VoicePushToTalkRadio2;
            Assert.That(_input.GetKeyBindings(key), Has.Count.EqualTo(2));
            var combination = _input.GetKeyBindings(key)[0];
            var binding = _input.GetKeyBindings(key)[1];
            var sharing = _input.AllBindings
                .Where(other => other.Function != key &&
                                new[] { other.BaseKey, other.Mod1, other.Mod2, other.Mod3 }.Contains(binding.BaseKey))
                .Select(other => other.Function.FunctionName);
            var sharingCombination = _input.AllBindings
                .Where(other => other.Function != key &&
                                other.BaseKey == combination.BaseKey &&
                                new[] { other.Mod1, other.Mod2, other.Mod3 }.Contains(combination.Mod1))
                .Select(other => other.Function.FunctionName);
            Assert.Multiple(() =>
            {
                Assert.That(combination.BaseKey, Is.EqualTo(Keyboard.Key.M));
                Assert.That(combination.Mod1, Is.EqualTo(Keyboard.Key.Alt));
                Assert.That(combination.Mod2, Is.EqualTo(Keyboard.Key.Unknown));
                Assert.That(sharingCombination, Is.Empty);
                Assert.That(_input.Contexts.GetContext("common").FunctionExists(key), Is.True);
                Assert.That(_input.IsKeyFunctionModified(key), Is.False);
                Assert.That(binding.BaseKey, Is.EqualTo(Keyboard.Key.MouseButton4));
                Assert.That(binding.Mod1, Is.EqualTo(Keyboard.Key.Unknown));
                Assert.That(sharing, Is.Empty);
                Assert.That(_loc.HasString("ui-options-function-voice-push-to-talk-radio2"), Is.True);
            });
        });
    }

    [Test]
    public async Task TheProgramShowsThePanel()
    {
        await Client.WaitAssertion(() =>
        {
            var program = CProtoMan.Index(Program);
            Assert.That(program.TryComp<UIFragmentComponent>(out var fragment, CEntMan.ComponentFactory), Is.True);
            Assert.That(fragment!.Ui, Is.TypeOf<HeadsetChannelsUi>());

            var ui = new HeadsetChannelsUi();
            ui.Setup(null!, null);
            Assert.That(ui.GetUIFragmentRoot().Children.OfType<VoiceChannelsControl>().Count(), Is.EqualTo(1));
        });
    }
}
