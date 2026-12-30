// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Status;
using Robust.Server.ServerStatus;
using Robust.Shared.Configuration;

namespace Content.Goobstation.Server._GraveShift.Status;

/// <summary>
/// Leaves the questions of a monitor out of the log. The engine writes one line for each request and can't choose by address, so
/// while an address is set, its own lines are switched off and the same lines are written here, except for those addresses.
/// </summary>
public sealed partial class StatusLogFilter
{
    private const string EngineSawmill = "statushost.http";
    private const string OwnSawmill = "statushost.requests";

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private ILogManager _log = default!;
    [Dependency] private IStatusHost _host = default!;

    private ISawmill _sawmill = default!;

    /// <summary>
    /// Read by the threads that answer requests, so it is only ever replaced as a whole.
    /// </summary>
    private volatile HashSet<IPAddress> _quiet = new();

    /// <summary>
    /// Has to run before the engine starts its status server: only then is this asked before the engine has answered.
    /// </summary>
    public void Initialize()
    {
        IoCManager.InjectDependencies(this);
        _sawmill = _log.GetSawmill(OwnSawmill);
        _cfg.OnValueChanged(StatusLogCVars.QuietAddresses, SetAddresses, true);
        _host.AddHandler(LogRequest);
    }

    private void SetAddresses(string text)
    {
        var before = _quiet.Count;
        _quiet = Read(text, out var wrong);
        foreach (var part in wrong)
        {
            _sawmill.Error($"\"{part}\" in status.quiet_addresses is not an IP address, so it is left out.");
        }

        if (_quiet.Count > 0)
            _log.GetSawmill(EngineSawmill).Level = LogLevel.Warning;
        else if (before > 0)
            _log.GetSawmill(EngineSawmill).Level = null;
    }

    private Task<bool> LogRequest(IStatusHandlerContext context)
    {
        var quiet = _quiet;
        if (quiet.Count > 0 && !IsQuiet(quiet, context.RequestMethod, context.Url.AbsolutePath, context.RemoteEndPoint.Address))
            _sawmill.Info($"{context.RequestMethod} {context.Url.PathAndQuery} from {context.RemoteEndPoint}");

        // Never answered here.
        return Task.FromResult(false);
    }

    public static HashSet<IPAddress> Read(string text, out List<string> wrong)
    {
        var addresses = new HashSet<IPAddress>();
        wrong = new List<string>();
        foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // "5" would be read as 0.0.0.5.
            if (IPAddress.TryParse(part, out var address) && (part.Contains(':') || part.Split('.').Length == 4))
                addresses.Add(Plain(address));
            else
                wrong.Add(part);
        }

        return addresses;
    }

    public static bool IsQuiet(HashSet<IPAddress> quiet, HttpMethod method, string path, IPAddress address)
    {
        return (method == HttpMethod.Get || method == HttpMethod.Head) && path == "/status" && quiet.Contains(Plain(address));
    }

    private static IPAddress Plain(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
}
