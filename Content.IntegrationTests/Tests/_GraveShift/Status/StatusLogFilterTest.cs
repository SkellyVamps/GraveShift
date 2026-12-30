// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Net;
using System.Net.Http;
using Content.Goobstation.Server._GraveShift.Status;

namespace Content.IntegrationTests.Tests._GraveShift.Status;

[TestFixture]
[TestOf(typeof(StatusLogFilter))]
public sealed class StatusLogFilterTest
{
    [Test]
    [TestCase("GET", "/status", "192.0.2.5", true)]
    [TestCase("HEAD", "/status", "192.0.2.5", true)]
    [TestCase("GET", "/status", "::ffff:192.0.2.5", true)]
    [TestCase("GET", "/status", "2001:db8::1", true)]
    [TestCase("GET", "/status", "192.0.2.50", false)]
    [TestCase("GET", "/info", "192.0.2.5", false)]
    [TestCase("POST", "/status", "192.0.2.5", false)]
    public void OnlyTheMonitorIsQuiet(string method, string path, string address, bool quiet)
    {
        var addresses = StatusLogFilter.Read(" 192.0.2.5, 2001:db8::1,", out var wrong);
        Assert.That(wrong, Is.Empty);
        Assert.That(StatusLogFilter.IsQuiet(addresses, new HttpMethod(method), path, IPAddress.Parse(address)), Is.EqualTo(quiet));
    }

    [Test]
    public void WrongAddresses()
    {
        var addresses = StatusLogFilter.Read("5, localhost, 192.0.2.5:80, 192.0.2.6", out var wrong);
        Assert.That(wrong, Is.EqualTo(new[] { "5", "localhost", "192.0.2.5:80" }));
        Assert.That(addresses.Single(), Is.EqualTo(IPAddress.Parse("192.0.2.6")));
        Assert.That(StatusLogFilter.Read("", out _), Is.Empty);
    }
}
