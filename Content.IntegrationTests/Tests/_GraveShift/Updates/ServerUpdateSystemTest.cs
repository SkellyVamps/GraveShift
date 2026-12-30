// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Content.Goobstation.Common._GraveShift.Updates;
using Content.Goobstation.Server._GraveShift.Updates;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Database;
using Content.Shared.Administration;
using Moq;
using Robust.Server.Player;
using Robust.Shared.Console;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._GraveShift.Updates;

/// <summary>
/// An update from the release to the running version, and everything that can come in between.
/// </summary>
[TestOf(typeof(ServerUpdateSystem))]
public sealed class ServerUpdateSystemTest : UpdateSystemTest
{
    [SidedDependency(Side.Server)] private readonly IConsoleHost _console = default!;

    [Test]
    public async Task FromReleaseToRunning()
    {
        Publish(new UpdateVersion(40));
        Publish(Running);
        Publish(Next);
        await Boot();
        await Wait(11);
        Assert.That(Found.Select(r => (r.Version, r.CanInstall)), Is.EqualTo(new[] { (Next, true) }), "Once for each newer one.");
        Assert.That(Report(Next).Step, Is.EqualTo(UpdateStep.New));
        Assert.That(Report(Next).Changes.Select(c => c.Message), Is.EqualTo(new[] { "Change number 42." }));
        Assert.That(Report(Next).Database?.Kind, Is.EqualTo(DatabaseChangeKind.None));
        Assert.That(await EndRound(), Is.False, "Nobody has approved it.");

        Host.Done.Clear();
        Assert.That((await Install(Next)).Done);
        AssertReady(Next);
        Assert.That(Host.Done, Is.EqualTo(new[] { "approvals", "approvals", "fetch graveshift-42", "approvals", "order graveshift-42" }));
        Assert.That(Host.Requests.Single().Keep, Is.SupersetOf(new[] { Running, Next }));
        Assert.That(Host.Order, Is.EqualTo(new UpdateOrder(Next, ReleaseMaker.Sum(42), new string('c', 64), new string('d', 64), 0, Host.Order!.Made, null)));
        Assert.That(ApprovalRules.Read(Host.Approvals!)!.Spent?.Version, Is.EqualTo(Next));
        Assert.That(Heard, Is.EqualTo(new[] { Text("server-update-ready") }));
        Assert.That((await Install(Next)).Done, Is.False, "It is approved already.");

        await Wait(3);
        AssertReady(Next);
        Assert.That(await EndRound());
        Assert.That(File.ReadAllText(Host.Folder.At("update/leaving")), Is.EqualTo("update graveshift-42\n"));
        Assert.That(Report(Next).Step, Is.EqualTo(UpdateStep.Installing));
        var tooLate = await Cancel();
        Assert.That((tooLate.Done, tooLate.Text), Is.EqualTo((false, Text("server-update-too-late"))));
        Assert.That(Host.Order, Is.Not.Null);

        Host.RunScript();
        Host.Done.Clear();
        await Boot();
        Assert.That(Report(Next).Step, Is.EqualTo(UpdateStep.OnTrial));
        Assert.That(Report(Next).Approval?.Stage, Is.EqualTo(ApprovalStage.Installed));
        Assert.That(Staff.Last(), Does.Contain("graveshift-42").And.Contain("panel"));
        await Wait(3);
        AssertNoOrder();
        Assert.That(await EndRound(), Is.False);
        Assert.That(Host.Done, Has.None.StartsWith("fetch"));
    }

    [Test]
    [Description("The program is killed at each stage. An approval goes on, but is never used twice.")]
    public async Task RestartAtEachStage()
    {
        Publish(Next);
        await Boot();
        var gate = new TaskCompletionSource();
        Host.Wait = gate.Task;
        Assert.That((await Install(Next, rest: false)).Done);
        Assert.That(Report(Next).Step, Is.EqualTo(UpdateStep.Downloading));
        Host.Progress = new FetchProgress(150_000_000, false);
        await Step(TimeSpan.FromSeconds(5), rest: false);
        Assert.That(Report(Next).Percent, Is.EqualTo(50));
        AssertNoOrder();

        Host.Wait = Task.CompletedTask;
        await Boot();
        AssertReady(Next);

        // A crash, or Restart in the panel: it goes in at that start.
        Host.RunScript();
        await Boot();
        Assert.That(Report(Next).Approval?.Stage, Is.EqualTo(ApprovalStage.Installed));

        // The files of the order got lost.
        Publish(Later);
        Assert.That((await Install(Later, sure: true)).Done, Is.False, "It has just started.");
        await Wait(10);
        Assert.That((await Install(Later)).Done, Is.False, "This needs the second confirmation.");
        Assert.That((await Install(Later, sure: true)).Done);
        AssertReady(Later);
        Host.DeleteOrder();
        await Boot();
        Assert.That(Report(Later).Step, Is.EqualTo(UpdateStep.Interrupted));
        await Wait(3);
        AssertNoOrder();
    }

    [Test]
    [Description("An order that the script has left is checked anew, and one without an approval is deleted.")]
    public async Task OrderAtTheStart([Values] bool approved)
    {
        await MakeReady();
        if (!approved)
            Host.Approvals = "{ damaged";
        Host.Done.Clear();
        await Boot();
        Assert.That(Host.Done, Does.Contain("delete order"));
        if (approved)
        {
            AssertReady(Next);
            return;
        }

        AssertNoOrder();
        Assert.That(Staff, Does.Contain(Text("server-update-notice-damaged")));
        Assert.That(Report(Next).Step, Is.EqualTo(UpdateStep.New));
    }

    [Test]
    [Description("Cancelled, approved again and installed: staff are told once what became of it.")]
    public async Task CancelledAndApprovedAgain()
    {
        await MakeReady();
        Assert.That((await Cancel()).Done);
        AssertNoOrder();
        Assert.That((await Install(Next)).Done);
        AssertReady(Next);
        Host.RunScript();
        await Boot();
        var text = Loc.GetString("server-update-notice-result", ("version", Next.ToString()), ("text", Text("server-update-step-trial")));
        Assert.That(Staff.Count(t => t == text), Is.EqualTo(1));
    }

    [Test]
    public async Task NotInstalledByTheScript()
    {
        await MakeReady();
        Host.RunScript("copy");
        await Boot();
        Assert.That(Report(Next).Step, Is.EqualTo(UpdateStep.NotInstalled));
        Assert.That(Report(Next).Text, Does.Contain("the copy of the database failed"));
        await Wait(3);
        AssertNoOrder();
        Assert.That((await Install(Next)).Done);
        AssertReady(Next);
    }

    [Test]
    public async Task TakenBackNeedsSecondConfirmation()
    {
        await MakeReady();
        Host.RunScript();
        await Boot();
        Host.GoBack();
        await Boot();
        Assert.That(Report(Next).Step, Is.EqualTo(UpdateStep.TakenBack));
        await Wait(12);
        AssertNoOrder();

        var question = await Ask(Next);
        Assert.That((question.Refused, question.Warning), Is.EqualTo(((string?) null, Loc.GetString("server-update-warning-taken-back", ("version", "graveshift-42")))));
        Assert.That((await Install(Next)).Done, Is.False);
        Assert.That((await Install(Next, sure: true)).Done);
        AssertReady(Next);
    }

    [Test]
    [Description("A newer version was approved over the one that is taken back. It must not go in by itself afterwards.")]
    public async Task GoingBackEndsTheOthers([Values] bool started)
    {
        await MakeReady();
        Publish(Later);
        Host.Wait = new TaskCompletionSource().Task;
        Assert.That((await Install(Later, rest: false)).Done);
        Host.RunScript();
        if (started)
        {
            Host.Wait = Task.CompletedTask;
            await Boot();
            Assert.That(Report(Later).Holds, Is.EqualTo(new[] { UpdateHold.Trial }));
        }

        Host.GoBack();
        Host.Wait = Task.CompletedTask;
        Host.Done.Clear();
        await Boot();
        await Wait(12);
        AssertNoOrder();
        Assert.That(Host.Done, Has.None.StartsWith("fetch"));
        Assert.That(Report(Next).Step, Is.EqualTo(UpdateStep.TakenBack));
        Assert.That(Report(Later).Approval?.Why, Is.EqualTo("went-back"));
        Assert.That(Staff, Has.Some.Contains("the server went back to an older version"));

        Assert.That((await Install(Later)).Done, "Somebody still wants it.");
        AssertReady(Later);
        await Boot();
        AssertReady(Later);
    }

    [Test]
    [Description("Nothing happens without the timer of the updates. It works while an empty server is paused, and ends with them.")]
    public async Task OwnTimer()
    {
        await Boot();
        var timer = Time.Timers.Single();
        Assert.That((timer.DueTime, timer.Period), Is.EqualTo((TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5))));

        Publish(Next);
        await Server.WaitPost(() => Server.Timing.Paused = true);
        try
        {
            Time.Now += TimeSpan.FromMinutes(11);
            await Rest();
            Assert.That(Found, Is.Empty);

            // It comes from another thread.
            await Task.Run(timer.Callback);
            await Rest();
            Assert.That(Found, Has.Count.EqualTo(1));
        }
        finally
        {
            await Server.WaitPost(() => Server.Timing.Paused = false);
        }

        await Boot();
        Assert.That(Time.Timers.Select(t => t.Disposed), Is.EqualTo(new[] { true, false }));
        await Server.WaitPost(() =>
        {
            Updates.Host = null;
            _ = Updates.Start();
        });
        Assert.That(Time.Timers.Select(t => t.Disposed), Is.EqualTo(new[] { true, true }));

        // The last call can still be on its way.
        Time.Now += TimeSpan.FromMinutes(11);
        Source.Asked.Clear();
        await Task.Run(Time.Timers[1].Callback);
        await Rest();
        Assert.That(Source.Asked, Is.Empty);
    }

    #region Releases

    [Test]
    public async Task OnlyOurReleases()
    {
        using var stranger = new ReleaseMaker();
        Source.Releases[42] = stranger.Release(42);
        Source.Releases[43] = Maker.Release(44);
        Publish(new UpdateVersion(45), change: json => json["repository"] = "somebody/GraveShift");
        await Boot();
        await Wait(21);
        Assert.That(new[] { 42, 43, 45 }.Select(number => Report(new UpdateVersion(number)).Problem),
            Is.EqualTo(new ReleaseProblem?[] { ReleaseProblem.WrongSignature, ReleaseProblem.OtherVersion, ReleaseProblem.OtherRepository }));
        Assert.That(Found, Is.Empty);
        Assert.That(Staff.Count(t => t.Contains("not accepted")), Is.EqualTo(1), "Once for all.");
        var check = (await OnServer(() => Updates.CheckNow())).Text;
        Assert.That(check, Does.Not.Contain("Newer").And.Contain("Not accepted: graveshift-45, graveshift-43, graveshift-42."));
        foreach (var number in new[] { 42, 43, 45 })
        {
            Assert.That(Report(new UpdateVersion(number)).CanInstall, Is.False);
            var answer = await Install(new UpdateVersion(number), sure: true);
            Assert.That(answer.Done, Is.False);
        }

        Assert.That((await Install(Running, sure: true)).Done, Is.False);
        Assert.That((await Install(new UpdateVersion(40), sure: true)).Done, Is.False);
        Assert.That((await Install(new UpdateVersion(99), sure: true)).Done, Is.False);
        Assert.That(Host.Approvals, Is.Null);
        AssertNoOrder();
    }

    [Test]
    [Description("Somebody without our key makes one release after another. Staff hear of it once a day, and still hear of ours at once.")]
    public async Task ManyRejectedReleases()
    {
        using var stranger = new ReleaseMaker();
        Source.Releases[100] = stranger.Release(100);
        await Boot();
        Assert.That(Rejections(), Is.EqualTo(new[]
        {
            Loc.GetString("server-update-notice-rejected", ("version", "graveshift-100"), ("why", Updates.ProblemText(ReleaseProblem.WrongSignature))),
        }));

        for (var i = 1; i < 10; i++)
        {
            Source.Releases.Clear();
            Source.Releases[100 + i] = stranger.Release(100 + i);
            Source.Releases[200 + i] = stranger.Release(200 + i);
            await Wait(10);
        }

        Assert.That(Rejections(), Has.Count.EqualTo(1));
        Assert.That(Found, Is.Empty);
        Publish(Next);
        await Wait(10);
        Assert.That(Found.Select(r => r.Version), Is.EqualTo(new[] { Next }));

        await Step(TimeSpan.FromDays(1));
        Assert.That(Rejections(), Has.Count.EqualTo(2));
        Assert.That(Rejections().Last(), Does.StartWith("There are 2 releases that are not accepted. The first is graveshift-109: "));
        await Step(TimeSpan.FromDays(2));
        Assert.That(Rejections(), Has.Count.EqualTo(2), "Staff know of these.");

        // It was ours, and only its files were wrong.
        Publish(new UpdateVersion(109));
        await Wait(10);
        Assert.That(Found.Select(r => r.Version), Is.EqualTo(new[] { Next, new UpdateVersion(109) }));

        List<string> Rejections() => Staff.Where(t => t.Contains("not accepted")).ToList();
    }

    [Test]
    [Description("Somebody can take the mark of a trial away from a signed release on GitHub. The branch is signed.")]
    public async Task OtherBranch()
    {
        Publish(Next, change: json => json["branch"] = "experiment");
        await Boot();
        Assert.That(Staff.Last(), Does.Contain("Built from the branch \"experiment\", commit 0000000000."));
        var question = await Ask(Next);
        Assert.That((question.Refused, question.Warning), Is.EqualTo(((string?) null, Loc.GetString("server-update-warning-branch",
            ("version", "graveshift-42"), ("branch", "experiment"), ("running", "test")))));
        Assert.That((await Install(Next)).Done, Is.False);
        Assert.That(Host.Approvals, Is.Null);
        Assert.That((await Install(Next, sure: true)).Done);
        AssertReady(Next);
    }

    [Test]
    [Description("Somebody exchanges the release between the look and the click, or during the download.")]
    public async Task ExchangedRelease()
    {
        Publish(Next);
        await Boot();
        var question = await Ask(Next);
        Publish(Next, change: json => json["sha256"] = ReleaseMaker.Sum(1000));
        Assert.That((await OnServer(() => Updates.Install(Next, question.Sha256!, Panel, true))).Done, Is.False);
        Assert.That(Host.Approvals, Is.Null);

        var gate = new TaskCompletionSource();
        Host.Wait = gate.Task;
        Assert.That((await Install(Next, rest: false)).Done);
        Publish(Next, change: json => json["sha256"] = ReleaseMaker.Sum(1001));
        gate.SetResult();
        await Rest();
        Assert.That(Report(Next).Step, Is.EqualTo(UpdateStep.NotInstalled));
        Assert.That(Report(Next).Approval?.Why, Is.EqualTo("changed"));
        AssertNoOrder();
    }

    [Test]
    [Description("A prerelease can't be installed either, although it is signed and somebody knows its name.")]
    public async Task OnlyWhatIsListed()
    {
        Publish(Next);
        Source.Unlisted.Add(Next.Number);
        await Boot();
        Assert.That(Found, Is.Empty);
        var answer = await Install(Next, sure: true);
        Assert.That((answer.Done, answer.Text), Is.EqualTo((false, Updates.ErrorText(ReleaseSourceError.Gone))));
        Assert.That(Host.Approvals, Is.Null);

        // The owner publishes it, and nobody has to wait for the next look.
        Source.Unlisted.Clear();
        Assert.That((await Install(Next)).Done);
        AssertReady(Next);
    }

    [Test]
    public async Task GitHubDoesNotAnswer()
    {
        Publish(Next);
        Source.Fail = new ReleaseSourceException(ReleaseSourceError.Unreachable);
        await Boot();
        Assert.That(Updates.GetOverview().LastError, Is.EqualTo(ReleaseSourceError.Unreachable));
        // After 1, 2, 4 and 8 minutes.
        await Wait(16);
        Assert.That(Source.Asked, Has.Count.EqualTo(5));

        Source.Asked.Clear();
        Source.Fail = new ReleaseSourceException(ReleaseSourceError.RateLimited, Time.Now + TimeSpan.FromMinutes(45));
        await Wait(40);
        Assert.That(Source.Asked, Has.Count.EqualTo(1));
        Assert.That((await OnServer(() => Updates.CheckNow())).Done, Is.False);
        Assert.That(Source.Asked, Has.Count.EqualTo(1), "GitHub wants no more questions.");
        Source.Fail = null;
        await Wait(30);
        Assert.That(Found, Has.Count.EqualTo(1));
        Assert.That(Updates.GetOverview().LastError, Is.Null);
    }

    [Test]
    public async Task ReleaseIsGone()
    {
        Publish(Next);
        await Boot();
        Assert.That((await OnServer(() => Updates.CheckNow())).Text, Does.Contain("graveshift-42"));
        Source.Releases.Clear();
        Assert.That((await OnServer(() => Updates.CheckNow())).Done);
        Assert.That(Updates.GetReport(Next), Is.Null);
        Publish(Next);
        await Wait(10);
        Assert.That(Report(Next).CanInstall);
        Assert.That(Found, Has.Count.EqualTo(1), "It is not new.");
    }

    #endregion

    #region Holds

    [Test]
    [Description("Whatever goes wrong while the order waits takes it back within a minute, or 10 for the webhook. When it is over, the update goes on.")]
    public async Task HoldAndGoOn(
        [Values(UpdateHold.Webhook, UpdateHold.DiskLimit, UpdateHold.Space, UpdateHold.Database)]
        UpdateHold hold,
        [Values] bool other)
    {
        await MakeReady(steps: 3);
        Assert.That(Host.Order!.Copy, Is.EqualTo(Host.Copy));
        await Wrong(true);
        await Wait(hold == UpdateHold.Webhook ? 11 : 2);
        Assert.That(Report(Next).Holds, Is.EqualTo(new[] { hold }));
        Assert.That(Report(Next).Step, Is.EqualTo(UpdateStep.OnHold));
        AssertNoOrder();
        Assert.That(await EndRound(), Is.False);
        Assert.That(Heard.Last(), Is.EqualTo(Text("server-update-put-off")));
        Assert.That(ApprovalRules.Read(Host.Approvals!)!.Coming?.Version, Is.EqualTo(Next));

        var heard = Heard.Count;
        var staff = Staff.Count;
        await Wait(3);
        Assert.That((Heard.Count, Staff.Count), Is.EqualTo((heard, staff)), "Once is enough.");

        await Wrong(false);
        await Wait(hold == UpdateHold.Webhook ? 11 : 2);
        AssertReady(Next);
        Assert.That(Host.Database, Is.Not.Null, "The script needs it for the copy.");
        Assert.That(Heard.Last(), Is.EqualTo(Text("server-update-ready")));
        Assert.That(await EndRound());

        async Task Wrong(bool wrong)
        {
            switch (hold)
            {
                case UpdateHold.Webhook when other:
                    await Set(UpdateCVars.Webhook, wrong ? "https://example.com/" : FakeUpdateWebhook.Address);
                    break;
                case UpdateHold.Webhook:
                    Webhook.State = wrong ? WebhookState.Gone : WebhookState.Works;
                    break;
                case UpdateHold.DiskLimit:
                    await Set(UpdateCVars.DiskLimitMb, wrong ? -1 : 0);
                    break;
                case UpdateHold.Space:
                    Host.Space = wrong ? other ? null : new DiskSpace(3000, 20) : new DiskSpace(3000, 100_000);
                    break;
                case UpdateHold.Database when other:
                    // Somebody has changed the config. Going on would lead to another database.
                    Host.ConfigSum = new string(wrong ? 'e' : 'c', 64);
                    break;
                case UpdateHold.Database:
                    Database = wrong ? null : new DatabaseSteps(ReleaseMaker.Steps.Take(2).Select(s => s.Id).ToList(), 16);
                    break;
            }
        }
    }

    [Test]
    [Description("A short silence of Discord says nothing about the webhook.")]
    public async Task WebhookIsSilent()
    {
        Publish(Next);
        Webhook.State = WebhookState.NoAnswer;
        await Boot();
        Assert.That((await Install(Next)).Done, Is.False, "Nobody knows yet whether it works.");
        Webhook.State = WebhookState.Works;
        Assert.That((await Install(Next)).Done);
        Webhook.State = WebhookState.NoAnswer;
        await Wait(25);
        AssertReady(Next);
    }

    [Test]
    [Description("The right of whoever approved it in the game is asked again as long as the order waits.")]
    public async Task ApproverLosesRight()
    {
        await SetRights(AdminFlags.Server);
        var by = new UpdateApprover(ApproverKind.Game, ServerSession!.Name, Player);
        await MakeReady(by);
        await SetRights(AdminFlags.Fun);
        await Wait(2);
        Assert.That(Report(Next).Holds, Is.EqualTo(new[] { UpdateHold.Approver }));
        AssertNoOrder();
        Assert.That((await Install(Next, by)).Done, Is.False);

        Assert.That((await Install(Next)).Done, "Somebody else can approve it.");
        AssertReady(Next);
        Assert.That(Host.Requests, Has.Count.EqualTo(1), "It is there already.");
    }

    [Test]
    [Description("clerkstop holds back what was approved on Discord, at each stage and over a restart. Cancel works in spite of it.")]
    public async Task StopSwitch([Values] bool ready)
    {
        await SetRights(AdminFlags.Server);
        await LinkPlayer();
        var by = new UpdateApprover(ApproverKind.Discord, "somebody", Player, PlayerDiscord);
        var gate = new TaskCompletionSource();
        if (ready)
        {
            await MakeReady(by);
        }
        else
        {
            Publish(Next);
            await Boot();
            Host.Wait = gate.Task;
            var answer = await Install(Next, by, rest: false);
            Assert.That(answer.Done, answer.Text);
        }

        await Server.WaitPost(() => Clerk.SetStaffActions(false, "test"));
        // At once, not at the next check.
        Assert.That(await EndRound(), Is.False);
        AssertNoOrder();
        gate.SetResult();
        Host.Wait = Task.CompletedTask;
        await Wait(2);
        Assert.That(Report(Next).Holds, Is.EqualTo(new[] { UpdateHold.StaffActions }));
        AssertNoOrder();
        await Boot();
        await Wait(3);
        AssertNoOrder();
        Assert.That((await Install(Next, by)).Done, Is.False);

        Assert.That((await Cancel()).Done);
        await Server.WaitPost(() => Clerk.SetStaffActions(true, "test"));
        await Wait(3);
        Assert.That(Report(Next).Step, Is.EqualTo(UpdateStep.Cancelled));
        AssertNoOrder();
    }

    [Test]
    [Description("Without the staff log nothing that was approved on Discord goes in.")]
    public async Task StaffLogIsBroken()
    {
        await SetRights(AdminFlags.Server);
        await LinkPlayer();
        await MakeReady(new UpdateApprover(ApproverKind.Discord, "somebody", Player, PlayerDiscord));
        await Set(Content.Goobstation.Common._GraveShift.Discord.ClerkCVars.StaffLogChannel, "");
        await Settle();
        await Wait(2);
        Assert.That(Report(Next).Holds, Is.EqualTo(new[] { UpdateHold.StaffLog }));
        AssertNoOrder();
        Assert.That((await Cancel()).Done);
    }

    [Test]
    public async Task ApprovalEndsAfterAWeek()
    {
        await MakeReady();
        Time.Now += TimeSpan.FromDays(7);
        await Wait(2);
        Assert.That(Report(Next).Approval?.Why, Is.EqualTo("old"));
        AssertNoOrder();
        await Wait(3);
        AssertNoOrder();
    }

    #endregion

    #region Database and disk

    [Test]
    public async Task CopyIsTriedFirst()
    {
        await MakeReady(steps: 4);
        Assert.That(Report(Next).Database?.Kind, Is.EqualTo(DatabaseChangeKind.Steps));
        Assert.That(Host.Done.IndexOf("try-copy"), Is.InRange(1, Host.Done.IndexOf("order graveshift-42")));
        Assert.That(Host.Order!.Copy, Is.EqualTo(Host.Copy));
        Assert.That(Host.Database?.Major, Is.EqualTo(16));
        Assert.That((await Cancel()).Done);
        AssertNoOrder();
    }

    [Test]
    public async Task CopyFails()
    {
        Publish(Next, 3);
        Host.Copy = null;
        await Boot();
        Assert.That((await Install(Next)).Done);
        Assert.That(Report(Next).Approval, Has.Property(nameof(UpdateApproval.Stage)).EqualTo(ApprovalStage.NotInstalled)
            .And.Property(nameof(UpdateApproval.Why)).EqualTo("try-copy"));
        AssertNoOrder();
        Assert.That(Heard, Is.Empty);
    }

    [Test]
    [Description("Stop ends the trial copy and what the check has started. That says nothing about the update, which goes on at the next start.")]
    public async Task StopInTheMiddle([Values] bool ready)
    {
        var gate = new TaskCompletionSource();
        if (ready)
        {
            await MakeReady(steps: 3);
        }
        else
        {
            Publish(Next, 3);
            await Boot();
            Host.Wait = gate.Task;
            Assert.That((await Install(Next, rest: false)).Done);
            Host.Wait = Task.CompletedTask;
        }

        var before = Staff.Count;
        Host.Stopped = true;
        gate.SetResult();
        await Wait(2);
        Assert.That(Staff, Has.Count.EqualTo(before));
        Assert.That(ApprovalRules.Read(Host.Approvals!)!.Get(Next)!.Stage, Is.EqualTo(ready ? ApprovalStage.Spent : ApprovalStage.Preparing));
        Assert.That(Host.Order?.Version, Is.EqualTo(ready ? Next : (UpdateVersion?) null));

        Host.Stopped = false;
        Host.RunScript();
        await Boot();
        if (ready)
            Assert.That(Report(Next).Step, Is.EqualTo(UpdateStep.OnTrial));
        else
            AssertReady(Next);
    }

    [Test]
    [Description("A database that knows more than the release, or that can't be copied, is never given to it.")]
    public async Task DatabaseDoesNotFit([Values(16, 13, null)] int? major)
    {
        Publish(Next, major == 16 ? 2 : 3);
        Database = new DatabaseSteps(ReleaseMaker.Steps.Take(major == 16 ? 3 : 2).Select(s => s.Id).ToList(), major);
        await Boot();
        Assert.That(Report(Next).CanInstall, Is.False);
        var question = await Ask(Next);
        Assert.That(question.Refused, Is.Not.Null);
        Assert.That((await Install(Next, sure: true)).Done, Is.False);
        Assert.That(Host.Approvals, Is.Null);
    }

    [Test]
    public async Task ApprovalNeedsEverything([Values("webhook", "limit", "database", "disk")] string missing)
    {
        Publish(Next);
        await Boot();
        switch (missing)
        {
            case "webhook":
                await Set(UpdateCVars.Webhook, "");
                break;
            case "limit":
                await Set(UpdateCVars.DiskLimitMb, -1);
                break;
            case "database":
                Database = null;
                break;
            case "disk":
                Host.Fail = what => what == "approvals" ? new IOException() : null;
                break;
        }

        Assert.That((await Install(Next)).Done, Is.False);
        Host.Fail = null;
        await Wait(2);
        Assert.That(Host.Done, Has.None.StartsWith("fetch"));
        Assert.That(Host.Approvals, Is.Null);
    }

    [Test]
    [Description("The order can't be written, or can't be deleted. It must never be there without the restart, or be forgotten.")]
    public async Task DiskFails()
    {
        Publish(Next);
        await Boot();
        Host.Fail = what => what.StartsWith("order") ? new IOException() : null;
        Assert.That((await Install(Next)).Done);
        Assert.That(Report(Next).Holds, Is.EqualTo(new[] { UpdateHold.Disk }));
        AssertNoOrder();
        Host.Fail = null;
        await Wait(1);
        AssertReady(Next);

        Host.Fail = what => what == "delete order" ? new UnauthorizedAccessException() : null;
        var answer = await Cancel();
        Assert.That(answer.Done, Is.False);
        Assert.That(Manager.Release, Is.Null, "The server must not restart for it.");
        Assert.That(Host.Order, Is.Not.Null);
        Assert.That(ApprovalRules.Read(Host.Approvals!)!.Spent?.Version, Is.EqualTo(Next), "It could still go in at the next start.");
        Assert.That(Report(Next).Holds, Does.Contain(UpdateHold.Disk));

        Host.Fail = null;
        await Step(TimeSpan.FromSeconds(5));
        Assert.That(Report(Next).Step, Is.EqualTo(UpdateStep.Cancelled));
        AssertNoOrder();
    }

    [Test]
    [Description("The script could not be told that the server ends on purpose. Then the server goes on, and the order goes too.")]
    public async Task LeavingFails()
    {
        await MakeReady();
        Directory.CreateDirectory(Host.Folder.At("update/leaving/something"));

        // The error is meant for the owner.
        var errors = 0;
        bool Expected(string sawmill, Serilog.Events.LogEvent log)
        {
            if (!log.RenderMessage().StartsWith("The start script could not be told that the server ends on purpose."))
                return false;

            Interlocked.Increment(ref errors);
            return true;
        }

        Pair.ServerLogHandler.JudgeLog += Expected;
        try
        {
            Assert.That(await EndRound(), Is.False);
        }
        finally
        {
            Pair.ServerLogHandler.JudgeLog -= Expected;
        }

        Assert.That(errors, Is.EqualTo(1));
        AssertNoOrder();
        Assert.That(Heard.Last(), Is.EqualTo(Text("server-update-put-off")));
        Assert.That(Staff.Last(), Does.Contain("on hold"));
        Directory.Delete(Host.Folder.At("update/leaving"), true);
        await Wait(1);
        AssertReady(Next);
        Assert.That(await EndRound());
    }

    #endregion

    #region Download

    [Test]
    public async Task DownloadIsRepeated()
    {
        Publish(Next);
        await Boot();
        for (var i = 0; i < 6; i++)
        {
            Host.Fetches.Enqueue(i == 2 ? FetchResult.Ended : FetchResult.Download);
        }

        Assert.That((await Install(Next)).Done);
        await Wait(3);
        Assert.That(Host.Requests, Has.Count.EqualTo(3), "After 1 and 2 more minutes.");
        await Wait(27);
        Assert.That(Host.Requests, Has.Count.EqualTo(5));
        Assert.That(Report(Next).CanCancel);
        await Wait(1);
        Assert.That(Host.Requests, Has.Count.EqualTo(6));
        Assert.That(Report(Next).Approval?.Why, Is.EqualTo("download"));
        await Wait(5);
        Assert.That(Host.Requests, Has.Count.EqualTo(6));
    }

    [Test]
    [Description("These say something about the release, so trying again is useless.")]
    public async Task WrongDownload([Values(FetchResult.WrongFile, FetchResult.WrongContents, FetchResult.OtherDotnet)] FetchResult result)
    {
        Publish(Next);
        await Boot();
        Host.Fetches.Enqueue(result);
        Assert.That((await Install(Next)).Done);
        Assert.That(Report(Next).Step, Is.EqualTo(UpdateStep.NotInstalled));
        await Wait(5);
        Assert.That(Host.Requests, Has.Count.EqualTo(1));
        AssertNoOrder();
    }

    [Test]
    public async Task DownloadWaitsForSpace()
    {
        Publish(Next);
        await Boot();
        Host.Fetches.Enqueue(FetchResult.NoSpace);
        Assert.That((await Install(Next)).Done);
        Assert.That(Report(Next).Holds, Is.EqualTo(new[] { UpdateHold.Space }));
        await Wait(9);
        Assert.That(Host.Requests, Has.Count.EqualTo(1));
        await Wait(1);
        AssertReady(Next);
    }

    [Test]
    public async Task CancelDuringDownload()
    {
        Publish(Next);
        await Boot();
        Host.Wait = new TaskCompletionSource().Task;
        Assert.That((await Install(Next, rest: false)).Done);
        Assert.That((await Cancel(Later)).Done, Is.False, "That one was never approved.");
        Assert.That((await Cancel(Next)).Done);
        await Rest();
        Assert.That(Host.Done.Last(), Is.EqualTo("cancel graveshift-42"));
        Assert.That(Report(Next).Step, Is.EqualTo(UpdateStep.Cancelled));
        Host.Wait = Task.CompletedTask;
        await Boot();
        await Wait(3);
        AssertNoOrder();
        Assert.That(Heard, Is.Empty, "Players have not heard of it.");
        Assert.That((await Cancel()).Done, Is.False);
    }

    #endregion

    [Test]
    [Description("The first one stays ready until the second is ready too.")]
    public async Task NewerVersionTakesThePlace([Values] bool cancel)
    {
        await MakeReady();
        Publish(Later);
        var gate = new TaskCompletionSource();
        Host.Wait = gate.Task;
        Assert.That((await Install(Later, rest: false)).Done);
        AssertReady(Next);
        Assert.That(Host.Requests.Last().Keep, Does.Contain(Next));

        if (cancel)
        {
            Assert.That((await Cancel(Later)).Done);
            await Rest();
            AssertReady(Next);
            return;
        }

        gate.SetResult();
        await Rest();
        AssertReady(Later);
        Assert.That(Report(Next).Step, Is.EqualTo(UpdateStep.Replaced));
        Assert.That(Heard, Has.Count.EqualTo(1), "Players know already that the server restarts.");
        var older = await Install(Next, sure: true);
        Assert.That(older.Done, Is.False);
        Assert.That((await Cancel()).Done);
        Assert.That(Heard, Has.Count.EqualTo(2));
        AssertNoOrder();
    }

    [Test]
    public async Task ApprovedDuringTrial()
    {
        await MakeReady();
        Host.RunScript();
        await Boot();
        Publish(Later);
        var question = await Ask(Later);
        Assert.That(question.Refused, Is.EqualTo(Text("server-update-refused-trial")));

        // Approved before the trial, so nobody has confirmed that it goes in over it.
        Host.Approvals = ApprovalRules.Write(ApprovalRules.Approve(ApprovalRules.Read(Host.Approvals!)!, Later, ReleaseMaker.Sum(43), Panel, Time.Now));
        await Boot();
        await Wait(2);
        Assert.That(Report(Later).Holds, Is.EqualTo(new[] { UpdateHold.Trial }));
        Assert.That(Host.Requests, Has.Count.EqualTo(1), "Nothing is downloaded or cleaned up.");
        AssertNoOrder();

        await Wait(10);
        Assert.That((await Install(Later, sure: true)).Done);
        AssertReady(Later);
    }

    [Test]
    public async Task EmptyServer()
    {
        await Server.WaitPost(() =>
        {
            var nobody = new Mock<IPlayerManager>();
            nobody.SetupGet(p => p.Sessions).Returns([]);
            Parts.Set(nobody.Object);
        });
        await MakeReady();
        await Wait(5);
        Assert.That(Parts.Shutdowns, Is.Empty);
        await Wait(1);
        Assert.That(Parts.Shutdowns, Is.Not.Empty);
        Assert.That(File.Exists(Host.Folder.At("update/leaving")));
    }

    #region Switched off

    [Test]
    [Description("Switched off, nothing is asked, approved or ordered. The script still gets the webhook, for the trial.")]
    public async Task SwitchedOff()
    {
        Publish(Next);
        await Set(UpdateCVars.Watch, false);
        Host.Done.Clear();
        await Boot();
        await Wait(30);
        Assert.That(Source.Asked, Is.Empty);
        Assert.That(Host.Done, Is.EqualTo(new[] { "webhook", "settings" }));
        Assert.That(Updates.GetOverview().Off, Is.EqualTo(UpdateOff.SwitchedOff));
        Assert.That(Updates.GetOverview().Running, Is.EqualTo(Running));
        Assert.That((await Install(Next)).Done, Is.False);
        Assert.That((await OnServer(() => Updates.CheckNow())).Done, Is.False);
        Assert.That(await EndRound(), Is.False);

        // The owner tries the webhook before he switches the updates on.
        Assert.That((await OnServer(() => Updates.TestWebhook(Panel))).Done);
        Assert.That(Webhook.Sent, Has.Count.EqualTo(1));
        Assert.That(Heard.Concat(Staff), Is.Empty);
    }

    [Test]
    public async Task SwitchedOffWhileReady()
    {
        await MakeReady();
        await Set(UpdateCVars.Watch, false);
        await Rest();
        AssertNoOrder();
        Assert.That(Heard.Last(), Is.EqualTo(Text("server-update-put-off")));
        await Set(UpdateCVars.Watch, true);
        await Rest();
        await Wait(3);
        AssertNoOrder();
        Assert.That(Report(Next).Step, Is.EqualTo(UpdateStep.Cancelled), "It has to be approved again.");
    }

    [Test]
    [Description("The settings of the database count as they were when the server started, not when the updates were switched on.")]
    public async Task SwitchedOnAfterChangeOfConfig()
    {
        Publish(Next);
        await Set(UpdateCVars.Watch, false);
        await Boot();
        Host.ConfigSum = new string('e', 64);
        await Set(UpdateCVars.Watch, true);
        await Rest();
        Assert.That((await Install(Next)).Done);
        await Wait(3);
        Assert.That(Report(Next).Holds, Is.EqualTo(new[] { UpdateHold.Database }));
        AssertNoOrder();

        await Boot();
        AssertReady(Next);
        Assert.That(Host.Order!.Config, Is.EqualTo(Host.ConfigSum));
    }

    [Test]
    public async Task CannotUpdate([Values(UpdateOff.NoStartScript, UpdateOff.NoReleaseInfo, UpdateOff.NoKey)] UpdateOff off, [Values] bool other)
    {
        Publish(Next);
        await Server.WaitPost(() =>
        {
            switch (off)
            {
                case UpdateOff.NoStartScript:
                    Updates.Host = null;
                    Manager.Marks = null;
                    break;
                case UpdateOff.NoReleaseInfo when other:
                    Host.Folder.Write("versions/current.txt", "graveshift-40\n");
                    break;
                case UpdateOff.NoReleaseInfo:
                    Host.Running = null;
                    break;
                case UpdateOff.NoKey:
                    Updates.Keys = other ? null : new ReleaseKeys("");
                    break;
            }
        });
        await Boot();
        await Wait(11);
        Assert.That(Updates.GetOverview().Off, Is.EqualTo(off));
        Assert.That(Source.Asked, Is.Empty);
        Assert.That((await Install(Next)).Done, Is.False);
        AssertNoOrder();
    }

    #endregion

    #region The command

    /// <summary>
    /// Types in the console of the server, as the engine does it, but reads what it answers.
    /// </summary>
    /// <param name="sudo">An admin types it with "sudo" in front.</param>
    /// <param name="command">Null: that of the server.</param>
    private async Task<string> Type(string[] args, bool sudo, IConsoleCommand? command = null)
    {
        var lines = new List<string>();
        var host = new Mock<IConsoleHost>();
        host.Setup(h => h.WriteLine(null, It.IsAny<string>())).Callback((ICommonSession? _, string text) => lines.Add(text));
        host.Setup(h => h.WriteError(null, It.IsAny<string>())).Callback((ICommonSession? _, string text) => lines.Add($"Error: {text}"));
        IConsoleShell shell = new ConsoleShell(host.Object, null, true);
        command ??= _console.AvailableCommands["serverupdate"];
        if (sudo)
        {
            // The shell that the engine makes for it: that of the console, and that of the admin.
            var type = typeof(Robust.Server.IBaseServer).Assembly.GetType("Robust.Server.Console.ServerConsoleHost+SudoShell", true)!;
            shell = (IConsoleShell) Activator.CreateInstance(type, _console, shell, Mock.Of<IConsoleShell>())!;
        }

        await Server.WaitPost(() => command.Execute(shell, "", args));
        await Rest();
        Assert.That(lines, Is.Not.Empty);
        return string.Join('\n', lines);
    }

    private Task<string> Type(params string[] args) => Type(args, false);

    [Test]
    [Description("An admin who uses \"sudo\" is not the console: nobody could ask again whether they still have the right.")]
    public async Task Sudo()
    {
        await SetRights(AdminFlags.Host | AdminFlags.Server);
        Publish(Next);
        await Boot();
        var refused = $"Error: {Text("cmd-serverupdate-sudo")}";
        Assert.That(await Type(["install", "graveshift-42"], true), Is.EqualTo(refused));
        Assert.That(await Type(["install", "graveshift-42", "again"], true), Is.EqualTo(refused));
        Assert.That(await Type(["webhook"], true), Is.EqualTo(refused));
        Assert.That(await Type([], true), Does.Contain("graveshift-42: New."));
        Assert.That(Host.Approvals, Is.Null);
        AssertNoOrder();

        // The engine really uses such a shell.
        IConsoleShell? used = null;
        void Look(IConsoleShell shell, string name, string line, string[] args) => used = name == "serverupdate" ? shell : used;
        _console.AnyCommandExecuted += Look;
        await Line(ServerSession, "sudo serverupdate");
        _console.AnyCommandExecuted -= Look;
        Assert.That(used, Is.Not.Null.And.Not.InstanceOf<ConsoleShell>());
        Assert.That(used!.Player, Is.Null);

        await Line(ServerSession, "serverupdate install graveshift-42");
        AssertReady(Next);
        Assert.That(Report(Next).Approval!.By, Is.EqualTo(new UpdateApprover(ApproverKind.Game, ServerSession!.Name, Player)));
        Assert.That(await Type(["cancel"], true), Is.EqualTo(refused));
        AssertReady(Next);
        await Line(null, "serverupdate cancel");
        AssertNoOrder();

        await Line(null, "serverupdate install graveshift-42");
        AssertReady(Next);
        Assert.That(Report(Next).Approval!.By.Kind, Is.EqualTo(ApproverKind.Console));

        async Task Line(ICommonSession? who, string line)
        {
            await Server.WaitPost(() => _console.ExecuteCommand(who, line));
            await Rest();
        }
    }

    [Test]
    [Description("The console takes commands a moment before the server is up. Then nothing is known yet, and it must not look switched off.")]
    public async Task TypedTooEarly()
    {
        Publish(Next);
        var early = new ServerUpdateSystem { Host = Host, Keys = Maker.Keys };
        var command = new ServerUpdateCommand();
        await Server.WaitPost(() =>
        {
            var parts = Server.EntMan.EntitySysManager.DependencyCollection;
            parts.InjectDependencies(early);
            parts.InjectDependencies(command);
            typeof(ServerUpdateCommand).GetField("_updates", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(command, early);
        });

        var starting = Loc.GetString("server-update-off", ("off", nameof(UpdateOff.Starting)));
        Assert.That(starting, Does.Contain("still starting"));
        Assert.That(await Type([], false, command), Is.EqualTo(starting));
        Assert.That(await Type(["check"], false, command), Is.EqualTo($"Error: {starting}"));
        Assert.That(await Type(["install", "graveshift-42"], false, command), Is.EqualTo($"Error: {starting}"));
        Assert.That(await Type(["cancel"], false, command), Is.EqualTo($"Error: {Text("server-update-cancel-none")}"));
        Assert.That((Source.Asked.Count, Host.Approvals), Is.EqualTo((0, (string?) null)));
    }

    [Test]
    public async Task TypedCommand()
    {
        Publish(Next);
        await Boot();
        Assert.That(await Type(), Does.Contain("Running version: graveshift-41").And.Contain("graveshift-42: New.")
            .And.Contain("Built from the branch \"test\", commit 0000000000."));
        Assert.That(await Type("check"), Does.Contain("graveshift-42"));
        foreach (var wrong in new[] { "42", "graveshift-042", "graveshift-42;", "../graveshift-42", "" })
        {
            Assert.That(await Type("install", wrong), Does.StartWith("Error: "));
        }

        Assert.That(await Type("install"), Does.StartWith("Error: "));
        Assert.That(await Type("install", "graveshift-42", "yes"), Does.StartWith("Error: "));
        Assert.That(Host.Approvals, Is.Null);

        Assert.That(await Type("install", "graveshift-42"), Does.StartWith("graveshift-42 is approved."));
        AssertReady(Next);
        Assert.That(await Type(), Does.Contain("graveshift-42: Approved by The server console. Ready."));
        Assert.That(await Type("cancel"), Is.EqualTo("graveshift-42 will not be installed."));
        AssertNoOrder();
        Assert.That(await Type("cancel"), Does.StartWith("Error: "));

        Host.Blocked.Add(new BlockedVersion(Next, false));
        await Boot();
        Assert.That(await Type("install", "graveshift-42"), Does.StartWith("Error: ").And.Contain("install graveshift-42 again"));
        AssertNoOrder();
        Assert.That(await Type("install", "graveshift-42", "again"), Does.StartWith("graveshift-42 is approved."));
        AssertReady(Next);

        Assert.That(await Type("webhook"), Is.EqualTo("The webhook for messages about updates works."));
        Assert.That(Webhook.Sent, Has.Count.EqualTo(1));
        Assert.That(string.Join('\n', Heard.Concat(Staff)), Does.Not.Contain("secret"));
    }

    #endregion
}
