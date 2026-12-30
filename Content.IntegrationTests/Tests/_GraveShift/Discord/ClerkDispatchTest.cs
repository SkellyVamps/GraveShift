// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Server._GraveShift.Discord;
using Content.Shared.CCVar;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// The way of commands, buttons and forms through the core of the Discord bot.
/// </summary>
[TestOf(typeof(ClerkSystem))]
public sealed class ClerkDispatchTest : ClerkTest
{
    // The features added here can't be taken away again, so the server is thrown away.
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Fresh = true,
        Destructive = true,
    };

    [Test]
    [Description("A command gets a private acknowledgement at once, and its handler runs on the main thread.")]
    public async Task CommandReachesHandler()
    {
        var onMainThread = false;
        await Server.WaitPost(() => Clerk.AddCommand(new ClerkCommand("test hello", "Says hello."), async call =>
        {
            await Task.Yield();
            onMainThread = System.Threading.Thread.CurrentThread == ServerThread;
            await call.Answer($"Hello, {call.Text("name")}.");
        }));

        var answer = await Command(Stranger, "test hello", ("name", " Alice "));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Acknowledged, Is.EqualTo(ClerkAck.Private));
            Assert.That(answer.Text, Is.EqualTo("Hello, Alice."));
            Assert.That(onMainThread);
        }

        Discord.Interact(answer);
        await Settle();
        Assert.That(answer.Answers, Has.Count.EqualTo(1), "Discord can send the same interaction twice.");
    }

    [Test]
    [Description("A button opens a form at once, and the form comes back with the argument of the button.")]
    public async Task ButtonOpensForm()
    {
        ClerkCall? sent = null;
        await Server.WaitPost(() =>
        {
            Clerk.AddButton("test-open", null, new ClerkRoute { Form = "test-form" });
            Clerk.AddForm("test-form", new ClerkForm("", "Title", [new ClerkFormField("why", "Why?")]), call =>
            {
                sent = call;
                return call.Answer("Thank you.");
            });
        });

        var click = await Click(Stranger, ClerkId.Make("test-open", "12"));
        Assert.That(click.Acknowledged, Is.Null, "Discord takes no form after an acknowledgement.");

        var form = await Submit(click, ("why", "Because."));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(form.Text, Is.EqualTo("Thank you."));
            Assert.That(sent?.Argument, Is.EqualTo("12"));
            Assert.That(sent?.Text("why"), Is.EqualTo("Because."));
        }
    }

    [Test]
    [Description("Ids that the bot has not made get a polite refusal.")]
    [TestCase("something else")]
    [TestCase("nc:")]
    [TestCase("nc:no-such-route:1")]
    [TestCase("nc:Test:1")]
    public async Task ForgedIds(string id)
    {
        foreach (var answer in new[] { await Click(Stranger, id), await Submit(Stranger, id, OtherChannel) })
        {
            Assert.That(answer.Acknowledged, Is.EqualTo(ClerkAck.Private));
            Assert.That(answer.Text, Is.EqualTo("I have no form for that."));
        }
    }

    [Test]
    [Description("Commands for staff only work in the staff channels.")]
    public async Task StaffChannelOnly()
    {
        await Server.WaitPost(() => Clerk.AddCommand(new ClerkCommand("test", "Test."),
            call => call.Answer("Done."),
            new ClerkRoute { StaffChannelOnly = true }));

        Assert.That((await CommandIn(Stranger, OtherChannel, "test")).Text, Does.StartWith("Not in here."));
        Assert.That((await CommandIn(Stranger, StaffChannel, "test")).Text, Is.EqualTo("Done."));
    }

    [Test]
    [Description("The commands are registered once, features hear of each connection, and others step in only after a while.")]
    public async Task Connection()
    {
        var states = new List<ClerkState>();
        var ready = 0;
        var beats = 0;
        await Server.WaitPost(() =>
        {
            Clerk.StateChanged += states.Add;
            Clerk.BecameReady += () =>
            {
                ready++;
                return Task.CompletedTask;
            };
            Clerk.Heartbeat += () =>
            {
                beats++;
                return Task.CompletedTask;
            };
        });
        Assert.That(Discord.Calls.Count(c => c == nameof(IClerkDiscord.RegisterCommands)), Is.EqualTo(1));

        await ChangeState(ClerkState.Connecting);
        await Pass(TimeSpan.FromSeconds(59));
        Assert.That(Clerk.IsAway, Is.False);
        await Pass(TimeSpan.FromSeconds(1));
        Assert.That(Clerk.IsAway);

        await ChangeState(ClerkState.Ready);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Clerk.IsAway, Is.False);
            Assert.That(states, Is.EqualTo(new[] { ClerkState.Connecting, ClerkState.Ready }));
            Assert.That(ready, Is.EqualTo(1));
            Assert.That(beats, Is.EqualTo(2));
            Assert.That(Discord.Calls.Count(c => c == nameof(IClerkDiscord.RegisterCommands)), Is.EqualTo(1));
        }
    }

    [Test]
    [Description("If the connection breaks while the channels are still being checked, features are only called after the next login.")]
    public async Task ConnectionBreaksEarly()
    {
        var whenCalled = new List<ClerkState>();
        await Server.WaitPost(() => Clerk.BecameReady += () =>
        {
            whenCalled.Add(Discord.State);
            return Task.CompletedTask;
        });

        var gate = new TaskCompletionSource();
        Discord.Wait = method => method == nameof(IClerkDiscord.CheckChannel) ? gate.Task : Task.CompletedTask;
        Discord.SetState(ClerkState.Ready);
        await Server.WaitRunTicks(2);
        Discord.SetState(ClerkState.Connecting);
        await Server.WaitRunTicks(2);
        gate.SetResult();
        Discord.Wait = null;
        await Settle();
        Assert.That(whenCalled, Is.Empty);

        await ChangeState(ClerkState.Ready);
        Assert.That(whenCalled, Is.EqualTo(new[] { ClerkState.Ready }));
    }

    [Test]
    [Description("Without a token there is no bot.")]
    public async Task NoToken()
    {
        await Server.WaitPost(() =>
        {
            Assert.That(Server.CfgMan.GetCVar(CCVars.DiscordToken), Is.Empty);
            Clerk.UseDiscord(Server.ResolveDependency<IClerkDiscord>());
        });
        await Settle();

        Assert.That(Clerk.State, Is.EqualTo(ClerkState.Off));
        Assert.That(Clerk.IsAway);
        var timer = typeof(ClerkSystem).GetField("_timer", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Assert.That(timer.GetValue(Clerk), Is.Null);

        // Nothing piles up. What happens to players is in ClerkLinkTest.
        await Server.WaitAssertion(() =>
        {
            Assert.That(Clerk.Outbox.Send(OtherChannel, new ClerkPost("x")).IsCanceled);
            Assert.That(Clerk.Outbox.Send(OtherChannel, new ClerkPost("x"), ClerkPatience.UntilItWorks).IsCanceled);
            Assert.That(Clerk.Outbox.SetRole(Stranger, 1, true, "x").IsCanceled);
            Assert.That(Clerk.Outbox.SendPrivate(Stranger, new ClerkPost("x")).IsCanceled);
            Assert.That(Clerk.Outbox.Waiting, Is.Zero);
        });
    }
}
