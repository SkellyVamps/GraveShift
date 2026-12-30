// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Numerics;
using Content.Goobstation.Server.Changeling;
using Content.Goobstation.Shared.Changeling.Components;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Camera;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.Antagonists;

/// <summary>
/// Whose screen the changeling's screech shakes, and which sounds its abilities make.
/// </summary>
[TestOf(typeof(ChangelingSystem))]
public sealed class ChangelingScreechTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private ChangelingSystem Changelings => SEntMan.System<ChangelingSystem>();

    /// <summary>
    /// Runs until the player's screen shakes, or for a second.
    /// </summary>
    private async Task<bool> Shakes()
    {
        var shakes = false;
        for (var i = 0; i < 30 && !shakes; i++)
        {
            await RunTicks(1);
            await Client.WaitPost(() => shakes = CEntMan.GetComponent<CameraRecoilComponent>(CPlayer).CurrentKick != Vector2.Zero);
        }

        return shakes;
    }

    [Test]
    [Description("The screech shakes the screen of a player nearby.")]
    public async Task VictimShakes()
    {
        await Server.WaitPost(() =>
        {
            var changeling = SSpawnAtPosition("MobHuman", SEntMan.GetCoordinates(TargetCoords));
            Changelings.DoScreech(changeling, new ChangelingIdentityComponent());
        });

        Assert.That(await Shakes(), Is.True);
    }

    [Test]
    [Description("The screech does not shake the screen of the changeling.")]
    public async Task ChangelingDoesNotShake()
    {
        await Server.WaitPost(() => Changelings.DoScreech(SPlayer, new ChangelingIdentityComponent()));

        Assert.That(await Shakes(), Is.False);
    }

    [Test]
    [Description("Every sound of the pool can play.")]
    public async Task WholePoolPlays()
    {
        await Server.WaitAssertion(() =>
        {
            var comp = new ChangelingIdentityComponent();
            for (var i = 0; i < 100; i++)
            {
                Changelings.PlayMeatySound(SPlayer, comp);
            }

            var played = new HashSet<string>();
            var query = SEntMan.EntityQueryEnumerator<AudioComponent>();
            while (query.MoveNext(out _, out var audio))
            {
                played.Add(audio.FileName);
            }

            Assert.That(played, Is.SupersetOf(new[] { "/Audio/Effects/gib1.ogg", "/Audio/Effects/gib2.ogg", "/Audio/Effects/gib3.ogg" }));
        });
    }
}
