// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using Content.Goobstation.Common._GraveShift.NanoChat;
using Content.Goobstation.Server._GraveShift.NanoChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._DV.NanoChat;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.NanoChat;

/// <summary>
/// Who is in the NanoChat contact list, and what it says about them.
/// </summary>
[TestOf(typeof(NanoChatDirectorySystem))]
public sealed class NanoChatContactListTest : NanoChatGameTest
{
    private const string AgentPda = "ChameleonAgentPDA";

    [SidedDependency(Side.Server)] private InventorySystem _slots = default!;
    [SidedDependency(Side.Server)] private IPrototypeManager _prototypes = default!;
    [SidedDependency(Side.Server)] private IComponentFactory _factory = default!;

    [Test]
    public async Task EverybodyElseIsListedByNameWithTheirJob()
    {
        var viewer = await AddPerson(0f, "Mara Viewer");
        await AddPerson(5f, "Zoe Last", "Chef");
        await AddPerson(10f, "Adam First", "Senior Pipe Whisperer");

        var contacts = await Contacts(viewer);
        Assert.That(contacts.Select(contact => (contact.Name, contact.JobTitle)),
            Is.EqualTo(new[] { ("Adam First", "Senior Pipe Whisperer"), ("Zoe Last", (string?) "Chef") }));

        var window = await Window(viewer);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(window.Call.Listing, Is.EqualTo(NanoChatListing.Listed));
            Assert.That(window.Call.ListedName, Is.EqualTo("Mara Viewer"));
            Assert.That(window.Call.ListedJob, Is.EqualTo(Engineer));
        }
    }

    [Test]
    public async Task HidingTakesAPersonOffTheList()
    {
        var viewer = await AddPerson(0f, "Mara Viewer");
        var other = await AddPerson(5f, "Adam Other");
        Assert.That(await ContactNames(viewer), Does.Contain("Adam Other"));

        await Server.WaitPost(() => Cards.SetListNumber(other.Card, false));
        Assert.That(await ContactNames(viewer), Is.Empty);
        Assert.That((await Window(other)).Call.Listing, Is.EqualTo(NanoChatListing.Hidden));

        await Server.WaitPost(() => Cards.SetListNumber(other.Card, true));
        Assert.That(await ContactNames(viewer), Does.Contain("Adam Other"));
    }

    [Test]
    public async Task TitlesFromOutsideTheStationAreNotShown()
    {
        var viewer = await AddPerson(0f, "Mara Viewer");
        var other = await AddPerson(5f, "Adam Other");

        foreach (var title in new[]
                 {
                     "Traitor", "nuclear operative", "Wizard", "Pirate", "Syndicate Engineer", "Space Ninja",
                     "The Head Revolutionary", "CentComm Official", "CentCom Auditor", "ERT Leader",
                 })
        {
            await SetTitle(other, title);
            var contact = (await Contacts(viewer)).Single();
            Assert.That((contact.Name, contact.JobTitle), Is.EqualTo(("Adam Other", (string?) null)), title);
            Assert.That((await Window(other)).Call.Listing, Is.EqualTo(NanoChatListing.TitleHidden));
        }

        // Words that only contain such a name are fine, and so are ordinary words and titles of the station itself.
        foreach (var title in new[]
                 {
                     "Wizardry Teacher", "Clown", "Captain", "Apprentice", "Survivor", "Familiar", "Diplomat", "Contractor",
                 })
        {
            await SetTitle(other, title);
            Assert.That((await Contacts(viewer)).Single().JobTitle, Is.EqualTo(title));
            Assert.That((await Window(other)).Call.Listing, Is.EqualTo(NanoChatListing.Listed));
        }
    }

    [Test]
    public async Task ADisguiseLooksLikeTheRealThing()
    {
        var viewer = await AddPerson(0f, "Mara Viewer");
        var real = await AddPerson(5f, "Adam Other");
        var agent = await AddPerson(10f, "Bert Agent", pda: AgentPda);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<Content.Shared.Access.Components.AgentIDCardComponent>(agent.Card), Is.True);
        });

        var contacts = await Contacts(viewer);
        Assert.That(contacts, Has.Count.EqualTo(2));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(contacts[0].Name, Is.EqualTo("Adam Other"));
            Assert.That(contacts[1].Name, Is.EqualTo("Bert Agent"));
            Assert.That(contacts[1].JobTitle, Is.EqualTo(contacts[0].JobTitle));
            Assert.That(contacts[1].HasUnread, Is.EqualTo(contacts[0].HasUnread));
        }

        // An agent who copies a card takes its number too. Nobody may vanish from any list because of that.
        await Server.WaitPost(() => Cards.SetNumber(agent.Card, real.Number));
        Assert.That(await ContactNames(viewer), Is.EqualTo(new[] { "Adam Other", "Bert Agent" }));
        Assert.That(await ContactNames(real), Is.EqualTo(new[] { "Bert Agent", "Mara Viewer" }));
        Assert.That(await ContactNames(agent), Is.EqualTo(new[] { "Adam Other", "Mara Viewer" }));
        Assert.That((await Window(real)).Call.Listing, Is.EqualTo(NanoChatListing.Listed));
        Assert.That((await Window(agent)).Call.Listing, Is.EqualTo(NanoChatListing.Listed));
    }

    [Test]
    public async Task OnlyCarriedPdasNearTheStationAreListed()
    {
        var viewer = await AddPerson(0f, "Mara Viewer");
        var other = await AddPerson(5f, "Adam Other");
        Assert.That(await ContactNames(viewer), Does.Contain("Adam Other"));

        await Server.WaitAssertion(() => Assert.That(_slots.TryUnequip(other.Body, "id", silent: true, force: true), Is.True));
        Assert.That(await ContactNames(viewer), Is.Empty, "A PDA on the floor is listed.");

        await Server.WaitAssertion(() => Assert.That(_slots.TryEquip(other.Body, other.Pda, "id", silent: true, force: true), Is.True));
        Assert.That(await ContactNames(viewer), Does.Contain("Adam Other"));

        // Beyond the last tile of the station, but near it.
        await Move(other.Body, 90f);
        Assert.That(await ContactNames(viewer), Does.Contain("Adam Other"));
        Assert.That(await ContactNames(other), Does.Contain("Mara Viewer"));

        await Move(other.Body, 0f, map: await AddMap());
        Assert.That(await ContactNames(viewer), Is.Empty, "Somebody far away is listed.");
        Assert.That((await Window(other)).Contacts, Is.Null);
    }

    [Test]
    public async Task ASecondPdaDoesNotListAPersonTwice()
    {
        var viewer = await AddPerson(0f, "Mara Viewer");
        var other = await AddPerson(5f, "Adam Other");
        var owner = await AddPerson(10f, "Zoe Owner");

        await Server.WaitAssertion(() =>
        {
            Assert.That(_slots.TryUnequip(owner.Body, "id", silent: true, force: true), Is.True);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(other.Body, owner.Pda, checkActionBlocker: false), Is.True);
        });
        Assert.That(await ContactNames(viewer), Is.EqualTo(new[] { "Adam Other" }));
    }

    /// <summary>
    /// Everybody is listed at the start, except on the cards of visitors who are not crew.
    /// </summary>
    [Test]
    public async Task CardsAreListedAtTheStart()
    {
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                foreach (var id in new[] { "PassengerIDCard", "CaptainIDCard", "AgentIDCard", "CluwneIDCard", "SyndicateIDCardAdaptivePassenger" })
                {
                    Assert.That(Listed(id), Is.True, id);
                }

                foreach (var id in new[]
                         {
                             "SyndicateIDCard", "NukieAgentIDCard", "CentcomIDCard", "PirateIDCard", "NinjaIDCard", "CentcomIDCardNavyOfficer",
                         })
                {
                    Assert.That(Listed(id), Is.False, id);
                }
            }
        });

        return;

        bool Listed(string id)
        {
            var prototype = _prototypes.Index<EntityPrototype>(id);
            Assert.That(prototype.TryGetComponent<NanoChatCardComponent>(out var card, _factory), Is.True, id);
            return card!.ListNumber;
        }
    }
}
