// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared;
using Robust.Shared.Configuration;

namespace Content.Goobstation.Client._GraveShift.Network;

/// <summary>
/// GraveShift's own defaults for engine network settings on the client. They are defaults only: a value the
/// player sets in their config file, on the command line or in the console wins.
/// </summary>
public static class ClientNetworkDefaults
{
    /// <summary>
    /// Seconds the client gives the first address of a host name (IPv6, when the name has one) before it
    /// also tries the second (IPv4). The engine's default is 0.025.
    /// </summary>
    /// <remarks>
    /// Works around an engine fault without changing the engine. The engine starts the second attempt from a
    /// background thread, which adds to a list the main thread may be reading at that moment, and the client
    /// then dies with "Collection was modified" (NetManager.ProcessPackets). With 25 ms a connect to a host
    /// name with both kinds of address starts the second attempt whenever the first has not completed within
    /// 25 ms, which over the internet is the usual case. With 5 seconds it starts only when the first address has not answered by then or
    /// has failed, so a player whose first address works never reaches the faulty code. The fault itself
    /// remains for the others. The price: a player whose IPv6 route is dead waits up to this long before
    /// IPv4 is tried. 5 seconds leaves room for the first attempt's own resend at 3 seconds
    /// (net.handshake_interval) and is well inside the 15 seconds after which the first attempt gives up.
    /// </remarks>
    public const float HappyEyeballsDelay = 5f;

    public static void Apply(IConfigurationManager cfg)
    {
        cfg.OverrideDefault(CVars.NetHappyEyeballsDelay, HappyEyeballsDelay);
    }
}
