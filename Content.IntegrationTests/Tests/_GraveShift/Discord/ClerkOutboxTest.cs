// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Server._GraveShift.Discord;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// The queues for everything that the Discord bot sends by itself.
/// </summary>
[TestOf(typeof(ClerkOutbox))]
public sealed class ClerkOutboxTest : ClerkTest
{
    private const ulong Channel = 3001;
    private const ulong Second = 3002;

    public override async Task DoSetup()
    {
        await base.DoSetup();

        // The bot has posted its messages with buttons. Only what a test sends counts.
        Discord.Calls.Clear();
    }

    private int Calls(string method) => Discord.Calls.Count(c => c == method);

    private async Task<T> Post<T>(Func<ClerkOutbox, T> work)
    {
        T result = default!;
        await Server.WaitPost(() => result = work(Clerk.Outbox));
        return result;
    }

    private async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 2000 && !done(); i++)
        {
            await Server.WaitRunTicks(1);
            await Task.Delay(1);
        }

        Assert.That(done(), "It took too long.");
    }

    /// <summary>
    /// Every try to send fails like this until it is taken back.
    /// </summary>
    private void Break(ClerkErrorKind kind, string method = nameof(IClerkDiscord.Send))
    {
        Discord.Fail = called => called == method ? new ClerkException(kind, "Not now.") : null;
    }

    [Test]
    [Description("Many posts keep their order, and a slow channel holds up no other one.")]
    public async Task KeepsOrder()
    {
        var gate = new TaskCompletionSource();
        var first = true;
        Discord.Wait = method =>
        {
            if (method != nameof(IClerkDiscord.Send) || !first)
                return Task.CompletedTask;

            first = false;
            return gate.Task;
        };

        await Post(outbox => outbox.Send(Channel, new ClerkPost("0")));
        await Until(() => Calls(nameof(IClerkDiscord.Send)) == 1);
        await Post(outbox => Enumerable.Range(1, 200).Select(i => outbox.Send(Channel, new ClerkPost(i.ToString()))).ToList());
        var other = await Post(outbox => outbox.Send(Second, new ClerkPost("other")));
        await Until(() => other.IsCompleted);
        Assert.That(Sent(Channel), Is.Empty);
        Assert.That(Clerk.Outbox.Waiting, Is.EqualTo(201));

        gate.SetResult();
        await Settle();
        Assert.That(Sent(Channel).Select(m => m.Post.Text), Is.EqualTo(Enumerable.Range(0, 201).Select(i => i.ToString())));
        Assert.That(Clerk.Outbox.Waiting, Is.Zero);
    }

    [Test]
    [Description("What could not be sent is tried again after 2, 8 and 30 seconds, and what must arrive once a minute after that.")]
    public async Task TriesAgain()
    {
        Break(ClerkErrorKind.Unreachable);
        var normal = await Post(outbox => outbox.Send(Channel, new ClerkPost("normal")));
        var behind = await Post(outbox => outbox.Send(Channel, new ClerkPost("behind it")));
        var stubborn = await Post(outbox => outbox.Send(Second, new ClerkPost("stubborn"), ClerkPatience.UntilItWorks));
        await Settle();
        Assert.That(Calls(nameof(IClerkDiscord.Send)), Is.EqualTo(2));

        var expected = 2;
        foreach (var seconds in new[] { 2, 8, 30 })
        {
            await Pass(TimeSpan.FromSeconds(seconds - 1));
            Assert.That(Calls(nameof(IClerkDiscord.Send)), Is.EqualTo(expected), "It was too early.");
            Assert.That(normal.IsCompleted, Is.False);
            await Pass(TimeSpan.FromSeconds(1));
            expected += seconds == 30 ? 3 : 2; // The last time, the one behind it gets its first try.
            Assert.That(Calls(nameof(IClerkDiscord.Send)), Is.EqualTo(expected));
        }

        Assert.That(normal.Exception?.InnerException, Is.TypeOf<ClerkException>());
        Assert.That(stubborn.IsCompleted, Is.False);

        Discord.Fail = null;
        await Pass(TimeSpan.FromSeconds(60));
        Assert.That(behind.IsCompletedSuccessfully);
        Assert.That(stubborn.IsCompletedSuccessfully);
        Assert.That(Sent(Second).Single().Nonce, Has.Length.InRange(1, 25), "Discord recognises a repeated post by its nonce.");
    }

    [Test]
    [Description("If a post arrived and only the answer got lost, it is tried again but appears only once. Private messages too.")]
    public async Task LostAnswer()
    {
        Discord.FailAfter = method => method is nameof(IClerkDiscord.Send) or nameof(IClerkDiscord.SendPrivate)
            ? new ClerkException(ClerkErrorKind.Unreachable, "The answer is lost.")
            : null;
        var post = await Post(outbox => outbox.Send(Channel, new ClerkPost("x")));
        var message = await Post(outbox => outbox.SendPrivate(PlayerDiscord, new ClerkPost("x")));
        await Settle();
        Assert.That(post.IsCompleted || message.IsCompleted, Is.False);

        Discord.FailAfter = null;
        await Pass(TimeSpan.FromSeconds(2));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(post.IsCompletedSuccessfully && message.IsCompletedSuccessfully);
            Assert.That(Calls(nameof(IClerkDiscord.Send)), Is.EqualTo(2));
            Assert.That(Calls(nameof(IClerkDiscord.SendPrivate)), Is.EqualTo(2));
            Assert.That(Sent(Channel), Has.Count.EqualTo(1));
            Assert.That(SentPrivately(PlayerDiscord), Has.Count.EqualTo(1));
        }
    }

    [Test]
    [Description("What Discord refuses is not tried again.")]
    public async Task GivesUp()
    {
        foreach (var kind in new[] { ClerkErrorKind.Gone, ClerkErrorKind.Forbidden, ClerkErrorKind.Rejected })
        {
            Break(kind);
            var post = await Post(outbox => outbox.Send(Channel, new ClerkPost("x"), ClerkPatience.UntilItWorks));
            await Settle();
            Assert.That((post.Exception?.InnerException as ClerkException)?.Kind, Is.EqualTo(kind));
        }

        Assert.That(Calls(nameof(IClerkDiscord.Send)), Is.EqualTo(3));
    }

    [Test]
    [Description("Only the newest state of a message is sent, and a newer one does not overtake what is under way.")]
    public async Task JoinsEdits()
    {
        var id = await (await Post(outbox => outbox.Send(Channel, new ClerkPost("1"))));
        await Settle();
        await ChangeState(ClerkState.Connecting);
        var tasks = await Post(outbox => new[] { "2", "3", "4" }.Select(t => outbox.Edit(Channel, id, new ClerkPost(t))).ToList());
        await Settle();
        Assert.That(tasks.Any(t => t.IsCompleted), Is.False);

        await ChangeState(ClerkState.Ready);
        Assert.That(tasks.All(t => t.IsCompletedSuccessfully));
        Assert.That(Sent(Channel).Single().Versions.Select(v => v.Text), Is.EqualTo(new[] { "1", "4" }));
    }

    [Test]
    [Description("Without a connection some work waits and some is dropped. Without a bot nothing waits.")]
    public async Task Offline()
    {
        await ChangeState(ClerkState.Connecting);
        var waits = await Post(outbox => outbox.Send(Channel, new ClerkPost("waits")));
        var dropped = await Post(outbox => outbox.Send(Channel, new ClerkPost("dropped"), ClerkPatience.DropWhileOffline));
        var role = await Post(outbox => outbox.SetRole(PlayerDiscord, 1, true, "test"));
        var taken = await Post(outbox => outbox.Send(Second, new ClerkPost("taken back")));
        await Post(outbox =>
        {
            outbox.Drop(Second);
            return true;
        });
        await Pass(TimeSpan.FromHours(1));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(waits.IsCompleted, Is.False);
            Assert.That(dropped.IsCanceled);
            Assert.That(role.IsCanceled);
            Assert.That(taken.IsCanceled);
        }

        await ChangeState(ClerkState.Ready);
        Assert.That(Sent(Channel).Single().Post.Text, Is.EqualTo("waits"));
        Assert.That(Sent(Second), Is.Empty);

        await ChangeState(ClerkState.Connecting);
        waits = await Post(outbox => outbox.Send(Channel, new ClerkPost("too late"), ClerkPatience.UntilItWorks));
        await ChangeState(ClerkState.Refused);
        Assert.That(waits.IsCanceled);
        Assert.That((await Post(outbox => outbox.Send(Channel, new ClerkPost("much too late")))).IsCanceled);
        Assert.That(Clerk.Outbox.Waiting, Is.Zero);
    }

    [Test]
    [Description("New posts can be dropped alone. What takes something away goes on.")]
    public async Task DropsPosts()
    {
        var id = await await Post(outbox => outbox.Send(Channel, new ClerkPost("1")));
        Break(ClerkErrorKind.Unreachable);
        var tried = await Post(outbox => outbox.Send(Channel, new ClerkPost("tried")));
        await Settle();
        var behind = await Post(outbox => outbox.Send(Channel, new ClerkPost("behind it")));
        var deleted = await Post(outbox => outbox.Delete(Channel, id));
        await Post(outbox =>
        {
            outbox.DropPosts(Channel);
            return true;
        });
        Discord.Fail = null;
        await Pass(TimeSpan.FromMinutes(1));
        Assert.That(tried.IsCanceled && behind.IsCanceled);
        Assert.That(deleted.IsCompletedSuccessfully);
        Assert.That(Sent(Channel), Is.Empty);
    }

    [TestCase(true)]
    [TestCase(false)]
    [Description("The pause after a failed post ends when the post is dropped. What is handed in right after that does not wait.")]
    public async Task NoPauseAfterDropping(bool onlyPosts)
    {
        var id = await await Post(outbox => outbox.Send(Channel, new ClerkPost("1")));
        Break(ClerkErrorKind.Unreachable);
        await Post(outbox => outbox.Send(Channel, new ClerkPost("tried")));
        await Settle();
        Discord.Fail = null;
        var deleted = await Post(outbox =>
        {
            if (onlyPosts)
                outbox.DropPosts(Channel);
            else
                outbox.Drop(Channel);
            return outbox.Delete(Channel, id);
        });

        // The clock stands still.
        await Settle();
        Assert.That(deleted.IsCompletedSuccessfully);
        Assert.That(Sent(Channel), Is.Empty);
    }

    [Test]
    [Description("Roles change once a second, and private messages go out every two seconds.")]
    public async Task Pace()
    {
        Discord.Roles.Add(new FakeRole { Id = 7, Name = "Seven", Position = 1 });
        Discord.NoPrivate.Add(Stranger);
        await Post(outbox => new List<Task>
        {
            outbox.SetRole(PlayerDiscord, 7, true, "test"),
            outbox.SetRole(Stranger, 7, true, "test"),
        });
        var messages = await Post(outbox => new[] { Stranger, PlayerDiscord }.Select(u => outbox.SendPrivate(u, new ClerkPost("x"))).ToList());
        await Settle();
        Assert.That(Discord.Members[PlayerDiscord].Roles, Does.Contain(7ul));
        Assert.That(Discord.Members[Stranger].Roles, Is.Empty);
        Assert.That(messages[0].IsCompletedSuccessfully);
        Assert.That(await messages[0], Is.False, "This person takes no messages.");

        await Pass(TimeSpan.FromSeconds(1));
        Assert.That(Discord.Members[Stranger].Roles, Does.Contain(7ul));
        Assert.That(SentPrivately(PlayerDiscord), Is.Empty);

        await Pass(TimeSpan.FromSeconds(1));
        Assert.That(SentPrivately(PlayerDiscord), Has.Count.EqualTo(1));
    }
}
