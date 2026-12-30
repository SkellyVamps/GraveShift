// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Server._GraveShift.Discord;
using Content.Server.Database;
using Content.Shared.Administration;

namespace Content.Goobstation.Server._GraveShift.Discord.Appeals;

// Part B: the public post, the message and thread for staff, and the reason of the ban. What stands in them is in
// ClerkAppealSystem.PostTexts.cs, the role "Appellant" in ClerkAppealSystem.Appellants.cs.
public sealed partial class ClerkAppealSystem
{
    private const string ShowReasonRoute = "appeal-post-show";
    private const string WriteReasonRoute = "appeal-post-write";
    private const string ReasonFormRoute = "appeal-post-reason";
    private const string PublicReasonField = "reason";
    private const int MaxPublicReason = 1000;

    /// <summary>
    /// So often the bot makes sure that the posts of an open appeal are still there, although nothing has changed. That also wakes up a
    /// public post that Discord has put away because nobody wrote in it.
    /// </summary>
    private static readonly TimeSpan LookInterval = TimeSpan.FromHours(1);

    /// <summary>
    /// The clock of Discord and ours can differ by a bit.
    /// </summary>
    private static readonly TimeSpan ClockDifference = TimeSpan.FromHours(1);

    private readonly Dictionary<int, PostState> _postStates = new();

    /// <summary>
    /// One at a time, so that a click on "Show the reason" can't replace a careful text that somebody else is just sending in.
    /// </summary>
    private readonly SemaphoreSlim _publishingReason = new(1, 1);

    private DateTimeOffset _nextPostClean;

    /// <summary>
    /// What the bot knows about the posts of an appeal since it logged in. Everything that must not get lost is in the database.
    /// </summary>
    private sealed class PostState
    {
        /// <summary>
        /// What the message for staff says now. Null if that is not known.
        /// </summary>
        public string? Card;

        /// <summary>
        /// The same for the first message of the public post.
        /// </summary>
        public string? Post;

        public DateTimeOffset NextStaffLook;
        public DateTimeOffset NextPublicLook;

        /// <summary>
        /// Before that no second new message for staff is made. Without it, a message on which no thread can hang would be made anew every minute.
        /// </summary>
        public DateTimeOffset NextStaffRemake;

        /// <summary>
        /// How many of the longer messages have arrived in a new thread, so that a fault in between makes none appear twice.
        /// </summary>
        public (ulong Thread, int Count) StaffSent;

        /// <inheritdoc cref="StaffSent"/>
        public (ulong Thread, int Count) PublicSent;

        /// <summary>
        /// Whether a public post was looked for that was opened just before a crash and has to go now.
        /// </summary>
        public bool LookedForLeftover;

        /// <summary>
        /// Whether staff know that the bot can't delete the public post.
        /// </summary>
        public bool ToldStuck;

        public DateTimeOffset UsedAt;
    }

    private void InitializePosts()
    {
        var staff = new ClerkRoute { Need = AdminFlags.Ban, StaffAction = true };
        _clerk.AddButton(ShowReasonRoute, ShowReason, staff);
        _clerk.AddButton(WriteReasonRoute, null, new ClerkRoute { Form = ReasonFormRoute });
        _clerk.AddForm(ReasonFormRoute,
            new ClerkForm(string.Empty,
                Loc.GetString("clerk-appeal-reason-form"),
                [
                    new ClerkFormField(PublicReasonField, Loc.GetString("clerk-appeal-reason-field"))
                    {
                        Long = true,
                        MaxLength = MaxPublicReason,
                        Placeholder = Loc.GetString("clerk-appeal-reason-hint"),
                    },
                ]),
            WriteReason,
            staff);

        // Before the work at the login, which has to look at every post anew.
        _clerk.BecameReady += ForgetPosts;
        _clerk.Heartbeat += CleanPosts;
        InitializeAppellants();
    }

    private void ShutdownPosts()
    {
        _clerk.BecameReady -= ForgetPosts;
        _clerk.Heartbeat -= CleanPosts;
        ShutdownAppellants();
    }

    /// <summary>
    /// While the bot was away somebody may have deleted posts.
    /// </summary>
    private Task ForgetPosts()
    {
        foreach (var state in _postStates.Values)
        {
            state.Card = null;
            state.Post = null;
            state.NextStaffLook = default;
            state.NextPublicLook = default;
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Forgets appeals with which nothing has happened for a while, since they are finished.
    /// </summary>
    private Task CleanPosts()
    {
        var now = _clerk.Clock.GetUtcNow();
        if (now < _nextPostClean)
            return Task.CompletedTask;

        _nextPostClean = now + LookInterval;
        foreach (var id in _postStates.Where(s => now - s.Value.UsedAt > LookInterval).Select(s => s.Key).ToList())
        {
            _postStates.Remove(id);
        }

        return Task.CompletedTask;
    }

    private PostState PostStateOf(BanAppealInfo appeal)
    {
        if (!_postStates.TryGetValue(appeal.Id, out var state))
            _postStates[appeal.Id] = state = new PostState();
        state.UsedAt = _clerk.Clock.GetUtcNow();
        return state;
    }

    /// <summary>
    /// Makes the posts of an appeal that are missing, brings those that are there up to date, and deletes a public post that has to go. It is
    /// called again and again, also for closed appeals, and does nothing if all is right.
    /// </summary>
    private async Task KeepPosts(BanAppealInfo appeal)
    {
        if (appeal.FinishedAt != null)
            return;

        // Staff first, since they have to decide. A fault in one place does not hold up the others.
        await Step(appeal.Id, KeepStaffPosts);
        await Step(appeal.Id, KeepPublicPost);

        // The card has the link to the public post, which may have just been made.
        await Step(appeal.Id, UpdateStaffMessage);
        await Step(appeal.Id, KeepAppellant);
    }

    /// <summary>
    /// Whether a thread was deleted. If the bot can't see its channel either, that says nothing.
    /// </summary>
    private async Task<bool> IsThreadGone(ulong thread, ulong channel)
    {
        return !(await _clerk.Discord.CheckChannel(thread)).Exists && (await _clerk.Discord.CheckChannel(channel)).Exists;
    }

    /// <summary>
    /// Everything that can be seen of a post, for comparing.
    /// </summary>
    private static string PostContent(ClerkPost post)
    {
        var all = new StringBuilder(post.Text);
        foreach (var button in post.Buttons)
        {
            all.Append('\n').Append(button.Id).Append('|').Append(button.Label).Append('|').Append(button.Style).Append('|').Append(button.Disabled);
        }

        return all.ToString();
    }

    #region For staff

    private async Task KeepStaffPosts(BanAppealInfo appeal)
    {
        if (!_clerk.ChannelWorks(ClerkCVars.AppealStaffChannel) || _clerk.Number(ClerkCVars.AppealStaffChannel) is not { } channel)
            return;

        var state = PostStateOf(appeal);
        var now = _clerk.Clock.GetUtcNow();
        if (appeal.IsOpen && now >= state.NextStaffLook)
        {
            // Sending the card again shows whether it is still there.
            state.Card = null;
            if (appeal.StaffThread is { } known && await IsThreadGone(known, channel))
            {
                // Whether a message can get a second thread is not certain, so both are made anew.
                await ForgetStaffPosts(appeal, channel, appeal.StaffMessage);
                appeal = appeal with { StaffMessage = null, StaffThread = null };
            }

            state.NextStaffLook = now + LookInterval;
        }

        if (appeal.StaffMessage != null && !await ShowStaffCard(appeal, channel) && appeal.IsOpen)
        {
            // Somebody has deleted it, or there is another channel now. Its thread may still be there, with all that staff said.
            await _db.SetBanAppealPlaceAsync(appeal.Id, BanAppealPlace.StaffMessage, null);
            appeal = appeal with { StaffMessage = null };
        }

        if (appeal.StaffMessage is not { } message)
        {
            var card = await MakeStaffCard(appeal);
            message = await _clerk.Outbox.Send(channel, card, ClerkPatience.DropWhileOffline);
            if (!await _db.SetBanAppealPlaceAsync(appeal.Id, BanAppealPlace.StaffMessage, message))
                return;

            state.Card = PostContent(card);
        }

        if (appeal.StaffThread == null)
            await OpenStaffThread(appeal, channel, message);
    }

    /// <summary>
    /// Brings the message in the staff channel, with its buttons, to the present state. Nothing happens if it is up to date, was not posted
    /// yet or was deleted.
    /// </summary>
    private async Task UpdateStaffMessage(BanAppealInfo appeal)
    {
        if (_clerk.Number(ClerkCVars.AppealStaffChannel) is { } channel)
            await ShowStaffCard(appeal, channel);
    }

    /// <returns>False if the message is gone.</returns>
    private async Task<bool> ShowStaffCard(BanAppealInfo appeal, ulong channel)
    {
        if (appeal.StaffMessage is not { } message)
            return false;

        var state = PostStateOf(appeal);
        var card = await MakeStaffCard(appeal);
        var text = PostContent(card);
        if (state.Card == text)
            return true;

        try
        {
            await _clerk.Outbox.Edit(channel, message, card, ClerkPatience.DropWhileOffline);
        }
        catch (ClerkException e) when (e.Kind == ClerkErrorKind.Gone)
        {
            // Once is enough for a closed appeal, whose message is not made again.
            state.Card = text;
            return false;
        }

        state.Card = text;
        return true;
    }

    /// <summary>
    /// Opens the thread on the message for staff and writes down everything that they should know. Its number is remembered last, when all of
    /// that has arrived.
    /// </summary>
    private async Task OpenStaffThread(BanAppealInfo appeal, ulong channel, ulong message)
    {
        ulong thread;
        try
        {
            thread = await _clerk.Outbox.Run(channel,
                discord => discord.OpenThread(channel, PostTitle(appeal), message),
                ClerkPatience.DropWhileOffline);
        }
        catch (ClerkException e) when (e.Kind == ClerkErrorKind.Rejected)
        {
            // It has one, only the answer to an earlier try got lost. A thread always has the number of its message.
            thread = message;
        }
        catch (ClerkException e) when (e.Kind == ClerkErrorKind.Gone)
        {
            await ForgetStaffPosts(appeal, channel, null);
            throw;
        }

        var state = PostStateOf(appeal);
        if (state.StaffSent.Thread != thread)
            state.StaffSent = (thread, 0);
        try
        {
            foreach (var text in (await MakeStaffDetails(appeal)).Skip(state.StaffSent.Count))
            {
                await _clerk.Outbox.Send(thread, new ClerkPost(text), ClerkPatience.DropWhileOffline);
                state.StaffSent.Count++;
            }
        }
        catch (ClerkException e) when (e.Kind == ClerkErrorKind.Gone && _clerk.Clock.GetUtcNow() >= state.NextStaffRemake)
        {
            // The thread was deleted before it was finished.
            state.NextStaffRemake = _clerk.Clock.GetUtcNow() + LookInterval;
            await ForgetStaffPosts(appeal, channel, message);
            throw;
        }

        await _db.SetBanAppealPlaceAsync(appeal.Id, BanAppealPlace.StaffThread, thread);
    }

    /// <summary>
    /// Forgets message and thread, so that both are made anew.
    /// </summary>
    /// <param name="message">The old message if it may still be there, to take it away.</param>
    private async Task ForgetStaffPosts(BanAppealInfo appeal, ulong channel, ulong? message)
    {
        await _db.SetBanAppealPlaceAsync(appeal.Id, BanAppealPlace.StaffThread, null);
        await _db.SetBanAppealPlaceAsync(appeal.Id, BanAppealPlace.StaffMessage, null);
        PostStateOf(appeal).StaffSent = default;

        if (message is { } old)
            _ = _clerk.Outbox.Delete(channel, old);
    }

    #endregion

    #region In public

    private async Task KeepPublicPost(BanAppealInfo appeal)
    {
        if (appeal.PostRemoved)
        {
            await RemovePublicPost(appeal);
            return;
        }

        if (!appeal.IsPublic || !_clerk.ChannelWorks(ClerkCVars.AppealForum) || _clerk.Number(ClerkCVars.AppealForum) is not { } forum)
            return;

        if (appeal.ForumThread is not { } thread)
        {
            if (appeal.WaitForRound is not { } round || IsOver(round))
                await OpenPublicPost(appeal, forum);
            return;
        }

        WatchPost(appeal, thread);
        var state = PostStateOf(appeal);
        var now = _clerk.Clock.GetUtcNow();
        if (appeal.IsOpen && now >= state.NextPublicLook)
        {
            state.Post = null;
            state.NextPublicLook = now + LookInterval;
        }

        // A closed one is archived and needs nothing any more, unless it has just been closed and is behind.
        if (!appeal.IsOpen && state.Post == null || await _db.GetBanAsync(appeal.Ban) is not { } ban)
            return;

        var post = new ClerkPost(MakePublicText(appeal, ban));
        if (state.Post == PostContent(post))
            return;

        try
        {
            await ShowPublicPost(appeal, thread, post);
        }
        catch (ClerkException e) when (e.Kind is ClerkErrorKind.Gone or ClerkErrorKind.Rejected && !appeal.IsOpen)
        {
            // Somebody deleted it, or it is put away already.
        }
        catch (ClerkException e) when (e.Kind == ClerkErrorKind.Gone)
        {
            if (await IsThreadGone(thread, forum))
            {
                await _db.SetBanAppealPlaceAsync(appeal.Id, BanAppealPlace.ForumThread, null);
                StopWatchingPost(thread);
                await OpenPublicPost(appeal with { ForumThread = null }, forum);
                return;
            }

            // Only the first message is gone. A new post would take away what the others wrote.
            Log.Warning($"Somebody has deleted the first message in the public post of appeal {appeal.Id}, so it can't be brought up to date.");
        }

        state.Post = PostContent(post);
    }

    private async Task ShowPublicPost(BanAppealInfo appeal, ulong thread, ClerkPost post)
    {
        try
        {
            await _clerk.Outbox.Edit(thread, thread, post, ClerkPatience.DropWhileOffline);
        }
        catch (ClerkException e) when (e.Kind == ClerkErrorKind.Rejected && appeal.IsOpen)
        {
            // Nobody wrote in it for a week, so Discord has put it away. As long as the appeal is open it belongs into the list.
            await _clerk.Outbox.Run(thread, discord => discord.SetThread(thread, null, false), ClerkPatience.DropWhileOffline);
            await _clerk.Outbox.Edit(thread, thread, post, ClerkPatience.DropWhileOffline);
        }
    }

    /// <summary>
    /// Opens the public post, writes the answers of the player into it and shows it to them. Its number is remembered last. If something goes
    /// wrong before that, the next try finds the post by its title and goes on there.
    /// </summary>
    private async Task OpenPublicPost(BanAppealInfo appeal, ulong forum)
    {
        if (await _db.GetBanAsync(appeal.Ban) is not { } ban)
            return;

        var title = PostTitle(appeal);
        var start = PostTitleStart(appeal);
        var since = appeal.CreatedAt - ClockDifference;
        var first = new ClerkPost(MakePublicText(appeal, ban));
        var tag = await FindPostTag(forum, appeal.Status);

        // Looking first is what makes it safe to try this several times.
        var (thread, isNew) = await _clerk.Outbox.Run(forum,
            async discord => await discord.FindForumPost(forum, start, since) is { } found
                ? (found, false)
                : (await discord.OpenForumPost(forum, title, first, tag), true),
            ClerkPatience.DropWhileOffline);

        var state = PostStateOf(appeal);
        if (state.PublicSent.Thread != thread)
            state.PublicSent = (thread, 0);
        foreach (var text in MakePublicAnswers(appeal).Skip(state.PublicSent.Count))
        {
            await _clerk.Outbox.Send(thread, new ClerkPost(text), ClerkPatience.DropWhileOffline);
            state.PublicSent.Count++;
        }

        if (appeal.Discord is { } user)
        {
            try
            {
                await _clerk.Outbox.Run(thread, discord => discord.AddToThread(thread, user), ClerkPatience.DropWhileOffline);
            }
            catch (ClerkException e) when (e.Kind is ClerkErrorKind.Gone or ClerkErrorKind.Forbidden or ClerkErrorKind.Rejected)
            {
                // They have left the Discord server. The post is there all the same.
            }
        }

        // What a post says that was found again is not known.
        state.Post = isNew ? PostContent(first) : string.Empty;
        state.NextPublicLook = _clerk.Clock.GetUtcNow() + LookInterval;
        if (await _db.SetBanAppealPlaceAsync(appeal.Id, BanAppealPlace.ForumThread, thread))
        {
            // The reason may have been released, or the data removed, while the post was made.
            await Step(appeal.Id, KeepPublicPost);
            return;
        }

        // The ban was deleted in the meantime, and the appeal with it.
        await _clerk.Outbox.Run(thread, discord => discord.DeleteThread(thread), ClerkPatience.DropWhileOffline);
    }

    /// <summary>
    /// The tag for a state, or null if the forum does not have the tags and the bot can't make them. The post works without.
    /// </summary>
    private async Task<string?> FindPostTag(ulong forum, BanAppealStatus status)
    {
        var tags = Enum.GetValues<BanAppealStatus>().Select(TagOf).ToList();
        try
        {
            await _clerk.Outbox.Run(forum, discord => discord.EnsureTags(forum, tags), ClerkPatience.DropWhileOffline);
            return TagOf(status);
        }
        catch (ClerkException e) when (e.Kind is ClerkErrorKind.Forbidden or ClerkErrorKind.Rejected)
        {
            return null;
        }
    }

    /// <summary>
    /// The person had their data removed, so the public post goes, with everything that others wrote in it.
    /// </summary>
    private async Task RemovePublicPost(BanAppealInfo appeal)
    {
        var state = PostStateOf(appeal);
        var thread = appeal.ForumThread;
        if (thread == null)
        {
            // The server may have stopped between opening the post and remembering its number.
            if (appeal.ByConnection || state.LookedForLeftover || _clerk.Number(ClerkCVars.AppealForum) is not { } forum)
                return;

            thread = await _clerk.Discord.FindForumPost(forum, PostTitleStart(appeal), appeal.CreatedAt - ClockDifference);
            state.LookedForLeftover = true;
        }

        if (thread is not { } old)
            return;

        StopWatchingPost(old);
        try
        {
            await _clerk.Outbox.Run(old, discord => discord.DeleteThread(old), ClerkPatience.DropWhileOffline);
        }
        catch (ClerkException e) when (e.Kind == ClerkErrorKind.Gone)
        {
            // Somebody was faster.
        }
        catch (ClerkException e) when (e.Kind is ClerkErrorKind.Forbidden or ClerkErrorKind.Rejected)
        {
            state.LookedForLeftover = false;
            if (!state.ToldStuck)
            {
                state.ToldStuck = true;
                _clerk.StaffLog.Notice(Loc.GetString("clerk-appeal-post-stuck", ("number", PostNumber(appeal.Id))));
            }

            throw;
        }

        await _db.SetBanAppealPlaceAsync(appeal.Id, BanAppealPlace.ForumThread, null);
    }

    #endregion

    #region The reason of the ban

    /// <summary>
    /// The buttons for what the public post says about the reason. There are none if there is no public post that could say it.
    /// </summary>
    private IEnumerable<ClerkButton> ReasonButtons(BanAppealInfo appeal)
    {
        if (appeal is not { IsOpen: true, IsPublic: true })
            yield break;

        if (appeal.PublicReason == null)
            yield return new ClerkButton(IdOf(ShowReasonRoute, appeal.Id), Loc.GetString("clerk-appeal-button-show"));
        yield return new ClerkButton(IdOf(WriteReasonRoute, appeal.Id),
            Loc.GetString(appeal.PublicReason == null ? "clerk-appeal-button-write" : "clerk-appeal-button-change"));
    }

    private async Task ShowReason(ClerkCall call)
    {
        if (await FindForStaff(call) is { } appeal)
            await PublishReason(call, appeal, null);
    }

    private async Task WriteReason(ClerkCall call)
    {
        if (await FindForStaff(call) is not { } appeal)
            return;

        if (call.Text(PublicReasonField) is not { } text || ClerkText.OneLine(text) == string.Empty)
            await call.Answer(Loc.GetString("clerk-appeal-reason-empty"));
        else
            await PublishReason(call, appeal, text.Length > MaxPublicReason ? text[..MaxPublicReason] : text);
    }

    /// <param name="typed">The version for the public. Null for the reason as it stands in the ban.</param>
    private Task PublishReason(ClerkCall call, BanAppealInfo appeal, string? typed)
    {
        var log = Loc.GetString("clerk-appeal-reason-log",
            ("typed", typed != null),
            ("number", PostNumber(appeal.Id)),
            ("ban", PostNumber(appeal.Ban)),
            ("text", ClerkText.OneLine(typed ?? string.Empty)));
        return _clerk.Actions.DoNow(call,
            new ClerkAction(string.Empty, log, _ => PublishReasonNow(appeal.Id, typed))
            {
                Check = async asked => (await FindPublicReason(asked.Actor!, appeal.Id, typed)).Refusal,
            });
    }

    private async Task<ClerkOutcome> PublishReasonNow(int id, string? typed)
    {
        await _publishingReason.WaitAsync();
        try
        {
            // Who asks was checked a moment ago. Somebody else may have been faster, though.
            var (refusal, reason) = await FindPublicReason(null, id, typed);
            if (refusal != null)
                return new ClerkOutcome(refusal, false);
            if (!await _db.SetBanAppealPublicReasonAsync(id, reason))
                return new ClerkOutcome(Loc.GetString("clerk-appeal-reason-no-post"), false);
        }
        finally
        {
            _publishingReason.Release();
        }

        WorkSoon(id);
        var appeal = await _db.GetBanAppealAsync(id);
        return new ClerkOutcome(Loc.GetString("clerk-appeal-reason-done", ("waits", appeal?.ForumThread == null)));
    }

    /// <summary>
    /// What the public post is going to say, or why it can't be changed now.
    /// </summary>
    /// <param name="staff">Who asks. Null if that was checked already.</param>
    private async Task<(string? Refusal, string Reason)> FindPublicReason(ClerkActor? staff, int id, string? typed)
    {
        if (await _db.GetBanAppealAsync(id) is not { IsPublic: true } appeal || await _db.GetBanAsync(appeal.Ban) is not { } ban)
            return (Loc.GetString("clerk-appeal-reason-no-post"), string.Empty);
        if (!appeal.IsOpen)
            return (Loc.GetString("clerk-appeal-reason-closed"), string.Empty);

        // The same rules as for a decision: nobody may touch a ban of their own.
        if (staff != null && (await CheckBanOfAppeal(staff, appeal)).Refusal is { } refusal)
            return (refusal, string.Empty);

        if (typed != null)
            return (null, typed);

        // The button of an old message must not put the full reason in the place of a careful version.
        if (appeal.PublicReason != null)
            return (Loc.GetString("clerk-appeal-reason-there"), string.Empty);

        return ClerkText.OneLine(ban.Reason) == string.Empty
            ? (Loc.GetString("clerk-appeal-reason-none"), string.Empty)
            : (null, ban.Reason);
    }

    #endregion

    /// <summary>
    /// A number for a text, without the separators that the language would put into it.
    /// </summary>
    private static string PostNumber(int number) => number.ToString(CultureInfo.InvariantCulture);
}
