// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Common._GraveShift.VoiceChat;
using Content.Goobstation.Server.Changeling;
using Content.Goobstation.Shared.Changeling.Components;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Cloning;
using Content.Server.GameTicking.Rules.Components;
using Content.Server.Mind;
using Content.Server.Polymorph.Systems;
using Content.Server.Preferences.Managers;
using Content.Shared._Goobstation.Wizard.MagicMirror;
using Content.Shared.Antag;
using Content.Shared.Antag.Components;
using Content.Shared.Cloning;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Polymorph;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Station.Systems;
using Content.Shared.Trigger.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// The voice belongs to the body: who gets it when bodies are made, copied, changed and swapped.
/// </summary>
[TestOf(typeof(VoiceCharacterBodySystem))]
public sealed class CharacterVoiceBodyTest : CharacterVoiceGameTest
{
    [SidedDependency(Side.Server)] private StationSpawningSystem _spawning = default!;
    [SidedDependency(Side.Server)] private CloningSystem _cloning = default!;
    [SidedDependency(Side.Server)] private PolymorphSystem _polymorph = default!;
    [SidedDependency(Side.Server)] private ChangelingSystem _changeling = default!;
    [SidedDependency(Side.Server)] private MindSystem _minds = default!;
    [SidedDependency(Side.Server)] private DnaScrambleOnTriggerSystem _scramble = default!;
    [SidedDependency(Side.Server)] private IServerPreferencesManager _preferences = default!;

    // Only on the server thread.
    private static HumanoidCharacterProfile Deep => HumanoidCharacterProfile.DefaultWithSpecies("Reptilian").WithCharacterVoice(Low);

    [Test]
    public async Task ACharacterJoinsWithTheirVoice()
    {
        await Server.WaitAssertion(() =>
        {
            AssertVoice(Spawn(Deep), Low, true);
            AssertVoice(Spawn(Deep.WithSpeciesVoiceEffect(false)), Low, false);
            AssertVoice(Spawn(Deep.WithCharacterVoice(default)), default, true);

            // The real voice needs nothing on the body.
            AssertReal(Spawn(Deep.WithCharacterVoice(default).WithSpeciesVoiceEffect(false)));
        });
    }

    [Test]
    public async Task AnAntagonistWithTheirOwnCharacterHasItsVoice()
    {
        await Server.WaitAssertion(() =>
        {
            var user = ServerSession!.UserId;
            var before = _preferences.GetPreferences(user);
            var slot = before.SelectedCharacterIndex;
            var character = before.SelectedCharacter;
            try
            {
                _preferences.SetProfile(user, slot, Deep).Wait();
                AssertVoice(Select(ServerSession), Low, true);
                AssertReal(Select(null));
            }
            finally
            {
                _preferences.SetProfile(user, slot, character).Wait();
            }
        });

        EntityUid Select(Robust.Shared.Player.ICommonSession? session)
        {
            var rule = SEntMan.Spawn(null, new MapCoordinates(0f, 0f, Map));
            SEntMan.AddComponent<AntagLoadProfileRuleComponent>(rule);
            var antag = SEntMan.AddComponent<AntagSelectionComponent>(rule);
            var ev = new AntagSelectEntityEvent((rule, antag), SProtoMan.Index(AntagSelectionSystem.RestrictedAntag), new MapCoordinates(0f, 0f, Map), session);
            SEntMan.EventBus.RaiseLocalEvent(rule, ref ev, true);
            Assert.That(ev.Entity, Is.Not.Null);
            return ev.Entity!.Value;
        }
    }

    [Test]
    public async Task CopiesSoundLikeTheOriginal()
    {
        await Server.WaitAssertion(() =>
        {
            var original = Spawn(Deep);
            Assert.That(_cloning.TryCloning(original, new MapCoordinates(1f, 0f, Map), "CloningPod", out var clone), Is.True);
            AssertVoice(clone!.Value, Low, true);

            // The mind and its body part ways: the one who stays keeps the voice too.
            AssertVoice(original, Low, true);
        });
    }

    [Test]
    public async Task APolymorphKeepsTheVoiceWithTheLooks()
    {
        await Server.WaitAssertion(() =>
        {
            var original = Spawn(Deep);
            var human = _polymorph.PolymorphEntity(original, new PolymorphConfiguration
            {
                Entity = Human,
                Forced = true,
                TransferHumanoidAppearance = true,
            });
            AssertVoice(human!.Value, Low, true);
            Assert.That(_polymorph.Revert(human.Value), Is.EqualTo(original));
            AssertVoice(original, Low, true);

            // Someone else's body, or an animal's, has none.
            foreach (var form in new[] { Human, "MobMonkey", "MobCarp" })
            {
                var other = _polymorph.PolymorphEntity(original, new PolymorphConfiguration { Entity = form, Forced = true });
                AssertReal(other!.Value);
                Assert.That(_polymorph.Revert(other.Value), Is.EqualTo(original));
            }

            AssertVoice(original, Low, true);
        });
    }

    [Test]
    public async Task AChangelingSoundsLikeTheirVictim()
    {
        var (session, body) = await AddPlayer(0f);
        await Give(body, High);
        var forms = new List<TransformData>();
        await Server.WaitAssertion(() =>
        {
            _minds.TransferTo(_minds.CreateMind(session.UserId), body);
            var identity = SEntMan.EnsureComponent<ChangelingIdentityComponent>(body);
            Assert.That(_changeling.TryStealDNA(body, body, identity), Is.True);
            Assert.That(_changeling.TryStealDNA(body, Spawn(Deep), identity), Is.True);
            Assert.That(_changeling.TryStealDNA(body, Spawn(Deep.WithCharacterVoice(default).WithSpeciesVoiceEffect(false)), identity), Is.True);
            forms = identity.AbsorbedDNA.TakeLast(3).ToList();
        });

        await Take(forms[1]);
        await Server.WaitAssertion(() => AssertVoice(session.AttachedEntity!.Value, Low, true));
        await Take(forms[2]);
        await Server.WaitAssertion(() => AssertReal(session.AttachedEntity!.Value));
        await Take(forms[0]);
        await Server.WaitAssertion(() => AssertVoice(session.AttachedEntity!.Value, High, false));

        async Task Take(TransformData form)
        {
            await Server.WaitAssertion(() =>
            {
                var current = session.AttachedEntity!.Value;
                var identity = SEntMan.GetComponent<ChangelingIdentityComponent>(current);
                identity.SelectedForm = form;
                Assert.That(_changeling.TryTransform(current, identity), Is.True);
                Assert.That(session.AttachedEntity, Is.Not.EqualTo(current));
            });
            await RunTicksSync(5);
        }
    }

    [Test]
    public async Task SwappedMindsSwapVoices()
    {
        var (first, firstBody) = await AddPlayer(0f);
        var (second, secondBody) = await AddPlayer(1f);
        await Give(firstBody, Low);
        await Give(secondBody, High);
        await Server.WaitPost(() =>
        {
            var firstMind = _minds.CreateMind(first.UserId);
            var secondMind = _minds.CreateMind(second.UserId);
            _minds.TransferTo(firstMind, firstBody);
            _minds.TransferTo(secondMind, secondBody);

            // As the spell does it.
            _minds.TransferTo(firstMind, secondBody);
            _minds.TransferTo(secondMind, firstBody);
        });

        Assert.That(await Now(first), Is.EqualTo(Changed(High)));
        Assert.That(await Now(second), Is.EqualTo(Changed(Low)));
    }

    [Test]
    public async Task TheWizardsMirrorLeavesTheVoice()
    {
        var (session, body) = await AddPlayer(0f, prototype: Lizard);
        await Give(body, Low, true);
        await Server.WaitAssertion(() =>
        {
            _minds.TransferTo(_minds.CreateMind(session.UserId), body);
            Look("Reptilian");
            Assert.That(session.AttachedEntity, Is.EqualTo(body));
            AssertVoice(body, Low, true);

            Look("Moth");
            Assert.That(session.AttachedEntity, Is.Not.EqualTo(body));
            AssertVoice(session.AttachedEntity!.Value, Low, true);
        });

        // The touch is that of the new species.
        Assert.That(await Now(session), Is.EqualTo(Changed(Low, VoiceSpeciesColour.Flutter)));

        void Look(string species)
        {
            var mirror = SEntMan.Spawn(null, new MapCoordinates(0f, 0f, Map));
            var component = SEntMan.AddComponent<WizardMirrorComponent>(mirror);
            component.Target = session.AttachedEntity;
            component.AllowedSpecies = new HashSet<ProtoId<SpeciesPrototype>> { species };
            // The profile's own voice is that of whatever the wizard has in the lobby, and does not count.
            SEntMan.EventBus.RaiseLocalEvent(mirror, new WizardMirrorMessage(HumanoidCharacterProfile.DefaultWithSpecies(species).WithCharacterVoice(High))
            {
                UiKey = WizardMirrorUiKey.Key,
                Actor = session.AttachedEntity!.Value,
                Entity = SEntMan.GetNetEntity(mirror),
            });
        }
    }

    [Test]
    public async Task ScrambledDnaLeavesTheVoice()
    {
        await Server.WaitAssertion(() =>
        {
            var body = Spawn(Deep);
            _scramble.Scramble(body);
            AssertVoice(body, Low, true);
        });
    }

    private EntityUid Spawn(HumanoidCharacterProfile profile)
    {
        var map = SEntMan.System<SharedMapSystem>().GetMap(Map);
        return _spawning.SpawnPlayerMob(new EntityCoordinates(map, 0f, 0f), null, profile, null);
    }

    private void AssertVoice(EntityUid uid, VoiceProfile voice, bool speciesEffect)
    {
        Assert.That(SEntMan.TryGetComponent<VoiceCharacterComponent>(uid, out var character), Is.True, SEntMan.ToPrettyString(uid).ToString());
        Assert.That((character!.Voice, character.SpeciesEffect), Is.EqualTo((voice, speciesEffect)));
    }

    private void AssertReal(EntityUid uid)
    {
        Assert.That(SEntMan.HasComponent<VoiceCharacterComponent>(uid), Is.False, SEntMan.ToPrettyString(uid).ToString());
    }
}
