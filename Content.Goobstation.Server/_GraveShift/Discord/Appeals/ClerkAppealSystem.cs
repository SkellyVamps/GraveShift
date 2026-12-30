// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Goobstation.Server._GraveShift.Discord.Linking;
using Content.Server._GraveShift.Connection;
using Content.Server._GraveShift.Discord;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared.GameTicking;
using Robust.Shared.Configuration;
using Robust.Shared.Network;

namespace Content.Goobstation.Server._GraveShift.Discord.Appeals;

/// <summary>
/// Appeals against bans: a public post, a thread for staff, and the decision.
/// </summary>
/// <remarks>
/// <para>The database is the truth. Whoever changes an appeal writes it there first and then calls <see cref="WorkSoon"/>, which brings
/// the ban and the posts to what the row says. The same runs once a minute and after each login, so neither a fault at Discord nor a
/// restart loses anything.</para>
/// <para>Never in public: other accounts, who banned, who decided, what staff discuss, and anything about a ban that only matched the
/// connection or computer.</para>
/// </remarks>
public sealed partial class ClerkAppealSystem : EntitySystem
{
    private static readonly TimeSpan WorkInterval = TimeSpan.FromMinutes(1);

    [Dependency] private ClerkSystem _clerk = default!;
    [Dependency] private ClerkLinkSystem _links = default!;
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private AppealCodeManager _codes = default!;
    [Dependency] private IBanManager _bans = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    /// <summary>
    /// The appeals that are being worked on, and whether they have to be looked at once more afterwards.
    /// </summary>
    private readonly Dictionary<int, bool> _working = new();

    private DateTimeOffset _nextWork;

    /// <summary>
    /// Whether appeals from another Discord server were looked for since the login.
    /// </summary>
    private bool _tookOver;

    /// <summary>
    /// Whether all three channels are set. If not, nothing about appeals shows anywhere.
    /// </summary>
    public bool IsOn => _clerk.Number(ClerkCVars.AppealChannel) != null
                        && _clerk.Number(ClerkCVars.AppealForum) != null
                        && _clerk.Number(ClerkCVars.AppealStaffChannel) != null;

    public override void Initialize()
    {
        base.Initialize();

        _clerk.AddChannel(ClerkCVars.AppealChannel,
            ClerkPermissions.ViewChannel | ClerkPermissions.SendMessages,
            Loc.GetString("clerk-feature-appeal"));
        _clerk.AddChannel(ClerkCVars.AppealForum,
            ClerkPermissions.ViewChannel | ClerkPermissions.SendMessages | ClerkPermissions.SendInThreads | ClerkPermissions.ManageThreads
            | ClerkPermissions.ReadHistory,
            Loc.GetString("clerk-feature-appeal-forum"),
            ClerkChannelKind.Forum,
            ClerkPermissions.ManageChannels | ClerkPermissions.ManageMessages);
        _clerk.AddChannel(ClerkCVars.AppealStaffChannel,
            ClerkPermissions.ViewChannel | ClerkPermissions.SendMessages | ClerkPermissions.SendInThreads | ClerkPermissions.CreateThreads,
            Loc.GetString("clerk-feature-appeal-staff"));

        InitializeForms();
        InitializePosts();
        InitializeDecisions();

        _codes.Attach(() => IsOn && _clerk.State is ClerkState.Ready or ClerkState.Connecting, () => _clerk.Clock.GetUtcNow());
        _clerk.BecameReady += OnReady;
        _clerk.Heartbeat += OnHeartbeat;
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _codes.Detach();
        _clerk.BecameReady -= OnReady;
        _clerk.Heartbeat -= OnHeartbeat;

        ShutdownForms();
        ShutdownPosts();
        ShutdownDecisions();
    }

    #region Work

    private Task OnReady()
    {
        _nextWork = default;
        _tookOver = false;
        return OnHeartbeat();
    }

    private async Task OnHeartbeat()
    {
        var now = _clerk.Clock.GetUtcNow();
        if (!IsOn || _clerk.State != ClerkState.Ready || now < _nextWork)
            return;

        _nextWork = now + WorkInterval;
        if (!_tookOver)
        {
            var count = await _db.TakeOverBanAppealsAsync(_clerk.Discord.GuildId);
            _tookOver = true;
            if (count > 0)
                _clerk.StaffLog.Notice(Loc.GetString("clerk-appeal-took-over", ("count", count)));
        }

        foreach (var appeal in await _db.GetUnfinishedBanAppealsAsync(_clerk.Discord.GuildId))
        {
            WorkSoon(appeal.Id);
        }
    }

    /// <summary>
    /// Does everything for an appeal that has to be done now. Call it after each change of its row, and do not wait for it.
    /// </summary>
    private void WorkSoon(int id)
    {
        if (_working.ContainsKey(id))
        {
            _working[id] = true;
            return;
        }

        _working[id] = false;
        _clerk.Hand(() => Work(id));
    }

    private async Task Work(int id)
    {
        try
        {
            do
            {
                _working[id] = false;

                // The ban first. It counts even if Discord does not answer.
                await Step(id, FollowBan);
                if (IsOn && _clerk.State == ClerkState.Ready)
                {
                    await Step(id, KeepPosts);
                    await Step(id, ClosePosts);
                }
            } while (_working[id]);
        }
        finally
        {
            _working.Remove(id);
        }
    }

    /// <summary>
    /// Each step gets the row as it is now. A step that fails is tried again by the heartbeat and does not stop the next one.
    /// </summary>
    private async Task Step(int id, Func<BanAppealInfo, Task> step)
    {
        try
        {
            if (await _db.GetBanAppealAsync(id) is { } appeal)
                await step(appeal);
        }
        catch (ClerkException e)
        {
            Log.Warning($"Appeal {id} could not be brought up to date on Discord ({e.Kind}): {e.Message}");
        }
        catch (OperationCanceledException)
        {
            // The connection went away for good. After the next login it goes on.
        }
        catch (Exception e)
        {
            Log.Error($"Error at appeal {id}:\n{e}");
        }
    }

    #endregion

    #region Helpers

    /// <summary>
    /// Whether a ban still counts. Bans go by the real time, not by the clock of the bot.
    /// </summary>
    private static bool IsActive(BanDef ban)
    {
        return ban.Unban == null && (ban.ExpirationTime == null || ban.ExpirationTime > DateTimeOffset.UtcNow);
    }

    /// <summary>
    /// The round that has to end before anything about this ban becomes public, or null.
    /// </summary>
    private int? RoundToWaitFor(BanDef ban)
    {
        return _ticker.RunLevel == GameRunLevel.InRound && ban.RoundIds.Contains(_ticker.RoundId) ? _ticker.RoundId : null;
    }

    /// <summary>
    /// Whether a round is over. After a restart of the server there is another one.
    /// </summary>
    private bool IsOver(int round) => round != _ticker.RoundId || _ticker.RunLevel == GameRunLevel.PostRound;

    /// <summary>
    /// For the buttons and forms of staff: the appeal whose number stands in the custom id. It must have been used at the message of this very
    /// appeal, in the staff channel or its thread. Otherwise the person has been told, and the result is null.
    /// </summary>
    private async Task<BanAppealInfo?> FindForStaff(ClerkCall call)
    {
        if (IsOn
            && int.TryParse(call.Argument, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            && await _db.GetBanAppealAsync(id) is { } appeal
            && appeal.Guild == _clerk.Discord.GuildId
            && (call.Interaction.Channel == _clerk.Number(ClerkCVars.AppealStaffChannel) || call.Interaction.Channel == appeal.StaffThread))
        {
            return appeal;
        }

        await call.Answer(Loc.GetString("clerk-appeal-not-here"));
        return null;
    }

    /// <summary>
    /// A custom id with the number of an appeal.
    /// </summary>
    private static string IdOf(string route, int appeal) => ClerkId.Make(route, appeal.ToString(CultureInfo.InvariantCulture));

    /// <summary>
    /// The tag of the public post.
    /// </summary>
    private string TagOf(BanAppealStatus status) => Loc.GetString("clerk-appeal-tag", ("status", status.ToString()));

    /// <summary>
    /// The name of an account in the game, for staff. It is not ready for Discord yet.
    /// </summary>
    private async Task<string> NameOf(NetUserId account)
    {
        return (await _db.GetPlayerRecordByUserId(account))?.LastSeenUserName ?? account.ToString();
    }

    #endregion
}
