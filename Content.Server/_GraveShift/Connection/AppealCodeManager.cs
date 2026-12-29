// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Server.Database;
using Content.Shared.CCVar;
using Robust.Shared.Configuration;
using Robust.Shared.Network;

namespace Content.Server._GraveShift.Connection;

/// <summary>
/// A code from the ban screen. It proves that somebody owns the account that was refused.
/// </summary>
/// <param name="Bans">
/// The numbers of the bans that refused the account, also those that only match its connection or computer. No address is kept.
/// </param>
public sealed record AppealCode(string Code, NetUserId Account, string Name, IReadOnlyList<int> Bans, DateTimeOffset Until);

/// <summary>
/// The codes on the ban screen, with which somebody who never linked their account can appeal on Discord. They are only in memory, one for
/// each account. Main thread only.
/// </summary>
/// <remarks>
/// Never write a code into a log or into the database. The engine logs why it ends a connection, so a code must not stand there either. Whoever
/// is refused at the door is only logged like that with the log level "debug", which is not the normal one.
/// </remarks>
public sealed partial class AppealCodeManager
{
    /// <summary>
    /// Without 0, 1, I, L and O, which look alike.
    /// </summary>
    private const string Signs = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    private const int HalfLength = 5;

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private ILocalizationManager _loc = default!;
    [Dependency] private ILogManager _logs = default!;

    private readonly Dictionary<NetUserId, AppealCode> _codes = new();

    private Func<bool>? _isOn;
    private Func<DateTimeOffset>? _now;

    /// <summary>
    /// The bot is there. Without this no code is made.
    /// </summary>
    /// <param name="isOn">Whether appeals can be sent in now.</param>
    /// <param name="now">The clock of the bot.</param>
    public void Attach(Func<bool> isOn, Func<DateTimeOffset> now)
    {
        _isOn = isOn;
        _now = now;
    }

    public void Detach()
    {
        _isOn = null;
        _now = null;
    }

    /// <summary>
    /// Adds the code to what a banned person reads. It never throws: after any fault the text comes back as it was, and the person stays
    /// refused.
    /// </summary>
    /// <param name="bans">All bans that refuse the account.</param>
    public string AddTo(string message, NetUserId account, string name, LoginType login, IReadOnlyList<BanDef> bans)
    {
        try
        {
            // Anybody can call themselves anything as a guest, so only the account service proves who somebody is.
            if (login != LoginType.LoggedIn || _isOn?.Invoke() != true || _now == null)
                return message;

            var numbers = bans.Select(ban => ban.Id).OfType<int>().ToList();
            return numbers.Count == 0 ? message : $"{message.TrimEnd()}\n\n{Describe(message, GetCode(account, name, numbers, _now()))}";
        }
        catch (Exception e)
        {
            _logs.GetSawmill("appeal_codes").Error($"A banned player got no code for an appeal:\n{e}");
            return message;
        }
    }

    /// <summary>
    /// Adds how to get a code to what somebody reads who is banned while they play. It has no code itself, see the remark above. It never throws.
    /// </summary>
    public string AddHint(string message, LoginType login)
    {
        try
        {
            return login != LoginType.LoggedIn || _isOn?.Invoke() != true
                ? message
                : $"{message.TrimEnd()}\n\n{AddLink(message, _loc.GetString("ban-screen-appeal-hint"))}";
        }
        catch (Exception e)
        {
            _logs.GetSawmill("appeal_codes").Error($"A banned player was not told how to appeal:\n{e}");
            return message;
        }
    }

    private string Describe(string message, AppealCode code)
    {
        return AddLink(message,
            _loc.GetString("ban-screen-appeal-code",
                ("code", $"{code.Code[..HalfLength]}-{code.Code[HalfLength..]}"),
                ("time", code.Until.UtcDateTime.ToString("f"))));
    }

    private string AddLink(string message, string text)
    {
        // The game itself only names the address for bans without an end.
        var link = _cfg.GetCVar(CCVars.InfoLinksAppeal);
        return string.IsNullOrWhiteSpace(link) || message.Contains(link)
            ? text
            : $"{_loc.GetString("ban-screen-appeal-link", ("link", link))}\n{text}";
    }

    /// <summary>
    /// The code of an account, the same one as long as it can be used, so that connecting again does not spoil a copied one.
    /// </summary>
    private AppealCode GetCode(NetUserId account, string name, List<int> bans, DateTimeOffset now)
    {
        foreach (var old in _codes.Values.Where(c => c.Until <= now).ToList())
        {
            _codes.Remove(old.Account);
        }

        var code = _codes.TryGetValue(account, out var known)
            ? known with { Name = name, Bans = known.Bans.Union(bans).ToList() }
            : new AppealCode(MakeCode(), account, name, bans, now + TimeSpan.FromHours(_cfg.GetCVar(ClerkCVars.AppealCodeHours)));
        _codes[account] = code;
        return code;
    }

    private string MakeCode()
    {
        string code;
        do
        {
            code = RandomNumberGenerator.GetString(Signs, HalfLength * 2);
        } while (TryGet(code, out _));

        return code;
    }

    private bool TryGet(string code, [NotNullWhen(true)] out AppealCode? found)
    {
        found = _codes.Values.FirstOrDefault(c => c.Code == code);
        return found != null;
    }

    [GeneratedRegex("(?<![A-Z0-9])([A-Z2-9]{5})-?([A-Z2-9]{5})(?![A-Z0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex CodeInText();

    /// <summary>
    /// The code that somebody typed, or null if it is wrong, used or too old. The caller counts wrong tries.
    /// </summary>
    /// <param name="typed">Small letters, spaces and the text around the code do no harm.</param>
    public AppealCode? Find(string typed)
    {
        if (_now == null)
            return null;

        var text = typed.ToUpperInvariant();
        var bare = string.Concat(text.Where(char.IsAsciiLetterOrDigit));
        var tries = CodeInText().Matches(text).Select(m => m.Groups[1].Value + m.Groups[2].Value).Append(bare);
        foreach (var code in tries)
        {
            if (TryGet(code, out var found) && found.Until > _now())
                return found;
        }

        return null;
    }

    /// <summary>
    /// An appeal was sent in with this code, so it is good for nothing more.
    /// </summary>
    public void UseUp(AppealCode code)
    {
        // The account may have got a new one in the meantime.
        if (_codes.TryGetValue(code.Account, out var known) && known.Code == code.Code)
            _codes.Remove(code.Account);
    }
}
