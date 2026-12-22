// <copyright file="OnlineAccountServiceTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests.OnlineAccounts;

using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.PlugIns;
using MUnique.OpenMU.Web.Shared.Services;
using MUnique.OpenMU.Web.Tests.Mcp;

/// <summary>
/// Tests for the online-accounts data services.
/// </summary>
[TestFixture]
public class OnlineAccountServiceTests
{
    /// <summary>
    /// Disconnect reaches game server zero even when another server has the same id,
    /// and leaves releasing the login to the game server, which saves the session first.
    /// </summary>
    [Test]
    public async Task DisconnectTargetsGameServerAsync()
    {
        var gameServer = GameServerWithAccount(disconnects: true);
        var loginServer = new Mock<ILoginServer>();
        var audit = new InMemoryAdminAuditRepository();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new LoggedInAccountService(loginServer.Object, ProviderWithOtherServerFirst(gameServer.Object), cache, AdminOperationTestServices.CreateExecutor(audit: audit));

        var result = await service.SetAccountOfflineAsync(new LoggedInAccount("tester", 0)).ConfigureAwait(false);

        Assert.That(result, Is.EqualTo(AccountDisconnectResult.Disconnected));
        gameServer.Verify(s => s.DisconnectAccountAsync("tester"), Times.Once);
        loginServer.Verify(s => s.LogOffAsync(It.IsAny<string>(), It.IsAny<byte>()), Times.Never);
        var entry = (await audit.ReadAsync(0, 10).ConfigureAwait(false)).Items.Single();
        Assert.That(entry.Outcome, Is.EqualTo("Succeeded"));
    }

    /// <summary>
    /// When the game server doesn't have the account online, the leftover login is released
    /// at the login server, so the account isn't locked out.
    /// </summary>
    [Test]
    public async Task DisconnectReleasesLeftoverLoginWhenGameServerHasNoPlayerAsync()
    {
        var gameServer = GameServerWithAccount(disconnects: false);
        var loginServer = new Mock<ILoginServer>();
        var audit = new InMemoryAdminAuditRepository();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new LoggedInAccountService(loginServer.Object, ProviderWithOtherServerFirst(gameServer.Object), cache, AdminOperationTestServices.CreateExecutor(audit: audit));

        var result = await service.SetAccountOfflineAsync(new LoggedInAccount("tester", 0)).ConfigureAwait(false);

        Assert.That(result, Is.EqualTo(AccountDisconnectResult.LoginReleased));
        loginServer.Verify(s => s.LogOffAsync("tester", 0), Times.Once);
        var entry = (await audit.ReadAsync(0, 10).ConfigureAwait(false)).Items.Single();
        Assert.That(entry.Outcome, Is.EqualTo("Succeeded"));
    }

    /// <summary>
    /// When the account's game server isn't available any more (e.g. after a crash),
    /// the leftover login is released at the login server.
    /// </summary>
    [Test]
    public async Task DisconnectReleasesLeftoverLoginWithoutGameServerAsync()
    {
        var loginServer = new Mock<ILoginServer>();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new LoggedInAccountService(loginServer.Object, EmptyServerProvider(), cache, AdminOperationTestServices.CreateExecutor());

        var result = await service.SetAccountOfflineAsync(new LoggedInAccount("tester", 3)).ConfigureAwait(false);

        Assert.That(result, Is.EqualTo(AccountDisconnectResult.LoginReleased));
        loginServer.Verify(s => s.LogOffAsync("tester", 3), Times.Once);
    }

    /// <summary>
    /// Stopping an offline session reaches game server zero even when another server has the same id.
    /// </summary>
    [Test]
    public async Task StopOfflinePlayerTargetsGameServerAsync()
    {
        var gameServer = GameServerWithAccount(disconnects: true);
        var service = new OfflineAccountService(ProviderWithOtherServerFirst(gameServer.Object));

        await service.StopOfflinePlayerAsync(new OfflineAccount("tester", 0, DateTime.UtcNow)).ConfigureAwait(false);

        gameServer.Verify(s => s.DisconnectAccountAsync("tester"), Times.Once);
    }

    /// <summary>
    /// Without in-process game servers no character can be resolved (distributed fallback),
    /// but accounts are still listed ordered by login name.
    /// </summary>
    [Test]
    public async Task LoggedInAccounts_WithoutInProcessServers_HaveNoCharacter()
    {
        var loginServer = new Mock<ILoginServer>();
        loginServer.Setup(s => s.GetSnapshotAsync()).Returns(
            new ValueTask<Dictionary<string, byte>>(new Dictionary<string, byte> { ["bUser"] = 1, ["aUser"] = 2 }));
        var service = new LoggedInAccountService(loginServer.Object, EmptyServerProvider(), new MemoryCache(new MemoryCacheOptions()), MUnique.OpenMU.Web.Tests.Mcp.AdminOperationTestServices.CreateExecutor());

        var result = await service.GetAsync(0, 20);

        Assert.That(result.Select(a => a.LoginName), Is.EqualTo(new[] { "aUser", "bUser" }));
        Assert.That(result.All(a => a.CharacterName is null), Is.True);
        Assert.That(result.All(a => a.GuildName is null), Is.True);
    }

    /// <summary>
    /// An offline session is registered at the login server, but only listed in the table of the offline sessions.
    /// </summary>
    [Test]
    public async Task LoggedInAccounts_DoNotContainOfflineSessionsAsync()
    {
        var gameContext = new Mock<IGameServerContext> { DefaultValue = DefaultValue.Mock };
        gameContext.SetupGet(c => c.LoggerFactory).Returns(NullLoggerFactory.Instance);
        gameContext.SetupGet(c => c.PlugInManager).Returns(new PlugInManager(null, NullLoggerFactory.Instance, null, null));
        await using var offlinePlayer = new OfflinePlayer(gameContext.Object)
        {
            Account = new MUnique.OpenMU.Persistence.BasicModel.Account { LoginName = "offline" },
        };
        gameContext.Setup(c => c.GetPlayersAsync()).ReturnsAsync(new List<Player> { offlinePlayer });
        var gameServer = GameServerWithAccount(disconnects: true);
        gameServer.As<IGameServerContextProvider>().SetupGet(s => s.Context).Returns(gameContext.Object);
        var loginServer = new Mock<ILoginServer>();
        loginServer.Setup(s => s.GetSnapshotAsync()).ReturnsAsync(new Dictionary<string, byte> { ["offline"] = 0, ["online"] = 0 });
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new LoggedInAccountService(loginServer.Object, ProviderWithOtherServerFirst(gameServer.Object), cache, AdminOperationTestServices.CreateExecutor());

        var result = await service.GetAsync(0, 20).ConfigureAwait(false);

        Assert.That(result.Select(a => a.LoginName), Is.EqualTo(new[] { "online" }));
    }

    /// <summary>
    /// Pagination applies after ordering.
    /// </summary>
    [Test]
    public async Task LoggedInAccounts_PaginationAppliesAfterOrdering()
    {
        var loginServer = new Mock<ILoginServer>();
        loginServer.Setup(s => s.GetSnapshotAsync()).Returns(
            new ValueTask<Dictionary<string, byte>>(new Dictionary<string, byte> { ["cUser"] = 1, ["bUser"] = 1, ["aUser"] = 1 }));
        var service = new LoggedInAccountService(loginServer.Object, EmptyServerProvider(), new MemoryCache(new MemoryCacheOptions()), MUnique.OpenMU.Web.Tests.Mcp.AdminOperationTestServices.CreateExecutor());

        var result = await service.GetAsync(1, 1);

        Assert.That(result.Select(a => a.LoginName), Is.EqualTo(new[] { "bUser" }));
    }

    /// <summary>
    /// Without in-process game servers there are no offline sessions to list,
    /// and the plugin counts as unavailable so the tab stays hidden.
    /// </summary>
    [Test]
    public async Task OfflineAccounts_WithoutInProcessServers_AreEmpty()
    {
        var service = new OfflineAccountService(EmptyServerProvider());

        Assert.That(await service.GetAsync(0, 20), Is.Empty);
        Assert.That(service.IsOfflevelFeatureAvailable(), Is.False);
    }

    /// <summary>
    /// Without in-process game servers there are no bots to list
    /// and the bot tab stays hidden.
    /// </summary>
    [Test]
    public async Task BotAccounts_WithoutInProcessServers_AreEmpty()
    {
        var service = new BotAccountService(EmptyServerProvider(), new MemoryCache(new MemoryCacheOptions()));

        Assert.That(await service.GetAsync(0, 20), Is.Empty);
        Assert.That(service.IsBotFeatureAvailable(), Is.False);
    }

    private static Mock<IGameServer> GameServerWithAccount(bool disconnects)
    {
        var gameServer = new Mock<IGameServer>();
        gameServer.SetupGet(s => s.Id).Returns(0);
        gameServer.Setup(s => s.DisconnectAccountAsync("tester")).ReturnsAsync(disconnects);
        return gameServer;
    }

    /// <summary>
    /// Puts a connect server with the same id before the game server, as the server list does.
    /// </summary>
    private static IServerProvider ProviderWithOtherServerFirst(IGameServer gameServer)
    {
        var otherServer = new Mock<IManageableServer>();
        otherServer.SetupGet(s => s.Id).Returns(0);
        otherServer.SetupGet(s => s.Type).Returns(ServerType.ConnectServer);
        var provider = new Mock<IServerProvider>();
        provider.SetupGet(p => p.Servers).Returns(new List<IManageableServer> { otherServer.Object, gameServer });
        return provider.Object;
    }

    private static IServerProvider EmptyServerProvider()
    {
        var provider = new Mock<IServerProvider>();
        provider.Setup(p => p.Servers).Returns(new List<IManageableServer>());
        return provider.Object;
    }
}
