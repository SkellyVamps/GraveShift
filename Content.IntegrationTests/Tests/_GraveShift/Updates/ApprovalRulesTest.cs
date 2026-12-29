// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Server._GraveShift.Updates;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._GraveShift.Updates;

/// <summary>
/// The steps of an approval, each followed by a restart of the server. Always through the text of the file, as in reality.
/// </summary>
[TestFixture]
[TestOf(typeof(ApprovalRules))]
public sealed class ApprovalRulesTest
{
    private static readonly UpdateVersion Old = new(41);
    private static readonly UpdateVersion Next = new(42);
    private static readonly UpdateVersion Later = new(43);
    private static readonly DateTimeOffset Now = new(2027, 1, 3, 20, 0, 0, TimeSpan.Zero);
    private static readonly UpdateApprover Panel = new(ApproverKind.Console, "panel");

    private static ScriptState State(
        UpdateVersion? current = null,
        UpdateVersion? ordered = null,
        UpdateResult? result = null,
        UpdateVersion? trial = null,
        params BlockedVersion[] blocked)
    {
        return new ScriptState(current ?? Old, ordered, result, trial, null, false, blocked);
    }

    private static ApprovalBook Approve(ApprovalBook book, UpdateVersion version)
    {
        return ApprovalRules.Approve(book, version, ReleaseMaker.Sum(version.Number), Panel, Now);
    }

    private static ApprovalBook Spend(ApprovalBook book, UpdateVersion version)
    {
        return ApprovalRules.Spend(ApprovalRules.Prepare(book, version), version);
    }

    private static ApprovalBook Restart(ApprovalBook book, ScriptState? state = null, TimeSpan later = default)
    {
        var read = ApprovalRules.Read(ApprovalRules.Write(book));
        Assert.That(read, Is.Not.Null);
        Assert.That(read!.Approvals, Is.EqualTo(book.Approvals), "Something is lost in the file.");
        return ApprovalRules.AfterStart(read, state ?? State(), Now + later);
    }

    private static (ApprovalStage Stage, string? Why)? End(ApprovalBook book, UpdateVersion version)
    {
        return book.Get(version) is { } approval ? (approval.Stage, approval.Why) : null;
    }

    [Test]
    public void RestartBeforeTheOrder()
    {
        var approved = Approve(ApprovalBook.Empty, Next);
        Assert.That(End(Restart(approved), Next), Is.EqualTo((ApprovalStage.Approved, (string?) null)));

        var preparing = ApprovalRules.Prepare(approved, Next);
        Assert.That(End(Restart(preparing), Next), Is.EqualTo((ApprovalStage.Preparing, (string?) null)));
        Assert.That(ApprovalRules.Prepare(preparing, Next), Is.Not.Null, "It goes on after a restart.");

        var held = ApprovalRules.Hold(Spend(approved, Next), Next);
        Assert.That(End(Restart(held), Next), Is.EqualTo((ApprovalStage.Preparing, (string?) null)));
    }

    [Test]
    [Description("After the approval was used, only what the script has left counts. It is never used a second time.")]
    public void RestartAfterTheOrder()
    {
        var spent = Spend(Approve(ApprovalBook.Empty, Next), Next);

        Assert.That(End(Restart(spent, State(Next, trial: Next)), Next), Is.EqualTo((ApprovalStage.Installed, (string?) null)));
        Assert.That(End(Restart(spent, State(result: new UpdateResult(Next, false, "copy"))), Next), Is.EqualTo((ApprovalStage.NotInstalled, "copy")));
        Assert.That(End(Restart(spent, State(result: new UpdateResult(Next, true, null), trial: Next)), Next), Is.EqualTo((ApprovalStage.TakenBack, (string?) null)));
        Assert.That(End(Restart(spent, State(Later)), Next), Is.EqualTo((ApprovalStage.NotInstalled, "older")));
        Assert.That(End(Restart(spent, State(ordered: Next)), Next), Is.EqualTo((ApprovalStage.Spent, (string?) null)));

        // Killed between the approval and the order, or the result belongs to something else.
        var lost = Restart(spent, State(result: new UpdateResult(Later, false, "copy")));
        Assert.That(End(lost, Next), Is.EqualTo((ApprovalStage.Interrupted, (string?) null)));
        Assert.That(lost.Spent ?? lost.Coming, Is.Null);
        Assert.That(End(Restart(lost, State(Next)), Next)?.Stage, Is.EqualTo(ApprovalStage.Interrupted), "Installed by hand later.");
    }

    [Test]
    public void InstalledAndTakenBack()
    {
        var installed = Restart(Spend(Approve(ApprovalBook.Empty, Next), Next), State(Next, trial: Next));
        Assert.That(End(Restart(installed, State(Next, trial: Next)), Next)?.Stage, Is.EqualTo(ApprovalStage.Installed));
        Assert.That(End(Restart(installed, State(Later, trial: Later)), Next)?.Stage, Is.EqualTo(ApprovalStage.Installed));

        var back = State(Old, null, new UpdateResult(Next, true, null), Next, new BlockedVersion(Next, true));
        Assert.That(End(Restart(installed, back), Next)?.Stage, Is.EqualTo(ApprovalStage.TakenBack));

        // Approving it again is a new approval, and the old failure does not count for it.
        var again = Restart(Approve(Restart(installed, back), Next), back);
        Assert.That(End(again, Next)?.Stage, Is.EqualTo(ApprovalStage.Approved));
        Assert.That(again.Approvals, Has.Count.EqualTo(2));
    }

    [Test]
    public void TooOld()
    {
        var approved = Approve(ApprovalBook.Empty, Next);
        foreach (var book in new[] { approved, ApprovalRules.Prepare(approved, Next) })
        {
            Assert.That(Restart(book, null, TimeSpan.FromDays(7)).Coming, Is.Not.Null);
            Assert.That(End(Restart(book, null, TimeSpan.FromDays(7) + TimeSpan.FromSeconds(1)), Next), Is.EqualTo((ApprovalStage.NotInstalled, "old")));
            Assert.That(End(Restart(book, null, TimeSpan.FromDays(-2)), Next), Is.EqualTo((ApprovalStage.NotInstalled, "old")), "The clock was wrong.");
        }

        var waiting = State(ordered: Next);
        Assert.That(End(Restart(Spend(approved, Next), waiting, TimeSpan.FromDays(8)), Next), Is.EqualTo((ApprovalStage.NotInstalled, "old")));
    }

    [Test]
    [Description("The first one stays until the second is ready.")]
    public void NewerVersion()
    {
        var both = Approve(Spend(Approve(ApprovalBook.Empty, Next), Next), Later);
        Assert.That(both.Spent?.Version, Is.EqualTo(Next));
        Assert.That(both.Coming?.Version, Is.EqualTo(Later));

        var first = Restart(both, State(Next, trial: Next));
        Assert.That(End(first, Next)?.Stage, Is.EqualTo(ApprovalStage.Installed));
        Assert.That(End(first, Later)?.Stage, Is.EqualTo(ApprovalStage.Approved));

        var second = Spend(both, Later);
        Assert.That(End(second, Next)?.Stage, Is.EqualTo(ApprovalStage.Replaced));
        Assert.That(second.Spent?.Version, Is.EqualTo(Later));

        // Killed before the new order was written: the old one was still there.
        var old = Restart(second, State(Next, trial: Next));
        Assert.That(End(old, Next)?.Stage, Is.EqualTo(ApprovalStage.Installed));
        Assert.That(End(old, Later)?.Stage, Is.EqualTo(ApprovalStage.Interrupted));

        // The first one goes on hold while the second is prepared.
        var held = ApprovalRules.Hold(both, Next);
        Assert.That(Restart(held).Approvals.Count(a => a.IsActive), Is.EqualTo(2));
        Assert.That(held.Coming?.Version, Is.EqualTo(Later));
        Assert.That(Spend(held, Next).Coming?.Version, Is.EqualTo(Later), "It can come back.");
        Assert.That(End(Spend(held, Later), Next)?.Stage, Is.EqualTo(ApprovalStage.Replaced));

        var other = Approve(Approve(ApprovalBook.Empty, Next), Later);
        Assert.That(End(other, Next)?.Stage, Is.EqualTo(ApprovalStage.Cancelled));
    }

    [Test]
    [Description("After the owner went back, nothing goes in that was approved before. What is approved afterwards does.")]
    public void GoingBackEndsTheOthers([Values] bool started, [Values] bool prepared)
    {
        var both = Approve(Spend(Approve(ApprovalBook.Empty, Next), Next), Later);
        if (prepared)
            both = ApprovalRules.Prepare(both, Later);
        if (started)
            both = Restart(both, State(Next, trial: Next));
        Assert.That(both.Coming?.Version, Is.EqualTo(Later));

        // Not started: it ended early twice, before the game could note anything. The script adds no second line for a version in "blocked".
        var back = State(Old, null, new UpdateResult(Next, true, null), Next, new BlockedVersion(Next, started));
        var after = Restart(both, back);
        Assert.That(after.Spent ?? after.Coming, Is.Null);
        Assert.That(End(after, Later), Is.EqualTo((ApprovalStage.NotInstalled, "went-back")));

        var again = Restart(Approve(after, Later), back);
        Assert.That(End(again, Later)?.Stage, Is.EqualTo(ApprovalStage.Approved), "The files still say the same, but this one is new.");
    }

    [Test]
    public void ForbiddenSteps()
    {
        var approved = Approve(ApprovalBook.Empty, Next);
        var spent = Spend(approved, Next);
        var ended = ApprovalRules.End(spent, Next, ApprovalStage.Cancelled);
        TestDelegate[] steps =
        [
            () => ApprovalRules.Prepare(ApprovalBook.Empty, Next),
            () => ApprovalRules.Spend(approved, Next),
            () => ApprovalRules.Spend(spent, Next),
            () => ApprovalRules.Prepare(spent, Next),
            () => ApprovalRules.Hold(approved, Next),
            () => ApprovalRules.Prepare(ended, Next),
            () => ApprovalRules.Hold(ended, Next),
            () => ApprovalRules.End(ended, Next, ApprovalStage.Installed),
            () => ApprovalRules.End(spent, Next, ApprovalStage.Approved),
            () => Approve(spent, Next),
            () => Approve(Spend(Approve(ApprovalBook.Empty, Later), Later), Next),
            () => ApprovalRules.Approve(ApprovalBook.Empty, Next, "ABC", Panel, Now),
            () => ApprovalRules.Approve(ApprovalBook.Empty, Next, ReleaseMaker.Sum(1), new UpdateApprover(ApproverKind.Game, "x"), Now),
            () => ApprovalRules.Approve(ApprovalBook.Empty, Next, ReleaseMaker.Sum(1),
                new UpdateApprover(ApproverKind.Discord, "x", new NetUserId(Guid.NewGuid())), Now),
        ];
        for (var i = 0; i < steps.Length; i++)
        {
            Assert.That(steps[i], Throws.InvalidOperationException, $"Step {i}");
        }
    }

    [Test]
    public void FileKeepsEverything()
    {
        var account = new NetUserId(Guid.NewGuid());
        var book = ApprovalRules.Approve(ApprovalBook.Empty, Next, ReleaseMaker.Sum(42),
            new UpdateApprover(ApproverKind.Discord, "Jo \"x\"\n\\ \u00e9", account, ulong.MaxValue), Now, Old);
        var read = Restart(book).Coming!;
        Assert.That(read.By, Is.EqualTo(new UpdateApprover(ApproverKind.Discord, "Jo \"x\" \\ \u00e9", account, ulong.MaxValue)));
        Assert.That(read.OverTrial, Is.EqualTo(Old));
        Assert.That(read.At, Is.EqualTo(Now));

        // Only the newest ended ones stay, and every active one.
        for (var i = 0; i < 30; i++)
        {
            book = Approve(book, new UpdateVersion(100 + i));
        }

        var kept = ApprovalRules.Read(ApprovalRules.Write(book))!;
        Assert.That(kept.Approvals, Is.EqualTo(book.Approvals.TakeLast(21)));
    }

    private static IEnumerable<string> Damaged()
    {
        var spent = ApprovalRules.Write(Spend(Approve(ApprovalBook.Empty, Next), Next));
        yield return "";
        yield return "null";
        yield return "[]";
        yield return "{}";
        yield return spent[..^5];
        yield return spent.Replace("\"format\": 1", "\"format\": 2");
        yield return spent.Replace("graveshift-42", "graveshift-42/..");
        yield return spent.Replace("graveshift-42", "graveshift-042");
        yield return spent.Replace(ReleaseMaker.Sum(42), ReleaseMaker.Sum(42).ToUpperInvariant()[1..]);
        yield return spent.Replace("\"Spent\"", "\"spent\"");
        yield return spent.Replace("\"Spent\"", "2");
        yield return spent.Replace("\"Spent\"", "\"2\"");
        yield return spent.Replace("\"Console\"", "\"Game\"");
        yield return spent.Replace("\"name\"", "\"nobody\"");
        yield return spent.Replace("\"name\"", "\"why\": \"Bad Word\", \"name\"");
        yield return spent.Replace("\"name\"", "\"discord\": \"99999999999999999999999\", \"name\"");
        yield return spent.Replace("\"name\"", "\"stage\": \"Approved\", \"name\"");
        // Twice the same one, both active.
        var entry = spent[spent.IndexOf('[')..(spent.LastIndexOf(']') + 1)];
        yield return spent.Replace(entry, $"[{entry[1..^1]},{entry[1..^1]}]");
    }

    [Test]
    [Description("What was changed by hand or cut off counts for nothing.")]
    public void DamagedFile()
    {
        var spent = ApprovalRules.Write(Spend(Approve(ApprovalBook.Empty, Next), Next));
        foreach (var text in Damaged())
        {
            Assert.That(text, Is.Not.EqualTo(spent), "This case tests nothing.");
            Assert.That(ApprovalRules.Read(text), Is.Null, text);
        }
    }
}
