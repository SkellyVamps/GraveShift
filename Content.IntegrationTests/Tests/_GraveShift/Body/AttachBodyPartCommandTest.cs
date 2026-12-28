// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Body.Commands;
using Content.Shared.Body.Part;
using Content.Shared._GraveShift.Body.Components;
using Content.Shared.Hands.Components;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// The admin command that gives somebody a body part. It must do it or say that it didn't.
/// </summary>
[TestOf(typeof(AttachBodyPartCommand))]
public sealed class AttachBodyPartCommandTest : BodyFeatureTest
{
    [SidedDependency(Side.Server)] private readonly IConsoleHost _console = default!;

    [Test]
    [Description("A part goes where one of its kind and side is missing, whether it was the own one or not.")]
    public async Task ItGoesToTheFreePlace()
    {
        await Server.WaitAssertion(() =>
        {
            var body = SpawnHere(Human);
            var limbs = Limbs(body);
            var arm = Limb(body, BodyPartType.Arm, BodyPartSymmetry.Left);
            var hand = Limb(body, BodyPartType.Hand, BodyPartSymmetry.Left);
            var leg = Limb(body, BodyPartType.Leg, BodyPartSymmetry.Right);
            var (parent, slot) = Body.GetParentPartAndSlotOrNull(arm)!.Value;
            var place = Body.GetParentPartAndSlotOrNull(leg)!.Value;
            var hands = HandNames(body);
            Sever(arm);
            Sever(leg);

            AssertAttached(Run(body, arm), body, arm);
            Assert.That(Body.GetParentPartAndSlotOrNull(arm), Is.EqualTo((parent, slot)));
            // A torn off arm loses its hand.
            AssertAttached(Run(body, hand), body, hand);
            Assert.That(Body.GetParentPartAndSlotOrNull(hand)?.Parent, Is.EqualTo(arm));
            Assert.That(HandNames(body), Is.EquivalentTo(hands));

            var other = SpawnHere("RightLegHuman");
            AssertAttached(Run(body, other), body, other);
            Assert.That(Body.GetParentPartAndSlotOrNull(other), Is.EqualTo(place));
            // The new leg came without its foot.
            Assert.That(Limbs(body).Append(BodyPartType.Foot).Order(), Is.EqualTo(limbs));
        });
    }

    [Test]
    [Description("On a whole body it is an additional part, as in official.")]
    public async Task AWholeBodyGetsOneMore()
    {
        await Server.WaitAssertion(() =>
        {
            var body = SpawnHere(Human);
            Body.TryGetRootPart(body, out var root);
            foreach (var arm in new[] { SpawnHere("LeftArmHuman"), SpawnHere("LeftArmHuman") })
            {
                AssertAttached(Run(body, arm), body, arm);
                Assert.That(Body.GetParentPartAndSlotOrNull(arm)?.Parent, Is.EqualTo(root!.Value.Owner));
            }

            Assert.That(Count(body, BodyPartType.Arm), Is.EqualTo(4));
        });
    }

    [Test]
    [Description("The place of an additional part stays when that part is gone. The next part there must belong to the body too.")]
    public async Task ThePlaceOfAnAdditionalPartIsUsedAgain()
    {
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            foreach (var prototype in new[] { "LeftArmHuman", "LeftLegHuman" })
            {
                var body = SpawnHere(Human);
                var first = SpawnHere(prototype);
                AssertAttached(Run(body, first), body, first);
                var place = Body.GetParentPartAndSlotOrNull(first);
                Sever(first);
                AssertLeg(body, first, false);

                var second = SpawnHere(prototype);
                AssertAttached(Run(body, second), body, second);
                Assert.That(Body.GetParentPartAndSlotOrNull(second), Is.EqualTo(place));
                AssertLeg(body, second, true);

                // The place is taken now, also for the part that it was made for.
                AssertAttached(Run(body, first), body, first);
                AssertLeg(body, first, true);
            }
        }));
    }

    [Test]
    [Description("A part that was an additional one before is a normal part for the next body.")]
    public async Task AnAdditionalPartFitsTheNextBody()
    {
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            var arm = SpawnHere("LeftArmHuman");
            var former = SpawnHere(Human);
            AssertAttached(Run(former, arm), former, arm);

            var body = SpawnHere(Human);
            var hands = HandNames(body);
            var own = Limb(body, BodyPartType.Arm, BodyPartSymmetry.Left);
            var place = Body.GetParentPartAndSlotOrNull(own);
            Sever(own);
            AssertAttached(Run(body, arm), body, arm);
            Assert.That(Body.GetParentPartAndSlotOrNull(arm), Is.EqualTo(place));

            // The same for a hand from the other command.
            var giver = SpawnHere(Human);
            var before = Body.GetBodyChildren(giver).Select(limb => limb.Id).ToList();
            _console.ExecuteCommand($"addhand {SEntMan.GetNetEntity(giver)} LeftHandHuman");
            var hand = Body.GetBodyChildren(giver).Select(limb => limb.Id).Except(before).Single();
            AssertAttached(Run(body, hand), body, hand);
            Assert.That(Body.GetParentPartAndSlotOrNull(hand)?.Parent, Is.EqualTo(arm));
            Assert.That(HandNames(body), Is.EquivalentTo(hands));
        }));
    }

    [Test]
    [Description("An additional arm has a free wrist, but no two hands of a body can have the same name.")]
    public async Task AnAdditionalHandCanBeUsed()
    {
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            var body = SpawnHere(Human);
            var hands = HandNames(body);
            var arm = SpawnHere("LeftArmHuman");
            AssertAttached(Run(body, arm), body, arm);

            foreach (var prototype in new[] { "LeftHandHuman", "RightHandHuman" })
            {
                var hand = SpawnHere(prototype);
                AssertAttached(Run(body, hand), body, hand);
                Assert.That(HandNames(body), Has.Count.EqualTo(hands.Count + 1), prototype);

                Sever(hand);
                Assert.That(HandNames(body), Is.EquivalentTo(hands), prototype);
            }
        }));
    }

    [Test]
    public async Task WhatDoesNotWorkIsSaid()
    {
        await Server.WaitAssertion(() =>
        {
            var body = SpawnHere(Human);
            var other = SpawnHere(Human);
            Body.TryGetRootPart(other, out var root);
            var limbs = Body.GetBodyChildren(other).Count();

            var shell = Run(body, root!.Value);
            Assert.That(shell.Errors, Has.Count.EqualTo(1));
            Assert.That(shell.Lines, Is.Empty);
            Assert.That(Body.GetBodyChildren(other).Count(), Is.EqualTo(limbs));
            Assert.That(Count(body, BodyPartType.Chest), Is.EqualTo(1));

            shell = Run(body, Limb(body, BodyPartType.Arm));
            Assert.That(shell.Lines, Has.Some.Contains("already attached"));
        });
    }

    private void AssertLeg(EntityUid body, EntityUid part, bool counts)
    {
        if (SEntMan.GetComponent<BodyPartComponent>(part).PartType == BodyPartType.Leg)
            Assert.That(SEntMan.GetComponent<SurgicalBodyComponent>(body).LegEntities, counts ? Has.Member(part) : Has.No.Member(part));
    }

    private static void AssertAttached(RecordingShell shell, EntityUid body, EntityUid part)
    {
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(shell.Lines, Has.One.StartsWith("Attached part"));
        Assert.That(LimbTestAccess.BodyOf(shell.EntMan, part), Is.EqualTo(body));
    }

    private List<BodyPartType> Limbs(EntityUid body)
    {
        return Body.GetBodyChildren(body).Select(limb => limb.Component.PartType).Order().ToList();
    }

    private List<string> HandNames(EntityUid body)
    {
        return SEntMan.GetComponent<HandsComponent>(body).Hands.Keys.ToList();
    }

    private RecordingShell Run(EntityUid body, EntityUid part)
    {
        var shell = new RecordingShell(_console, SEntMan);
        string[] args = [SEntMan.GetNetEntity(body).ToString(), SEntMan.GetNetEntity(part).ToString()];
        _console.AvailableCommands["attachbodypart"].Execute(shell, $"attachbodypart {string.Join(' ', args)}", args);
        return shell;
    }

    private sealed class RecordingShell(IConsoleHost host, IEntityManager entMan) : IConsoleShell
    {
        public readonly List<string> Lines = new();
        public readonly List<string> Errors = new();
        public readonly IEntityManager EntMan = entMan;

        public IConsoleHost ConsoleHost => host;
        public bool IsLocal => true;
        public bool IsServer => true;
        public ICommonSession? Player => null;

        public void ExecuteCommand(string command) => host.ExecuteCommand(null, command);
        public void RemoteExecuteCommand(string command) { }
        public void WriteLine(string text) => Lines.Add(text);
        public void WriteLine(FormattedMessage message) => Lines.Add(message.ToString());
        public void WriteError(string text) => Errors.Add(text);
        public void Clear() { }
    }
}
