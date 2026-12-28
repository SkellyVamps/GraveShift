// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading;
using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Roleplay;
using Content.Server.Discord;
using Content.Server.GameTicking;
using Content.Shared._GraveShift.Roleplay;
using Content.Shared.GameTicking;
using Robust.Shared.Asynchronous;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.Goobstation.Server._GraveShift.Roleplay;

// Tells Discord when new rounds get another roleplay level.
public sealed partial class RoleplayLevelSystem
{
    /// <summary>
    /// Holds the level that Discord was told last, so that a restart neither repeats nor misses a change.
    /// </summary>
    public static readonly ResPath AnnouncedFile = new("/graveshift_roleplay_level.txt");

    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(5);
    private const int MaxTries = 3;
    private const int MaxMessageLength = 2000; // Discord's own limit.

    private static readonly Color LightColor = Color.FromHex("#5E6670");
    private static readonly Color MediumColor = Color.FromHex("#F2A33A");

    [Dependency] private DiscordWebhook _discord = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private ITaskManager _tasks = default!;

    /// <summary>
    /// Sends a message to a webhook and tells whether it arrived. Tests replace it.
    /// </summary>
    public Func<string, WebhookPayload, Task<bool>> SendToDiscord = default!;

    private Timer? _discordTimer;
    private RoleplaySchedule? _currentSettings;
    private string _webhook = string.Empty;
    private RoleplayLevel? _announced;
    private bool _sending;
    private int _failures;
    private DateTimeOffset _nextTry;

    private void InitializeDiscord()
    {
        SendToDiscord = PostToWebhook;

        // The settings are read once and not at every check, because each reading logs what is wrong with them.
        Subs.CVar(_cfg, RoleplayLevelCVars.Mode, _ => _currentSettings = null);
        Subs.CVar(_cfg, RoleplayLevelCVars.MediumStart, _ => _currentSettings = null);
        Subs.CVar(_cfg, RoleplayLevelCVars.MediumEnd, _ => _currentSettings = null);
        Subs.CVar(_cfg, RoleplayLevelCVars.TimeZone, _ => _currentSettings = null);
        Subs.CVar(_cfg, RoleplayLevelCVars.DiscordWebhook, url =>
        {
            _webhook = url.Trim();
            _failures = 0;
            _nextTry = default;
        }, true);

        // An empty server is paused and doesn't update its systems, but the level changes there too.
        _discordTimer = new Timer(_ => _tasks.RunOnMainThread(CheckDiscord), null, CheckInterval, CheckInterval);
    }

    private void ShutdownDiscord()
    {
        _discordTimer?.Dispose();
        _discordTimer = null;
    }

    /// <summary>
    /// Announces the level that a new round would get now, if it is not the one that was announced last.
    /// </summary>
    public async void CheckDiscord()
    {
        // The last call of the timer can arrive after the shutdown.
        if (_discordTimer == null || _sending || _webhook == string.Empty)
            return;

        try
        {
            _sending = true;
            var now = Clock.GetUtcNow();
            _currentSettings ??= ReadSettings();
            var info = _currentSettings.At(now);

            _announced ??= ReadAnnounced();
            if (_announced == null)
            {
                // The first start with a webhook. Nothing has changed yet.
                SaveAnnounced(info.Level);
                return;
            }

            if (_announced == info.Level || now < _nextTry)
                return;

            if (await SendToDiscord(_webhook, CreateAnnouncement(info, _currentSettings.NextChange(now))))
            {
                SaveAnnounced(info.Level);
                return;
            }

            if (++_failures < MaxTries)
            {
                _nextTry = now + RetryDelay;
                return;
            }

            Log.Error($"Could not announce the roleplay level {info.Level} on Discord. Check {RoleplayLevelCVars.DiscordWebhook.Name}.");
            SaveAnnounced(info.Level);
        }
        catch (Exception e)
        {
            Log.Error($"Error while announcing the roleplay level on Discord:\n{e}");
            _nextTry = Clock.GetUtcNow() + RetryDelay;
        }
        finally
        {
            _sending = false;
        }
    }

    private WebhookPayload CreateAnnouncement(RoleplayLevelInfo info, DateTimeOffset? nextChange)
    {
        // A lobby that waits for its first player still takes the new level. Any other lobby or round keeps its own.
        var waiting = _awaitingFirstPlayer && _ticker.RunLevel == GameRunLevel.PreRoundLobby;
        RoleplayLevel? running = waiting || Current.Level == info.Level ? null : Current.Level;
        if (OwnMessage(info.Level, running, nextChange) is { } message)
        {
            // Only roles, so that a server owner can ping one by writing it into the message.
            var own = new WebhookPayload { Content = message };
            own.AllowedMentions.AllowRoleMentions();
            return own;
        }

        var (title, text) = RoleplayLevelText.Discord(info, running, nextChange);
        var color = info.Level == RoleplayLevel.Medium ? MediumColor : LightColor;

        return new WebhookPayload
        {
            Embeds =
            [
                new WebhookEmbed
                {
                    Title = title,
                    Description = text,
                    Color = color.ToArgb() & 0xFFFFFF, // Discord takes no alpha.
                },
            ],
        };
    }

    /// <summary>
    /// The message that the server owner has written for a level, or null to use the built-in one.
    /// </summary>
    private string? OwnMessage(RoleplayLevel level, RoleplayLevel? running, DateTimeOffset? nextChange)
    {
        var setting = level == RoleplayLevel.Medium ? RoleplayLevelCVars.DiscordMediumMessage : RoleplayLevelCVars.DiscordLightMessage;
        var message = _cfg.GetCVar(setting)
            .Replace("\\n", "\n") // Start-up variables can't have real line breaks.
            .Replace("{next}", nextChange is { } next ? RoleplayLevelText.DiscordTime(next) : string.Empty)
            .Replace("{round}", running is { } old ? RoleplayLevelText.DiscordRunning(old) : string.Empty)
            .Trim();

        if (message == string.Empty)
            return null;

        if (message.Length <= MaxMessageLength)
            return message;

        Log.Error($"{setting.Name} is longer than the {MaxMessageLength} characters that Discord allows. Using the built-in message.");
        return null;
    }

    private async Task<bool> PostToWebhook(string url, WebhookPayload payload)
    {
        if (await _discord.GetWebhook(url) is not { } data)
            return false;

        using var response = await _discord.CreateMessage(data.ToIdentifier(), payload);
        return response.IsSuccessStatusCode;
    }

    private RoleplayLevel? ReadAnnounced()
    {
        if (!_resources.UserData.Exists(AnnouncedFile))
            return null;

        return Enum.TryParse<RoleplayLevel>(_resources.UserData.ReadAllText(AnnouncedFile).Trim(), out var level) ? level : null;
    }

    private void SaveAnnounced(RoleplayLevel level)
    {
        // Remembered first: if the file can't be written, the message is still sent only once until the next restart.
        _announced = level;
        _failures = 0;
        _nextTry = default;
        _resources.UserData.WriteAllText(AnnouncedFile, level.ToString());
    }
}
