// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using Content.Goobstation.Server._GraveShift.Discord.Rounds;
using Content.Shared.GameTicking;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// What the bot does on Discord in each state of a round.
/// </summary>
[TestFixture]
[TestOf(typeof(RoundPlan))]
public sealed class RoundPlanTest
{
    private static readonly DateTimeOffset Now = new(2026, 7, 10, 21, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan PingPause = TimeSpan.FromMinutes(30);

    private static readonly RoundSnapshot Lobby =
        new(7, GameRunLevel.PreRoundLobby, 3, null, TimeSpan.Zero, "Light roleplay", null, false);

    private static readonly RoundSnapshot Running =
        new(7, GameRunLevel.InRound, 3, "Box", TimeSpan.FromMinutes(5), "Light roleplay", "Green", false);

    private static readonly RoundSnapshot Over = Running with { Level = GameRunLevel.PostRound, Alert = null };

    /// <summary>
    /// Everything on Discord is as this state wants it, and was changed just now.
    /// </summary>
    private static RoundSent Fits(RoundSnapshot shown)
    {
        return new RoundSent(shown,
            Now,
            HasThread: true,
            Locked: shown.Level == GameRunLevel.InRound,
            Summary: shown.Level == GameRunLevel.PostRound,
            Started: shown.Level != GameRunLevel.PreRoundLobby);
    }

    private static List<RoundStep> Next(RoundSnapshot now, RoundSent sent, TimeSpan later = default, DateTimeOffset? lastPing = null)
    {
        return RoundPlan.Next(now, sent, Now + later, lastPing, PingPause);
    }

    [Test]
    [Description("The bot arrives in any state of a round. Only a lobby pings, and a running round gets a locked thread.")]
    public void Arrives()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Next(Lobby, RoundSent.Nothing), Is.EqualTo(new[] { RoundStep.Post, RoundStep.Ping, RoundStep.OpenThread }));
            Assert.That(Next(Running, RoundSent.Nothing), Is.EqualTo(new[] { RoundStep.Post, RoundStep.OpenThread, RoundStep.Lock }));
            Assert.That(Next(Over, RoundSent.Nothing), Is.EqualTo(new[] { RoundStep.Post, RoundStep.OpenThread, RoundStep.Summary }));
            Assert.That(Next(Lobby with { Round = 0 }, RoundSent.Nothing), Is.Empty, "The server has not counted a round yet.");
        }
    }

    [Test]
    [Description("Nothing happens as long as everything fits.")]
    public void NothingToDo()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var state in new[] { Lobby, Running, Over })
            {
                Assert.That(Next(state, Fits(state), TimeSpan.FromHours(1)), Is.Empty, state.Level.ToString());
            }
        }
    }

    [Test]
    [Description("The thread is locked and opened at once, before anything else, and the summary comes behind it.")]
    public void ThreadComesFirst()
    {
        var later = TimeSpan.FromMinutes(1);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Next(Running, Fits(Lobby) with { Started = true }), Is.EqualTo(new[] { RoundStep.Lock }));
            Assert.That(Next(Running, Fits(Lobby) with { Started = true }, later), Is.EqualTo(new[] { RoundStep.Lock, RoundStep.Edit }));
            Assert.That(Next(Over, Fits(Running), later), Is.EqualTo(new[] { RoundStep.Unlock, RoundStep.Summary, RoundStep.Edit }));
        }
    }

    [TestCase(29, false)]
    [TestCase(30, true)]
    public void PingHasAPause(int minutes, bool pings)
    {
        var steps = Next(Lobby, RoundSent.Nothing, lastPing: Now - TimeSpan.FromMinutes(minutes));
        Assert.That(steps.Contains(RoundStep.Ping), Is.EqualTo(pings));
    }

    [Test]
    [Description("When a lobby opens, its number comes a moment later. Until then everything stays, then the old message ends first.")]
    public void NewLobby()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Next(Lobby, Fits(Over), TimeSpan.FromHours(1)), Is.Empty);
            Assert.That(Next(Lobby with { Round = 8 }, Fits(Over)),
                Is.EqualTo(new[] { RoundStep.Close, RoundStep.Post, RoundStep.Ping, RoundStep.OpenThread }));
            Assert.That(Next(Running with { Round = 8 }, Fits(Running)),
                Is.EqualTo(new[] { RoundStep.Close, RoundStep.Post, RoundStep.OpenThread, RoundStep.Lock }),
                "A server without a lobby.");
        }
    }

    [Test]
    [Description("A round that never began uses up a number. Its message and thread go on with the next one, without a ping.")]
    public void FailedStart()
    {
        var next = Lobby with { Round = 8 };
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Next(next, Fits(Lobby)), Is.Empty, "The message was changed just now.");
            Assert.That(Next(next, Fits(Lobby), RoundPlan.EditPause), Is.EqualTo(new[] { RoundStep.Edit }));
            Assert.That(Next(Running with { Round = 8 }, Fits(Lobby)), Is.EqualTo(new[] { RoundStep.Lock }));
        }
    }

    [Test]
    [Description("A change is shown after 20 seconds at the earliest, and after a minute if only the clock has moved.")]
    public void EditsHaveAPause()
    {
        var sent = Fits(Running);
        var moved = Running with { Time = Running.Time + TimeSpan.FromMinutes(1) };
        var second = TimeSpan.FromSeconds(1);
        using (Assert.EnterMultipleScope())
        {
            foreach (var change in new[] { Running with { Players = 4 }, Running with { Alert = "Red" }, Running with { Paused = true } })
            {
                Assert.That(Next(change, sent, RoundPlan.EditPause - second), Is.Empty);
                Assert.That(Next(change, sent, RoundPlan.EditPause), Is.EqualTo(new[] { RoundStep.Edit }));
            }

            Assert.That(Next(moved, sent, RoundPlan.ClockPause - second), Is.Empty);
            Assert.That(Next(moved, sent, RoundPlan.ClockPause), Is.EqualTo(new[] { RoundStep.Edit }));
            Assert.That(Next(Running with { Time = Running.Time + second }, sent, TimeSpan.FromHours(1)), Is.Empty,
                "The message only shows minutes.");
        }
    }
}
