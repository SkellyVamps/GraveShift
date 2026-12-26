// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using Content.Goobstation.Server.Changeling;
using Content.Goobstation.Shared.Changeling.Components;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._GraveShift.VoiceChat;
using Content.Server.Mind;
using Content.Shared.Humanoid;
using Content.Shared.Speech.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.Speech;

/// <summary>
/// A disguised changeling screams like the victim.
/// </summary>
[TestOf(typeof(ChangelingSystem))]
public sealed class EmoteVoiceChangelingTest : CharacterVoiceGameTest
{
    [SidedDependency(Side.Server)] private ChangelingSystem _changeling = default!;
    [SidedDependency(Side.Server)] private MindSystem _minds = default!;
    [SidedDependency(Side.Server)] private SharedHumanoidAppearanceSystem _humanoids = default!;

    [Test]
    public async Task AChangelingHasTheVoiceOfTheirVictim()
    {
        var (session, body) = await AddPlayer(0f, prototype: Lizard);
        await Server.WaitAssertion(() =>
        {
            _minds.TransferTo(_minds.CreateMind(session.UserId), body);
            var victim = SpawnBody(Human, 1f);
            _humanoids.SetSex(victim, Sex.Male);
            _humanoids.SetEmoteVoice(victim, "FemaleHuman");

            var identity = SEntMan.EnsureComponent<ChangelingIdentityComponent>(body);
            Assert.That(_changeling.TryStealDNA(body, victim, identity), Is.True);
            identity.SelectedForm = identity.AbsorbedDNA.Last();
            Assert.That(_changeling.TryTransform(body, identity), Is.True);

            var disguised = session.AttachedEntity!.Value;
            Assert.That(disguised, Is.Not.EqualTo(body));
            Assert.That(SComp<HumanoidAppearanceComponent>(disguised).Sex, Is.EqualTo(Sex.Male));
            Assert.That(SComp<VocalComponent>(disguised).EmoteSounds?.Id, Is.EqualTo("FemaleHuman"));
        });
    }
}
