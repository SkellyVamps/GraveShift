// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.IntegrationTests.Fixtures;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Prototypes;

/// <summary>
/// Checks that the files in Resources/Prototypes/_GraveShift/Partial add to the prototypes they name.
/// </summary>
public sealed class PartialPrototypesTest : GameTest
{
    /// <summary>
    /// The addition must reach the prototype itself and everything made from it, for the server and for the client,
    /// and must leave the rest of the prototype alone.
    /// </summary>
    [Test]
    [TestCase("RadioHandheld", "RadioHandheldSecurity")]
    [TestCase("BaseIntercom", "Intercom")]
    public async Task AdditionsReachChildren(string original, string child)
    {
        await Server.WaitAssertion(() => Check(SProtoMan, SEntMan.ComponentFactory));
        await Client.WaitAssertion(() => Check(CProtoMan, CEntMan.ComponentFactory));

        void Check(IPrototypeManager prototypes, IComponentFactory components)
        {
            Assert.That(prototypes.HasIndex<EntityPrototype>(child));

            var changed = prototypes.EnumeratePrototypes<EntityPrototype>()
                .Where(p => p.ID == original
                            || prototypes.EnumerateAllParents<EntityPrototype>(p.ID).Any(parent => parent.id == original))
                .ToList();

            Assert.Multiple(() =>
            {
                Assert.That(changed.Select(p => p.ID), Does.Contain(child));
                foreach (var prototype in changed)
                {
                    Assert.That(prototype.HasComp<VoiceRadioDeviceComponent>(components), prototype.ID);
                    Assert.That(prototype.Components, Does.ContainKey("TelecomExempt"), prototype.ID);
                    Assert.That(prototype.Name, Is.Not.Empty, prototype.ID);
                }
            });
        }
    }
}
