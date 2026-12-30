// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using Content.Goobstation.Common._GraveShift.NanoChat;
using Content.Goobstation.Server._GraveShift.NanoChat;
using Content.Goobstation.Shared._GraveShift.NanoChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Alert;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.PDA;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.NanoChat;

/// <summary>
/// The course of a NanoChat call: ringing, answering, and everything that ends it.
/// </summary>
[TestOf(typeof(NanoChatCallSystem))]
public sealed class NanoChatCallTest : NanoChatGameTest
{
    [SidedDependency(Side.Server)] private AlertsSystem _alerts = default!;
    [SidedDependency(Side.Server)] private InventorySystem _slots = default!;
    [SidedDependency(Side.Server)] private ItemSlotsSystem _itemSlots = default!;
    [SidedDependency(Side.Server)] private MobStateSystem _mobState = default!;

    [Test]
    public async Task RingAnswerAndHangUp()
    {
        var caller = await AddPerson(0f, "Mara Caller");
        var callee = await AddPerson(30f, "Adam Called");

        Assert.That(await Ring(caller, callee), Is.True);
        await AssertPhases(caller, NanoChatCallPhase.Outgoing, callee, NanoChatCallPhase.Incoming);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(_alerts.IsShowingAlert(caller.Body, NanoChatCallSystem.OutgoingAlert), Is.True);
                Assert.That(_alerts.IsShowingAlert(callee.Body, NanoChatCallSystem.IncomingAlert), Is.True);
                Assert.That(Calls.TryGetPartner(caller.Body, out _), Is.False, "They are connected before anybody answered.");
                Assert.That(Calls.Accept(caller.Body), Is.False, "The caller answered their own call.");
            }

            Assert.That(Calls.GetPhase(callee.Pda, out var name, out var job), Is.EqualTo(NanoChatCallPhase.Incoming));
            Assert.That((name, job), Is.EqualTo(("Mara Caller", Engineer)));

            // Answered by clicking the alert, without the PDA.
            Assert.That(_alerts.ActivateAlert(callee.Body, SProtoMan.Index(NanoChatCallSystem.IncomingAlert)), Is.True);
        });
        await RunTicksSync(5);

        await AssertPhases(caller, NanoChatCallPhase.Active, callee, NanoChatCallPhase.Active);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Calls.TryGetPartner(caller.Body, out var partner), Is.True);
            Assert.That(partner, Is.EqualTo(callee.Body));
        });

        // It lasts.
        await RunSeconds(5);
        await AssertPhases(caller, NanoChatCallPhase.Active, callee, NanoChatCallPhase.Active);

        await Server.WaitAssertion(() =>
            Assert.That(_alerts.ActivateAlert(caller.Body, SProtoMan.Index(NanoChatCallSystem.ActiveAlert)), Is.True));
        await RunTicksSync(5);
        await AssertEnded(caller, callee);
    }

    [Test]
    public async Task DecliningEndsItAndRingingAgainHasToWait()
    {
        await OverrideCVar(Side.Server, NanoChatCallCVars.RingCooldown, 5f);
        var caller = await AddPerson(0f, "Mara Caller");
        var callee = await AddPerson(30f, "Adam Called");

        Assert.That(await Ring(caller, callee), Is.True);
        await Server.WaitAssertion(() => Assert.That(Calls.HangUp(callee.Body), Is.True));
        await AssertEnded(caller, callee);

        Assert.That(await Ring(caller, callee), Is.False, "The same person was rung again at once.");
        await RunSeconds(6);
        Assert.That(await Ring(caller, callee), Is.True);
    }

    [Test]
    public async Task NobodyAnswers()
    {
        await OverrideCVar(Side.Server, NanoChatCallCVars.RingTime, 3f);
        await OverrideCVar(Side.Server, NanoChatCallCVars.RingCooldown, 2.5f);
        var caller = await AddPerson(0f, "Mara Caller");
        var callee = await AddPerson(30f, "Adam Called");

        Assert.That(await Ring(caller, callee), Is.True);
        await RunSeconds(1.5f);
        await AssertPhases(caller, NanoChatCallPhase.Outgoing, callee, NanoChatCallPhase.Incoming);
        await RunSeconds(2.5f);
        await AssertEnded(caller, callee);

        // The wait starts when the ringing stops, not when it began.
        Assert.That(await Ring(caller, callee), Is.False, "The PDA was rung again right after it fell silent.");
        await RunSeconds(3);
        Assert.That(await Ring(caller, callee), Is.True);
    }

    [Test]
    public async Task ACallKeepsTheLineBusy()
    {
        var caller = await AddPerson(0f, "Mara Caller");
        var callee = await AddPerson(20f, "Adam Called");
        var third = await AddPerson(40f, "Zoe Third");

        Assert.That(await Ring(caller, callee), Is.True);
        Assert.That(await Ring(third, callee), Is.False, "A ringing PDA was rung.");
        await Server.WaitAssertion(() => Assert.That(Calls.Accept(callee.Body), Is.True));
        Assert.That(await Ring(third, caller), Is.False, "Somebody in a call was rung.");
        Assert.That(await Ring(caller, third), Is.False, "Somebody started a second call.");
        await AssertPhases(caller, NanoChatCallPhase.Active, callee, NanoChatCallPhase.Active);
        Assert.That(await Phase(third), Is.EqualTo(NanoChatCallPhase.None));
    }

    [Test]
    public async Task HiddenPeopleCanBeCalledButNotNamed()
    {
        var caller = await AddPerson(0f, "Mara Caller");
        var callee = await AddPerson(30f, "Adam Hidden");
        await Server.WaitPost(() => Cards.SetListNumber(callee.Card, false));

        Assert.That(await Ring(caller, callee), Is.True);
        await Server.WaitAssertion(() =>
        {
            Calls.GetPhase(caller.Pda, out var name, out var job);
            Assert.That((name, job), Is.EqualTo(($"#{callee.Number:D4}", (string?) null)));
        });
    }

    [Test]
    public async Task CallsNeedTelecommunications()
    {
        var caller = await AddPerson(0f, "Mara Caller");
        var callee = await AddPerson(30f, "Adam Called");
        Assert.That((await Window(caller)).Call.Block, Is.EqualTo(NanoChatCallBlock.None));
        await Connect(caller, callee);

        await SetTelecoms(false);
        await AssertEnded(caller, callee);
        Assert.That((await Window(caller)).Call.Block, Is.EqualTo(NanoChatCallBlock.NoServer));
        Assert.That(await Ring(callee, caller), Is.False);

        await SetTelecoms(true);
        Assert.That((await Window(caller)).Call.Block, Is.EqualTo(NanoChatCallBlock.None));
        Assert.That(await Ring(callee, caller), Is.True);
    }

    [Test]
    public async Task TheServerCanSwitchCallsOff()
    {
        var caller = await AddPerson(0f, "Mara Caller");
        var callee = await AddPerson(30f, "Adam Called");
        await Connect(caller, callee);

        await OverrideCVar(Side.Server, NanoChatCallCVars.Enabled, false);
        await RunSeconds(1);
        await AssertEnded(caller, callee);
        Assert.That((await Window(caller)).Call.Block, Is.EqualTo(NanoChatCallBlock.SwitchedOff));
        Assert.That(await Ring(callee, caller), Is.False);
    }

    [TestCase(MobState.Critical)]
    [TestCase(MobState.Dead)]
    public async Task PassingOutEndsTheCall(MobState state)
    {
        var caller = await AddPerson(0f, "Mara Caller");
        var callee = await AddPerson(30f, "Adam Called");
        await Connect(caller, callee);

        await Server.WaitPost(() => _mobState.ChangeMobState(callee.Body, state));
        await RunSeconds(1);
        await AssertEnded(caller, callee);
    }

    [Test]
    public async Task ADeadPersonsPdaRingsLikeAnyOther()
    {
        var caller = await AddPerson(0f, "Mara Caller");
        var callee = await AddPerson(30f, "Adam Dead");
        await Server.WaitPost(() => _mobState.ChangeMobState(callee.Body, MobState.Dead));

        Assert.That(await ContactNames(caller), Does.Contain("Adam Dead"));
        Assert.That(await Ring(caller, callee), Is.True);
        await RunSeconds(1);
        await AssertPhases(caller, NanoChatCallPhase.Outgoing, callee, NanoChatCallPhase.Incoming);
        await Server.WaitAssertion(() => Assert.That(Calls.Accept(callee.Body), Is.False));
    }

    [Test]
    public async Task ThePdaHasToStayClose()
    {
        var caller = await AddPerson(0f, "Mara Caller");
        var callee = await AddPerson(30f, "Adam Called");
        await Connect(caller, callee);

        // At their feet is close enough.
        await Server.WaitAssertion(() => Assert.That(_slots.TryUnequip(callee.Body, "id", silent: true, force: true), Is.True));
        await RunSeconds(1);
        await AssertPhases(caller, NanoChatCallPhase.Active, callee, NanoChatCallPhase.Active);

        await Move(callee.Body, 35f);
        await RunSeconds(1);
        await AssertEnded(caller, callee);
    }

    [Test]
    public async Task TakingTheCardOutEndsTheCall()
    {
        var caller = await AddPerson(0f, "Mara Caller");
        var callee = await AddPerson(30f, "Adam Called");
        await Connect(caller, callee);

        await Server.WaitAssertion(() =>
            Assert.That(_itemSlots.TryEject(caller.Pda, PdaComponent.PdaIdSlotId, null, out _), Is.True));
        await RunSeconds(1);
        await AssertEnded(caller, callee);
    }

    [Test]
    public async Task OnlyLeavingTheMapEndsTheCall()
    {
        var caller = await AddPerson(0f, "Mara Caller");
        var callee = await AddPerson(30f, "Adam Called");
        await Connect(caller, callee);

        // Like the radio, a call works beside the station too.
        await Move(callee.Body, 90f);
        await RunSeconds(1);
        await AssertPhases(caller, NanoChatCallPhase.Active, callee, NanoChatCallPhase.Active);

        await Move(callee.Body, 0f, map: await AddMap());
        await RunSeconds(1);
        await AssertEnded(caller, callee);
    }

    [Test]
    public async Task ACopiedNumberCallsTheChosenPerson()
    {
        var caller = await AddPerson(0f, "Mara Caller");
        var real = await AddPerson(20f, "Adam Real");
        var copy = await AddPerson(40f, "Bert Copy", pda: "ChameleonAgentPDA");
        await Server.WaitPost(() => Cards.SetNumber(copy.Card, real.Number));
        copy = copy with { Number = real.Number };

        foreach (var (chosen, other, name) in new[] { (copy, real, "Bert Copy"), (real, copy, "Adam Real") })
        {
            Assert.That(await Ring(caller, chosen, name, Engineer), Is.True);
            await AssertPhases(chosen, NanoChatCallPhase.Incoming, other, NanoChatCallPhase.None);
            await Server.WaitPost(() => Calls.HangUp(caller.Body));
        }

        // The two can call each other as well.
        Assert.That(await Ring(real, copy, "Bert Copy", Engineer), Is.True);
        await AssertPhases(real, NanoChatCallPhase.Outgoing, copy, NanoChatCallPhase.Incoming);
    }

    private async Task AssertEnded(Person first, Person second)
    {
        await AssertPhases(first, NanoChatCallPhase.None, second, NanoChatCallPhase.None);
        await Server.WaitAssertion(() =>
        {
            foreach (var body in new[] { first.Body, second.Body })
            {
                Assert.That(Calls.TryGetPartner(body, out _), Is.False);
                Assert.That(SEntMan.HasComponent<NanoChatCallerComponent>(body), Is.False);
                Assert.That(_alerts.IsShowingAlert(body, NanoChatCallSystem.ActiveAlert), Is.False);
            }
        });
    }
}
