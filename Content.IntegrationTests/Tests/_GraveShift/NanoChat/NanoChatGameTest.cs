// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Common._GraveShift.NanoChat;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Server._GraveShift.NanoChat;
using Content.Goobstation.Shared._GraveShift.NanoChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._GraveShift.VoiceChat;
using Content.Server.Power.EntitySystems;
using Content.Shared._DV.CartridgeLoader.Cartridges;
using Content.Shared._DV.NanoChat;
using Content.Shared.Access.Systems;
using Content.Shared.Inventory;
using Content.Shared.PDA;
using Content.Shared.Station.Components;
using Content.Shared.Station.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._GraveShift.NanoChat;

/// <summary>
/// People with PDAs on a small station that has a working telecommunications server.
/// </summary>
public abstract class NanoChatGameTest : VoiceGameTest
{
    protected const string Engineer = "Station Engineer";
    private const string Pda = "PassengerPDA";
    private const string Telecoms = "TelecomServerFilledCommon";

    [SidedDependency(Side.Server)] protected NanoChatCallSystem Calls = default!;
    [SidedDependency(Side.Server)] protected SharedNanoChatSystem Cards = default!;
    [SidedDependency(Side.Server)] private InventorySystem _inventory = default!;
    [SidedDependency(Side.Server)] private PowerReceiverSystem _power = default!;
    [SidedDependency(Side.Server)] private SharedIdCardSystem _idCards = default!;
    [SidedDependency(Side.Server)] private SharedMapSystem _maps = default!;
    [SidedDependency(Side.Server)] private StationSystem _stations = default!;

    private readonly List<EntityUid> _callers = new();
    private EntityUid _station;
    private EntityUid _telecoms;
    private EntityUid? _otherMap;

    protected sealed record Person(ICommonSession? Session, EntityUid Body, EntityUid Pda, EntityUid Card, uint Number);

    public override async Task DoSetup()
    {
        await base.DoSetup();

        // The walls and air of voice chat have tests of their own.
        await OverrideCVar(Side.Server, GoobCVars.VoiceChatAcoustics, false);

        await Server.WaitAssertion(() =>
        {
            var grid = Pair.TestMap!.Grid;
            for (var x = -2; x <= 60; x++)
            {
                for (var y = -2; y <= 2; y++)
                {
                    _maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), new Tile(1));
                }
            }

            _station = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            SEntMan.AddComponent<StationDataComponent>(_station);
            _stations.AddGridToStation(_station, grid.Owner);

            _telecoms = SpawnBodyless(Telecoms, -1.5f, 1.5f);
            _power.SetNeedsPower(_telecoms, false);
        });
        await RunTicksSync(10);
    }

    [TearDown]
    public async Task RemoveStation()
    {
        if (!_station.IsValid())
            return;

        await Server.WaitPost(() =>
        {
            foreach (var body in _callers)
            {
                Calls.HangUp(body);
            }

            SEntMan.DeleteEntity(_station);
            if (_otherMap is { } other)
                SEntMan.DeleteEntity(other);
        });
        _callers.Clear();
        _station = EntityUid.Invalid;
    }

    private EntityUid SpawnBodyless(string prototype, float x, float y = 0f)
    {
        return SEntMan.SpawnEntity(prototype, new MapCoordinates(x, y, Map));
    }

    protected async Task SetTelecoms(bool powered)
    {
        await Server.WaitPost(() => _power.SetNeedsPower(_telecoms, !powered));
        await RunSeconds(1);
    }

    /// <summary>
    /// A person played by a dummy session, with a PDA in their ID slot.
    /// </summary>
    protected async Task<Person> AddPerson(float x, string name, string title = Engineer, string pda = Pda)
    {
        var (session, body) = await AddPlayer(x);
        return await Equip(session, body, name, title, pda);
    }

    /// <summary>
    /// The same, played by the test client.
    /// </summary>
    protected async Task<Person> AddClientPerson(float x, string name, string title = Engineer)
    {
        var body = await EmbodyClient(x);
        return await Equip(ServerSession!, body, name, title, Pda);
    }

    private async Task<Person> Equip(ICommonSession session, EntityUid body, string name, string title, string prototype)
    {
        Person person = default!;
        await Server.WaitAssertion(() =>
        {
            var pda = SpawnBodyless(prototype, 0f);
            Assert.That(_inventory.TryEquip(body, pda, "id", silent: true, force: true), Is.True);

            var card = SEntMan.GetComponent<PdaComponent>(pda).ContainedId;
            Assert.That(card, Is.Not.Null);
            _idCards.TryChangeFullName(card!.Value, name);
            _idCards.TryChangeJobTitle(card.Value, title);

            var number = Cards.GetNumber(card.Value);
            Assert.That(number, Is.Not.Null, "The card has no number.");
            person = new Person(session, body, pda, card.Value, number!.Value);
        });
        _callers.Add(body);
        await RunTicksSync(5);
        return person;
    }

    /// <summary>
    /// Another map with air on it, but no station and no telecommunications.
    /// </summary>
    protected async Task<MapId> AddMap()
    {
        var map = MapId.Nullspace;
        await Server.WaitPost(() =>
        {
            _otherMap = _maps.CreateMap(out map);
            SetAir(map);
        });
        return map;
    }

    protected async Task SetTitle(Person person, string title)
    {
        await Server.WaitPost(() => _idCards.TryChangeJobTitle(person.Card, title));
    }

    /// <summary>
    /// What the server would send to a PDA.
    /// </summary>
    protected async Task<NanoChatBuildUiEvent> Window(Person person)
    {
        // The list is made again at most once a second.
        await RunSeconds(1.1f);
        var window = new NanoChatBuildUiEvent();
        await Server.WaitPost(() =>
        {
            window = new NanoChatBuildUiEvent(EntityUid.Invalid, person.Pda, person.Card);
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref window);
        });
        return window;
    }

    protected async Task<List<NanoChatRecipient>> Contacts(Person person)
    {
        var contacts = (await Window(person)).Contacts;
        Assert.That(contacts, Is.Not.Null);
        return contacts!;
    }

    protected async Task<List<string>> ContactNames(Person person)
    {
        return (await Contacts(person)).Select(contact => contact.Name).ToList();
    }

    protected async Task<NanoChatCallPhase> Phase(Person person)
    {
        var phase = NanoChatCallPhase.None;
        await Server.WaitPost(() => phase = Calls.GetPhase(person.Pda, out _, out _));
        return phase;
    }

    protected async Task<bool> Ring(Person caller, Person callee, string? name = null, string? job = null)
    {
        var started = false;
        await Server.WaitPost(() => started = Calls.StartCall(caller.Body, caller.Pda, callee.Number, name, job));
        await RunTicksSync(5);
        return started;
    }

    protected async Task Connect(Person caller, Person callee)
    {
        Assert.That(await Ring(caller, callee), Is.True, "The call did not start.");
        await Server.WaitAssertion(() => Assert.That(Calls.Accept(callee.Body), Is.True, "The call was not answered."));
        await RunTicksSync(5);
        await AssertPhases(caller, NanoChatCallPhase.Active, callee, NanoChatCallPhase.Active);
    }

    protected async Task AssertPhases(Person first, NanoChatCallPhase firstPhase, Person second, NanoChatCallPhase secondPhase)
    {
        var phases = (await Phase(first), await Phase(second));
        Assert.That(phases, Is.EqualTo((firstPhase, secondPhase)));
    }
}
