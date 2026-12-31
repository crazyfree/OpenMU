// <copyright file="LoginCheckPlugInTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Net;
using System.Net.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.PlugIns.LoginCheck;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests for the <see cref="LoginCheckPlugIn"/> and its helper classes.
/// </summary>
[TestFixture]
public class LoginCheckPlugInTests
{
    private const string VpnIp = "2.26.88.1";
    private const string DataCenterIp = "1.12.3.4";
    private const string NormalIp = "203.0.113.7";

    /// <summary>
    /// The first and last address of a range are found, their neighbours aren't.
    /// </summary>
    [TestCase("10.0.0.0", true)]
    [TestCase("10.0.0.255", true)]
    [TestCase("9.255.255.255", false)]
    [TestCase("10.0.1.0", false)]
    [TestCase("10.0.2.5", true)]
    [TestCase("10.0.2.6", false)]
    [TestCase("172.16.200.1", true)]
    [TestCase("255.255.255.255", true)]
    [TestCase("0.0.0.0", false)]
    [TestCase("::ffff:10.0.0.7", true)]
    [TestCase("2001:db8::1", false)]
    public void RangeListFindsAddresses(string address, bool expected)
    {
        var list = IpRangeList.Parse("# comment\n10.0.0.0/24\r\n10.0.2.5\n\n172.16.0.0/12\n172.16.1.0/24\n255.255.255.0/24\n2001:db8::/32\n1.2.3.4/40\nnonsense");

        Assert.That(list.Contains(IPAddress.Parse(address)), Is.EqualTo(expected));
        Assert.That(list.Count, Is.EqualTo(4), "The nested range is merged, invalid lines are ignored.");
    }

    /// <summary>
    /// The report of the mobile app is read from the serial.
    /// </summary>
    [TestCase("MC1A000000000000", "Android", null, "no", "no", "no")]
    [TestCase("MC1A0A7K2M9QX4TB", "Android", "7K2M9QX4TB", "yes (ComputerProcessor)", "yes", "no")]
    [TestCase("MC1A07000000000Z", "Android", "000000000Z", "yes (EmulatorDevice, ComputerProcessor, EmulatorFiles)", "no", "no")]
    [TestCase("MC1A187K2M9QX4TB", "Android", "7K2M9QX4TB", "no", "yes", "yes")]
    [TestCase("MC1I007K2M9QX4TB", "iOS", "7K2M9QX4TB", "not checked", "not checked", "not checked")]
    public void ReportIsParsed(string serial, string platform, string? deviceId, string emulator, string vpn, string mobileData)
    {
        var report = ClientReport.TryParse(serial);

        Assert.That(report, Is.Not.Null);
        Assert.That(
            (report!.Platform, report.DeviceId, report.Emulator, report.Vpn, report.MobileData),
            Is.EqualTo((platform, deviceId, emulator, vpn, mobileData)));
    }

    /// <summary>
    /// Other serials contain no report.
    /// </summary>
    [TestCase(null)]
    [TestCase("")]
    [TestCase("k1Pk2jcET48mxL3b")]
    [TestCase("MC1X000000000000")]
    [TestCase("MC1AZZ0000000000")]
    [TestCase("MC1A00")]
    [TestCase("MC1A00000000000\n")]
    [TestCase("MC1A007k2m9qx4tb")]
    [TestCase("MC1A00ILOU000000")]
    public void OtherSerialsAreIgnored(string? serial)
    {
        Assert.That(ClientReport.TryParse(serial), Is.Null);
    }

    /// <summary>
    /// Each login is logged with the network of its address and the report of the app.
    /// </summary>
    [TestCase(VpnIp, "MC1A187K2M9QX4TB", "network: VPN, app: Android, device: 7K2M9QX4TB, emulator: no, VPN on device: yes, mobile data: yes.")]
    [TestCase(DataCenterIp, "MC1A020000000000", "network: data center, app: Android, device: unknown, emulator: yes (ComputerProcessor), VPN on device: no, mobile data: no.")]
    [TestCase(NormalIp, "k1Pk2jcET48mxL3b", "network: normal, app: PC or old mobile version, device: unknown, emulator: unknown, VPN on device: unknown, mobile data: unknown.")]
    public async ValueTask LoginIsLoggedAsync(string ipAddress, string serial, string expected)
    {
        var plugIn = new LoginCheckPlugIn(CreateSource("2.26.88.0/22"), CreateSource("1.12.0.0/14\n2.26.0.0/16"));
        var player = await CreatePlayerAsync(ipAddress, serial).ConfigureAwait(false);

        await plugIn.PlayerStateChangedAsync(player, PlayerState.LoginScreen, PlayerState.Authenticated).ConfigureAwait(false);
        await plugIn.LastCheck.ConfigureAwait(false);

        Assert.That(player.Messages, Has.Some.EqualTo($"Login check: account [tester], IP {ipAddress}, {expected}"));
    }

    /// <summary>
    /// A login is logged as well when the lists can't be loaded.
    /// </summary>
    [Test]
    public async ValueTask LoginIsLoggedWithoutListsAsync()
    {
        var broken = new IpRangeListSource(_ => throw new HttpRequestException("offline"), TimeProvider.System);
        var plugIn = new LoginCheckPlugIn(broken, broken);
        var player = await CreatePlayerAsync(NormalIp, null).ConfigureAwait(false);

        await plugIn.PlayerStateChangedAsync(player, PlayerState.LoginScreen, PlayerState.Authenticated).ConfigureAwait(false);
        await plugIn.LastCheck.ConfigureAwait(false);

        Assert.That(player.Messages, Has.Some.Contains("network: unknown"));
    }

    /// <summary>
    /// The login doesn't wait until the lists are loaded.
    /// </summary>
    [Test]
    public async ValueTask LoginDoesNotWaitForTheListsAsync()
    {
        var download = new TaskCompletionSource<string>();
        var source = new IpRangeListSource(_ => download.Task, TimeProvider.System);
        var plugIn = new LoginCheckPlugIn(source, CreateSource("1.12.0.0/14"));
        var player = await CreatePlayerAsync(VpnIp, null).ConfigureAwait(false);

        await plugIn.PlayerStateChangedAsync(player, PlayerState.LoginScreen, PlayerState.Authenticated).ConfigureAwait(false);
        Assert.That(plugIn.LastCheck.IsCompleted, Is.False);

        download.SetResult("2.26.88.0/22");
        await plugIn.LastCheck.ConfigureAwait(false);
        Assert.That(player.Messages, Has.Some.Contains("network: VPN"));
    }

    /// <summary>
    /// Returning to the character selection is no login.
    /// </summary>
    [Test]
    public async ValueTask OtherStateChangesAreNotLoggedAsync()
    {
        var plugIn = new LoginCheckPlugIn(CreateSource("2.26.88.0/22"), CreateSource("1.12.0.0/14"));
        var player = await CreatePlayerAsync(VpnIp, null).ConfigureAwait(false);

        await plugIn.PlayerStateChangedAsync(player, PlayerState.EnteredWorld, PlayerState.Authenticated).ConfigureAwait(false);
        await plugIn.PlayerStateChangedAsync(player, PlayerState.Initial, PlayerState.LoginScreen).ConfigureAwait(false);
        await plugIn.LastCheck.ConfigureAwait(false);

        Assert.That(player.Messages, Has.None.Contains("Login check"));
    }

    /// <summary>
    /// A list is downloaded once a day. When that fails, the previous list stays in use and the download is
    /// tried again later.
    /// </summary>
    [Test]
    public async ValueTask ListIsRefreshedDailyAsync()
    {
        var time = new ManualTimeProvider();
        var downloads = 0;
        var fail = false;
        var source = new IpRangeListSource(
            _ =>
            {
                downloads++;
                return fail ? throw new HttpRequestException("offline") : Task.FromResult("10.0.0.0/8");
            },
            time);

        var first = await source.GetAsync("a", NullLogger.Instance).ConfigureAwait(false);
        time.Now += TimeSpan.FromHours(23);
        Assert.That(await source.GetAsync("a", NullLogger.Instance).ConfigureAwait(false), Is.SameAs(first));
        Assert.That(downloads, Is.EqualTo(1));

        fail = true;
        time.Now += TimeSpan.FromHours(2);
        Assert.That(await source.GetAsync("a", NullLogger.Instance).ConfigureAwait(false), Is.SameAs(first));
        Assert.That(await source.GetAsync("a", NullLogger.Instance).ConfigureAwait(false), Is.SameAs(first));
        Assert.That(downloads, Is.EqualTo(2));

        fail = false;
        time.Now += TimeSpan.FromMinutes(11);
        Assert.That(await source.GetAsync("a", NullLogger.Instance).ConfigureAwait(false), Is.Not.Null.And.Not.SameAs(first));
        Assert.That(downloads, Is.EqualTo(3));

        Assert.That(await source.GetAsync("b", NullLogger.Instance).ConfigureAwait(false), Is.Not.Null);
        Assert.That(downloads, Is.EqualTo(4), "Another address is downloaded at once.");
        Assert.That(await source.GetAsync(" ", NullLogger.Instance).ConfigureAwait(false), Is.Null);
    }

    /// <summary>
    /// The plugin manager can create the plugin, and leaves it off until it's activated.
    /// </summary>
    [Test]
    public void PlugInIsCreatedAndDisabledByDefault()
    {
        var configuration = new PlugInConfiguration { TypeId = typeof(LoginCheckPlugIn).GUID, IsActive = true };
        var manager = new PlugInManager([configuration], NullLoggerFactory.Instance, null, null);
        manager.RegisterPlugIn<IPlayerStateChangedPlugIn, LoginCheckPlugIn>();

        Assert.That(manager.GetPlugInPoint<IPlayerStateChangedPlugIn>(), Is.Not.Null);
        Assert.That(typeof(LoginCheckPlugIn).IsAssignableTo(typeof(IDisabledByDefault)), Is.True);
    }

    private static IpRangeListSource CreateSource(string text) => new(_ => Task.FromResult(text), TimeProvider.System);

    private static async ValueTask<CheckedPlayer> CreatePlayerAsync(string ipAddress, string? serial)
    {
        var gameContext = (await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false)).GameContext;
        return new CheckedPlayer(gameContext, ipAddress, serial) { PendingLoginName = "tester" };
    }

    private sealed class CheckedPlayer : LoginTestPlayer, IHasIpAddress, IHasClientSerial
    {
        public CheckedPlayer(IGameContext gameContext, string ipAddress, string? clientSerial)
            : base(gameContext)
        {
            this.IpAddress = ipAddress;
            this.ClientSerial = clientSerial;
            this.Logger = new MessageLogger(this.Messages);
        }

        public List<string> Messages { get; } = new();

        public string? IpAddress { get; }

        public string? ClientSerial { get; }
    }

    private sealed class MessageLogger(List<string> messages) : ILogger<Player>
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => messages.Add(formatter(state, exception));
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => this.Now;
    }
}
