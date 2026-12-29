// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Appeals;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Server._GraveShift.Discord;
using Content.Shared.Administration;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// What the parts of the ban appeals share.
/// </summary>
[TestOf(typeof(ClerkAppealSystem))]
public sealed class ClerkAppealCoreTest : ClerkAppealTest
{
    protected override bool AppealsOn => false;

    [Test]
    [Description("Appeals need all three channels.")]
    public async Task NeedsAllChannels()
    {
        async Task<bool> IsOn()
        {
            var on = false;
            await Server.WaitPost(() => on = Appeals.IsOn);
            return on;
        }

        Assert.That(await IsOn(), Is.False);
        await Set(ClerkCVars.AppealChannel, AppealChannel.ToString());
        await Set(ClerkCVars.AppealForum, AppealForum.ToString());
        Assert.That(await IsOn(), Is.False);
        await Set(ClerkCVars.AppealStaffChannel, AppealStaffChannel.ToString());
        Assert.That(await IsOn());
        await Settle();
        Assert.That(Sent(StaffLogChannel).Select(m => m.Post.Text), Has.None.Contains("appeal"), "All three channels are fine.");
    }

    [Test]
    [Description("A message with buttons can wait for more than its channel.")]
    public async Task PanelWaits()
    {
        var wanted = false;
        await Server.WaitPost(() =>
        {
            Clerk.AddChannel(ClerkCVars.AppealChannel, ClerkPermissions.SendMessages, "the test");
            Clerk.AddPanel("appeal-core-test", ClerkCVars.AppealChannel, () => new ClerkPost("The test panel."), () => wanted);
        });
        await Set(ClerkCVars.AppealChannel, AppealChannel.ToString());
        await Settle();
        Assert.That(Sent(AppealChannel).Select(m => m.Post.Text), Has.None.EqualTo("The test panel."));

        wanted = true;
        await Set(ClerkCVars.AppealForum, AppealForum.ToString());
        await Settle();
        Assert.That(Sent(AppealChannel).Select(m => m.Post.Text), Has.One.EqualTo("The test panel."));
    }

    [Test]
    [Description("A form can act at once, but the right and the limit count all the same.")]
    public async Task ActionWithoutCard()
    {
        var done = 0;
        await SetRights(AdminFlags.Ban);
        await LinkPlayer();
        await Set(ClerkCVars.StaffUnbansPerHour, 1);
        await Server.WaitPost(() => Clerk.AddButton("appeal-core-test",
            call => Clerk.Actions.DoNow(call,
                new ClerkAction(string.Empty, "acts at once", _ =>
                {
                    done++;
                    return Task.FromResult(new ClerkOutcome("Done."));
                }) { Counts = Content.Server.Database.DiscordActionKind.Unban }),
            new ClerkRoute { Need = AdminFlags.Ban, StaffAction = true }));

        var id = ClerkId.Make("appeal-core-test");
        Assert.That((await Click(PlayerDiscord, id, AppealStaffChannel)).Text, Is.EqualTo("Done."));
        Assert.That((await Click(PlayerDiscord, id, AppealStaffChannel)).Text, Is.Not.EqualTo("Done."), "The limit.");
        await SetRights(AdminFlags.Admin);
        Assert.That((await Click(PlayerDiscord, id, AppealStaffChannel)).Text, Does.Contain("Ban"));
        Assert.That(done, Is.EqualTo(1));
        Assert.That(Sent(StaffLogChannel).Select(m => m.Post.Text), Has.Some.Contains("acts at once"));
    }
}
