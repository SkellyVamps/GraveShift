// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using Content.Goobstation.Server._GraveShift.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Radio.EntitySystems;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Radio.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// Who has a voice disguiser, and which settings the server takes.
/// </summary>
[TestOf(typeof(VoiceDisguiseSystem))]
public sealed class VoiceDisguiseSourceTest : VoiceDisguiseGameTest
{
    [SidedDependency(Side.Server)] private HeadsetSystem _headsets = default!;
    [SidedDependency(Side.Server)] private MobStateSystem _mobStates = default!;
    [SidedDependency(Side.Server)] private SharedContainerSystem _containers = default!;
    [SidedDependency(Side.Server)] private SharedIdCardSystem _idCards = default!;

    [TestCase("Syndicate", true)]
    [TestCase("Gang", true)]
    [TestCase("CosmicRadio", true)]
    [TestCase("Xenoborg", true)]
    [TestCase("Mothership", true)]
    [TestCase("Common", false)]
    [TestCase("Freelance", false)]
    [TestCase("Security", false)]
    public async Task ABuiltInRadioCountsByItsChannels(string channel, bool expected)
    {
        var (_, body) = await AddPlayer(0f);
        await Server.WaitPost(() =>
        {
            var transmitter = SEntMan.EnsureComponent<IntrinsicRadioTransmitterComponent>(body);
            transmitter.Channels.Clear();
            transmitter.Channels.Add(channel);
        });
        Assert.That(await HasDisguiser(body), Is.EqualTo(expected));
    }

    [TestCase(Syndicate, true)]
    [TestCase("ClothingHeadsetFreelance", false)]
    [TestCase(Security, false)]
    [TestCase(Headset, false)]
    public async Task AHeadsetCountsByItsChannels(string headset, bool expected)
    {
        var (_, body) = await AddWearer(0f, headset);
        Assert.That(await HasDisguiser(body), Is.EqualTo(expected));
    }

    [TestCase("EncryptionKeySyndie")]
    [TestCase("EncryptionKeyGang")]
    [TestCase("EncryptionKeyFuture")]
    public async Task AKeyInAnOrdinaryHeadsetCounts(string key)
    {
        var (_, body) = await AddPlayer(0f);
        var headset = await Wear(body, Headset);
        Assert.That(await HasDisguiser(body), Is.False);

        await InsertKey(headset, key);
        Assert.That(await HasDisguiser(body), Is.True);
    }

    [Test]
    public async Task LosingTheSourceStopsVoiceAndNameAtOnce()
    {
        var (session, body) = await AddDisguiser(0f, Headset);
        var headset = await Wear(body, Headset);
        await InsertKey(headset, "EncryptionKeySyndie");
        Assert.That(await HasDisguiser(body), Is.True);
        await SwitchOn(session);
        await AssertDisguised(body, true, "switched on");

        await Server.WaitPost(() => _headsets.SetEnabled(headset, false));
        await AssertDisguised(body, false, "headset off");
        await Server.WaitPost(() => _headsets.SetEnabled(headset, true));
        await AssertDisguised(body, true, "headset on again");

        await Server.WaitPost(() => _containers.EmptyContainer(SEntMan.GetComponent<EncryptionKeyHolderComponent>(headset).KeyContainer, true));
        await AssertDisguised(body, false, "key pulled");
        await InsertKey(headset, "EncryptionKeySyndie");
        await AssertDisguised(body, true, "key back");

        await Server.WaitAssertion(() => Assert.That(Inventory.TryUnequip(body, "ears", silent: true, force: true), Is.True));
        await AssertDisguised(body, false, "headset taken off");
        await Server.WaitAssertion(() => Assert.That(Inventory.TryEquip(body, headset, "ears", silent: true, force: true), Is.True));
        await AssertDisguised(body, true, "headset back on");
    }

    [Test]
    public async Task RadioAndImplantShareOneSetting()
    {
        var (session, body) = await AddDisguiser(0f);
        var implant = await AddImplant(body);
        await SwitchOn(session);
        await Change(() => Disguise.TrySetVoice(session, VoiceEffect.High));

        await TakeOff(body);
        await AssertDisguised(body, true, "only the implant is left", VoiceEffect.High);

        await Wear(body, Syndicate);
        await Server.WaitPost(() => Implants.ForceRemove(body, implant));
        await AssertDisguised(body, true, "only the radio is left", VoiceEffect.High);

        await TakeOff(body);
        await AssertDisguised(body, false, "nothing is left", VoiceEffect.High);

        await AddImplant(body);
        await AssertDisguised(body, true, "a new implant", VoiceEffect.High);
    }

    [Test]
    public async Task VoicesFollowTheSource()
    {
        var (session, body) = await AddPlayer(0f);
        await Server.WaitPost(() => Metadata.SetEntityName(body, RealName));

        // Nothing at all.
        await Refuse(() => Disguise.TrySetVoice(session, VoiceEffect.Robot), "Someone without a disguiser picked a voice.");
        await Refuse(() => Disguise.TrySwitch(session, true), "Someone without a disguiser switched it on.");

        // An old mask: it is on by itself, and has no voice until one is picked.
        await Server.WaitAssertion(() =>
        {
            var mask = SEntMan.SpawnAtPosition(Mask, SEntMan.GetComponent<TransformComponent>(body).Coordinates);
            Assert.That(Inventory.TryEquip(body, mask, "mask", silent: true, force: true), Is.True);
        });
        var unknown = Server.ResolveDependency<ILocalizationManager>().GetString("voice-mask-default-name-override");
        Assert.That(await Shown(body), Is.EqualTo((unknown, VoiceEffect.None)));
        await Change(() => Disguise.TrySetVoice(session, VoiceEffect.Radio));
        Assert.That(await Shown(body), Is.EqualTo((unknown, VoiceEffect.Radio)));
        await Refuse(() => Disguise.TrySwitch(session, true), "A mask is no disguiser.");

        // With a disguiser as well, the disguiser counts, and it has no such voice.
        // The mask then uses the disguiser's voices as well, switched on or not, because that is what the panel shows.
        await Wear(body, Syndicate);
        Assert.That(await Shown(body), Is.EqualTo((unknown, VoiceEffect.Deep)));
        await SwitchOn(session);
        await AssertDisguised(body, true, "mask and disguiser");
        foreach (var voice in new[] { VoiceEffect.None, VoiceEffect.Radio, VoiceEffect.Muffled, (VoiceEffect) 200 })
        {
            await Refuse(() => Disguise.TrySetVoice(session, voice), $"{voice}");
        }

        await Change(() => Disguise.TrySetVoice(session, VoiceEffect.Robot));
        await AssertDisguised(body, true, "a picked voice", VoiceEffect.Robot);

        // The voice of the species comes first, the name stays the shown one.
        await Server.WaitPost(() => SEntMan.EnsureComponent<VoiceChatEffectComponent>(body).Effect = VoiceEffect.Alien);
        await AssertDisguised(body, true, "a voice of its own", VoiceEffect.Alien);
    }

    [Test]
    public async Task NamesAreCheckedAndCleaned()
    {
        var (session, body) = await AddDisguiser(0f);
        await SwitchOn(session, null);
        var (rolled, _) = await Shown(body);
        Assert.That(rolled, Is.Not.Empty.And.Not.EqualTo(RealName));

        await Change(() => Disguise.TrySetName(session, "  Olga\n Madeup\t "));
        Assert.That((await Shown(body)).Name, Is.EqualTo(FakeName));

        await Refuse(() => Disguise.TrySetName(session, new string('a', 500)), "A name of 500 letters.");
        Assert.That((await Shown(body)).Name, Is.EqualTo(FakeName));

        // An empty name brings the made-up one back.
        await Change(() => Disguise.TrySetName(session, " "));
        Assert.That((await Shown(body)).Name, Is.EqualTo(rolled));

        await Refuse(() => Disguise.TrySetStyle(session, true, "NoSuchVerb", null), "An unknown speech verb.");
        await Refuse(() => Disguise.TrySetStyle(session, true, null, "NoSuchIcon"), "An unknown icon.");
    }

    [Test]
    public async Task TooManyRequestsAreRefused()
    {
        var (session, _) = await AddDisguiser(0f);
        await Task.Delay(1100);
        await Server.WaitAssertion(() =>
        {
            for (var i = 0; i < 5; i++)
            {
                Assert.That(Disguise.TrySwitch(session, i % 2 == 0), Is.True, $"Request {i}.");
            }

            Assert.That(Disguise.TrySwitch(session, false), Is.False);
        });
        await Task.Delay(1100);
        await Server.WaitAssertion(() => Assert.That(Disguise.TrySwitch(session, false), Is.True));
    }

    [Test]
    public async Task TheDeadChangeNothing()
    {
        var (session, body) = await AddDisguiser(0f);
        await SwitchOn(session);
        await Server.WaitPost(() => _mobStates.ChangeMobState(body, MobState.Dead));
        await Refuse(() => Disguise.TrySwitch(session, false), "A dead player used the switch.");
        await Refuse(() => Disguise.TryTest(session, true), "A dead player started the test.");
    }

    [Test]
    public async Task OnlyTheOwnerIsToldOfTheDisguise()
    {
        var own = await EmbodyClient(0f);
        await Wear(own, Syndicate);
        var (session, body) = await AddDisguiser(2f);
        await SwitchOn(session);
        await RunTicksSync(10);

        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.HasComponent<VoiceDisguiseComponent>(ToClientUid(own)), Is.True);
            var other = ToClientUid(body);
            Assert.That(CEntMan.EntityExists(other), Is.True);
            Assert.That(CEntMan.HasComponent<VoiceDisguiseComponent>(other), Is.False);
        });
    }

    [Test]
    public async Task OnlyTheImplantChangesTheFaceAndTheCard()
    {
        const string cardName = "Card Before";
        var (session, body) = await AddDisguiser(0f);
        var card = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            card = SEntMan.SpawnAtPosition("AgentIDCard", SEntMan.GetComponent<TransformComponent>(body).Coordinates);
            _idCards.TryChangeFullName(card, cardName);
            Assert.That(Inventory.TryEquip(body, card, "id", silent: true, force: true), Is.True);
        });

        await SwitchOn(session);
        await AssertFaceAndCard(null, cardName, "radio only");

        var implant = await AddImplant(body);
        await AssertFaceAndCard(FakeName, FakeName, "with the implant");

        await SwitchOff(session);
        await AssertFaceAndCard(null, cardName, "switched off");

        await Change(() => Disguise.TrySwitch(session, true));
        await AssertFaceAndCard(FakeName, FakeName, "on again");

        await Server.WaitPost(() => Implants.ForceRemove(body, implant));
        await AssertFaceAndCard(null, cardName, "implant removed");

        async Task AssertFaceAndCard(string? face, string onCard, string when)
        {
            // The implant is looked at with the radios, once a second.
            await RunRefresh();
            await Server.WaitAssertion(() =>
            {
                var seen = Identity.Name(body, SEntMan);
                if (face == null)
                    Assert.That(seen, Is.Not.EqualTo(FakeName), when);
                else
                    Assert.That(seen, Is.EqualTo(face), when);
                Assert.That(SEntMan.GetComponent<IdCardComponent>(card).FullName, Is.EqualTo(onCard), when);
            });
        }
    }

    private async Task AssertDisguised(EntityUid body, bool disguised, string when, VoiceEffect voice = VoiceEffect.Deep)
    {
        var expected = disguised ? (FakeName, voice) : (RealName, VoiceEffect.None);
        Assert.That(await Shown(body), Is.EqualTo(expected), when);
        await RunTicksSync(2);
    }

    private async Task InsertKey(EntityUid headset, string prototype)
    {
        await Server.WaitAssertion(() =>
        {
            var key = SEntMan.SpawnAtPosition(prototype, SEntMan.GetComponent<TransformComponent>(headset).Coordinates);
            Assert.That(_containers.Insert(key, SEntMan.GetComponent<EncryptionKeyHolderComponent>(headset).KeyContainer), Is.True);
        });
    }

    private async Task<EntityUid> AddImplant(EntityUid body)
    {
        EntityUid? implant = null;
        await Server.WaitPost(() => implant = Implants.AddImplant(body, Implant));
        Assert.That(implant, Is.Not.Null);
        await RunTicksSync(5);
        return implant!.Value;
    }
}
