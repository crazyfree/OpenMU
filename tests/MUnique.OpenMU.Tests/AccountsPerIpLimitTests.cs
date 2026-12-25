// <copyright file="AccountsPerIpLimitTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlayerActions;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.GameLogic.Views.Login;
using MUnique.OpenMU.GameServer;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.LoginServer;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests the limits of the <see cref="MaximumConnectionsPerIpPlugIn"/> with real logins and offline sessions
/// on two game servers which share the plugin, like in the all-in-one deployment.
/// </summary>
[TestFixture]
public class AccountsPerIpLimitTests
{
    private const string Password = "pw";
    private const string HomeIp = "10.0.0.1";
    private const string OtherIp = "10.0.0.2";
    private const int AccountCount = 8;

    private readonly List<Player> _players = [];
    private InMemoryPersistenceContextProvider _persistence = null!;
    private GameConfiguration _configuration = null!;
    private LoginServer _loginServer = null!;
    private PlugInManager _plugInManager = null!;
    private PlugInConfiguration _plugInConfiguration = null!;
    private GameServer _server0 = null!;
    private GameServer _server1 = null!;

    /// <summary>
    /// Sets up two game servers with a limit of 2 online players per game server and 5 accounts in total.
    /// </summary>
    [SetUp]
    public async Task SetUpAsync()
    {
        this._players.Clear();
        this._persistence = new InMemoryPersistenceContextProvider();
        this._loginServer = new LoginServer();
        using (var context = this._persistence.CreateNewContext())
        {
            this._configuration = context.CreateNew<GameConfiguration>();
            this._configuration.RecoveryInterval = int.MaxValue;
            this._configuration.MaximumInventoryMoney = int.MaxValue;
            var map = context.CreateNew<GameMapDefinition>();
            map.TerrainData = new byte[ushort.MaxValue + 3];
            this._configuration.Maps.Add(map);
            var characterClass = context.CreateNew<CharacterClass>();
            characterClass.HomeMap = map;
            this._configuration.CharacterClasses.Add(characterClass);
            var passwordHash = BCrypt.Net.BCrypt.HashPassword(Password, 4);
            for (var i = 1; i <= AccountCount; i++)
            {
                var account = context.CreateNew<Account>();
                account.LoginName = LoginName(i);
                account.PasswordHash = passwordHash;
                var character = context.CreateNew<Character>();
                character.Name = "char" + i;
                character.CharacterClass = characterClass;
                character.Inventory = context.CreateNew<ItemStorage>();
                character.Inventory.Money = 1_000_000;
                account.Characters.Add(character);
            }

            await context.SaveChangesAsync().ConfigureAwait(false);
        }

        this._plugInConfiguration = new PlugInConfiguration { TypeId = typeof(MaximumConnectionsPerIpPlugIn).GUID, IsActive = true };
        this.SetLimits(2, 5);
        this._plugInManager = new PlugInManager([this._plugInConfiguration], NullLoggerFactory.Instance, null, null);

        var publisher = new Mock<IEventPublisher>();
        publisher.Setup(p => p.PlayerAlreadyLoggedInAsync(It.IsAny<byte>(), It.IsAny<string>()))
            .Returns(async (byte serverId, string loginName) =>
            {
                await this._server0.PlayerAlreadyLoggedInAsync(serverId, loginName).ConfigureAwait(false);
                await this._server1.PlayerAlreadyLoggedInAsync(serverId, loginName).ConfigureAwait(false);
            });
        this._server0 = this.CreateGameServer(0, publisher.Object);
        this._server1 = this.CreateGameServer(1, publisher.Object);
    }

    /// <summary>
    /// Stops the sessions and the timers of the game servers.
    /// </summary>
    [TearDown]
    public async Task TearDownAsync()
    {
        foreach (var server in new[] { this._server0, this._server1 })
        {
            for (var i = 1; i <= AccountCount; i++)
            {
                await server.Context.OfflinePlayerManager.StopAsync(LoginName(i)).ConfigureAwait(false);
            }
        }

        foreach (var player in this._players)
        {
            await player.DisconnectAsync().ConfigureAwait(false);
        }

        foreach (var server in new[] { this._server0, this._server1 })
        {
            await ((GameServerContext)server.Context).DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Online players and offline sessions count together, on both game servers.
    /// </summary>
    [Test]
    public async ValueTask OnlineAndOfflineAccountsCountTogetherAsync()
    {
        await this.StartOfflineSessionsAsync(this._server0, 1, 2).ConfigureAwait(false);
        await this.StartOfflineSessionsAsync(this._server1, 3).ConfigureAwait(false);
        await this.AssertLoginAsync(this._server0, 4, LoginResult.Ok).ConfigureAwait(false);
        await this.AssertLoginAsync(this._server1, 5, LoginResult.Ok).ConfigureAwait(false);

        await this.AssertLoginAsync(this._server0, 6, LoginResult.ServerIsFull).ConfigureAwait(false);
        await this.AssertLoginAsync(this._server1, 6, LoginResult.ServerIsFull).ConfigureAwait(false);
        await this.AssertLoginAsync(this._server0, 6, LoginResult.Ok, OtherIp).ConfigureAwait(false);
    }

    /// <summary>
    /// The limit of online players still applies per game server, and offline sessions don't count for it.
    /// </summary>
    [Test]
    public async ValueTask OnlinePlayersAreStillLimitedPerServerAsync()
    {
        await this.StartOfflineSessionsAsync(this._server0, 1).ConfigureAwait(false);
        await this.AssertLoginAsync(this._server0, 2, LoginResult.Ok).ConfigureAwait(false);
        await this.AssertLoginAsync(this._server0, 3, LoginResult.Ok).ConfigureAwait(false);

        await this.AssertLoginAsync(this._server0, 4, LoginResult.ServerIsFull).ConfigureAwait(false);
        await this.AssertLoginAsync(this._server1, 4, LoginResult.Ok).ConfigureAwait(false);
    }

    /// <summary>
    /// A player at the limit can return to an own offline session, but can't log in another account.
    /// </summary>
    /// <param name="onOtherServer">Whether the player returns on the other game server.</param>
    [TestCase(false)]
    [TestCase(true)]
    public async ValueTask PlayerCanReturnToOfflineSessionAtTheLimitAsync(bool onOtherServer)
    {
        await this.StartOfflineSessionsAsync(this._server0, 1, 2, 3, 4, 5).ConfigureAwait(false);
        var server = onOtherServer ? this._server1 : this._server0;
        await this.AssertLoginAsync(server, 6, LoginResult.ServerIsFull).ConfigureAwait(false);

        await this.AssertLoginAsync(server, 3, LoginResult.Ok).ConfigureAwait(false);

        Assert.That(this._server0.Context.OfflinePlayerManager.IsActive(LoginName(3)), Is.False);
        await this.AssertLoginAsync(server, 6, LoginResult.ServerIsFull).ConfigureAwait(false);
    }

    /// <summary>
    /// A refused login doesn't stop the offline session of the account.
    /// </summary>
    [Test]
    public async ValueTask RefusedLoginKeepsTheOfflineSessionAsync()
    {
        await this.StartOfflineSessionsAsync(this._server0, 1).ConfigureAwait(false);
        await this.AssertLoginAsync(this._server0, 2, LoginResult.Ok).ConfigureAwait(false);
        await this.AssertLoginAsync(this._server0, 3, LoginResult.Ok).ConfigureAwait(false);

        await this.AssertLoginAsync(this._server0, 1, LoginResult.ServerIsFull).ConfigureAwait(false);

        Assert.That(this._server0.Context.OfflinePlayerManager.IsActive(LoginName(1)), Is.True);
    }

    /// <summary>
    /// A place gets free when an offline session ends or an online player disconnects.
    /// </summary>
    [Test]
    public async ValueTask EndedSessionsDoNotCountAsync()
    {
        await this.StartOfflineSessionsAsync(this._server0, 1, 2, 3, 4).ConfigureAwait(false);
        var online = await this.AssertLoginAsync(this._server0, 5, LoginResult.Ok).ConfigureAwait(false);
        await this.AssertLoginAsync(this._server1, 6, LoginResult.ServerIsFull).ConfigureAwait(false);

        await this._server0.Context.OfflinePlayerManager.StopAsync(LoginName(1)).ConfigureAwait(false);
        await this.AssertLoginAsync(this._server1, 6, LoginResult.Ok).ConfigureAwait(false);
        await this.AssertLoginAsync(this._server1, 7, LoginResult.ServerIsFull).ConfigureAwait(false);

        await online.DisconnectAsync().ConfigureAwait(false);
        await this.AssertLoginAsync(this._server1, 7, LoginResult.Ok).ConfigureAwait(false);
    }

    /// <summary>
    /// A failed login of an admitted player doesn't keep a place.
    /// </summary>
    [Test]
    public async ValueTask FailedLoginDoesNotCountAsync()
    {
        await this.StartOfflineSessionsAsync(this._server0, 1, 2, 3, 4).ConfigureAwait(false);
        this._server1.Context.ServerConfiguration.MaximumPlayers = 0;
        await this.AssertLoginAsync(this._server1, 5, LoginResult.ServerIsFull).ConfigureAwait(false);

        await this.AssertLoginAsync(this._server0, 6, LoginResult.Ok).ConfigureAwait(false);
    }

    /// <summary>
    /// Logins at the same time on both game servers can't exceed the limit together.
    /// </summary>
    [Test]
    public async ValueTask SimultaneousLoginsRespectTheLimitAsync()
    {
        await this.StartOfflineSessionsAsync(this._server0, 1, 2, 3, 4).ConfigureAwait(false);
        var players = new List<(Player Player, int Account)>();
        for (var i = 5; i <= AccountCount; i++)
        {
            players.Add((await this.CreatePlayerAtLoginScreenAsync(i % 2 == 0 ? this._server0 : this._server1, HomeIp).ConfigureAwait(false), i));
        }

        await Task.WhenAll(players.Select(p => Task.Run(async () => await new LoginAction().LoginAsync(p.Player, LoginName(p.Account), Password).ConfigureAwait(false)))).ConfigureAwait(false);

        Assert.That(players.Count(p => p.Player.PlayerState.CurrentState == PlayerState.Authenticated), Is.EqualTo(1));
    }

    /// <summary>
    /// An offline session counts already while it's starting, and only once together with its online player.
    /// </summary>
    [Test]
    public async ValueTask StartingOfflineSessionCountsOnceAsync()
    {
        await this.StartOfflineSessionsAsync(this._server0, 1, 2, 3).ConfigureAwait(false);
        var starting = new GameLogic.Offline.OfflinePlayer(this._server0.Context) { IpAddress = HomeIp, PendingLoginName = LoginName(4) };
        Assert.That(this._server0.Context.OfflinePlayerManager.TryAdd(LoginName(4), starting), Is.True);
        await this.AssertLoginAsync(this._server0, 5, LoginResult.Ok).ConfigureAwait(false);

        await this.AssertLoginAsync(this._server1, 6, LoginResult.ServerIsFull).ConfigureAwait(false);
    }

    /// <summary>
    /// A total limit of 0 means that only the online players are limited.
    /// </summary>
    [Test]
    public async ValueTask TotalLimitCanBeDisabledAsync()
    {
        this.SetLimits(2, 0);
        await this.StartOfflineSessionsAsync(this._server0, 1, 2, 3, 4, 5, 6).ConfigureAwait(false);

        await this.AssertLoginAsync(this._server0, 7, LoginResult.Ok).ConfigureAwait(false);
    }

    /// <summary>
    /// A player can return to the character selection, even if the limit was lowered in the meantime.
    /// </summary>
    [Test]
    public async ValueTask ReturningToCharacterSelectionIsNotLimitedAsync()
    {
        await this.StartOfflineSessionsAsync(this._server0, 1, 2).ConfigureAwait(false);
        var player = await this.AssertLoginAsync(this._server0, 3, LoginResult.Ok).ConfigureAwait(false);
        await EnterWorldAsync(player).ConfigureAwait(false);
        this.SetLimits(2, 1);

        Assert.That(await player.PlayerState.TryAdvanceToAsync(PlayerState.Authenticated).ConfigureAwait(false), Is.True);
    }

    /// <summary>
    /// The stored configuration of existing servers keeps its value and gets the total limit of 5.
    /// </summary>
    [Test]
    public void ExistingConfigurationGetsDefaultTotalLimit()
    {
        var stored = new PlugInConfiguration { CustomConfiguration = "{\"MaximumConnectionsPerIp\": 2}" };

        var configuration = stored.GetConfiguration<MaximumConnectionsPerIpPlugInConfiguration>(null)!;

        Assert.That(configuration.MaximumConnectionsPerIp, Is.EqualTo(2));
        Assert.That(configuration.MaximumAccountsPerIp, Is.EqualTo(5));
    }

    private static string LoginName(int number) => "test" + number;

    private static async ValueTask EnterWorldAsync(Player player)
    {
        await player.PlayerState.TryAdvanceToAsync(PlayerState.CharacterSelection).ConfigureAwait(false);
        await player.SetSelectedCharacterAsync(player.Account!.Characters.Single()).ConfigureAwait(false);
        await player.ClientReadyAfterMapChangeAsync().ConfigureAwait(false);
        Assert.That(player.PlayerState.CurrentState, Is.EqualTo(PlayerState.EnteredWorld));
    }

    private void SetLimits(int connections, int accounts)
    {
        this._plugInConfiguration.SetConfiguration(
            new MaximumConnectionsPerIpPlugInConfiguration { MaximumConnectionsPerIp = connections, MaximumAccountsPerIp = accounts },
            null);
    }

    private async ValueTask<Player> CreatePlayerAtLoginScreenAsync(GameServer server, string ipAddress)
    {
        var player = new IpTestPlayer(server.Context, ipAddress);
        this._players.Add(player);
        await server.Context.AddPlayerAsync(player).ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.LoginScreen).ConfigureAwait(false);
        return player;
    }

    private async ValueTask<Player> AssertLoginAsync(GameServer server, int account, LoginResult expectedResult, string ipAddress = HomeIp)
    {
        var player = await this.CreatePlayerAtLoginScreenAsync(server, ipAddress).ConfigureAwait(false);

        await new LoginAction().LoginAsync(player, LoginName(account), Password).ConfigureAwait(false);

        Mock.Get(player.ViewPlugIns.GetPlugIn<IShowLoginResultPlugIn>()!)
            .Verify(p => p.ShowLoginResultAsync(expectedResult), Times.Once);
        Assert.That(player.PlayerState.CurrentState, Is.EqualTo(expectedResult == LoginResult.Ok ? PlayerState.Authenticated : PlayerState.LoginScreen));
        Assert.That(player.PendingLoginName, Is.Null);
        return player;
    }

    private async ValueTask StartOfflineSessionsAsync(GameServer server, params int[] accounts)
    {
        foreach (var account in accounts)
        {
            var player = await this.AssertLoginAsync(server, account, LoginResult.Ok).ConfigureAwait(false);
            await EnterWorldAsync(player).ConfigureAwait(false);
            Assert.That(await server.Context.OfflinePlayerManager.StartAsync(player, LoginName(account)).ConfigureAwait(false), Is.True);
        }
    }

    private GameServer CreateGameServer(byte id, IEventPublisher publisher)
    {
        var serverConfiguration = new BasicModel.GameServerConfiguration { MaximumPlayers = 100 };
        serverConfiguration.Maps.Add(this._configuration.Maps.Single());
        return new GameServer(
            new BasicModel.GameServerDefinition
            {
                ServerID = id,
                GameConfiguration = (BasicModel.GameConfiguration)this._configuration,
                ServerConfiguration = serverConfiguration,
            },
            new Mock<IGuildServer>().Object,
            publisher,
            this._loginServer,
            this._persistence,
            new Mock<IFriendServer>().Object,
            NullLoggerFactory.Instance,
            this._plugInManager,
            new ConfigurationChangeMediator());
    }

    private sealed class IpTestPlayer(IGameContext gameContext, string ipAddress) : Player(gameContext), IHasIpAddress
    {
        /// <inheritdoc />
        public string? IpAddress => ipAddress;

        /// <inheritdoc />
        protected override ICustomPlugInContainer<IViewPlugIn> CreateViewPlugInContainer() => new MockViewPlugInContainer();
    }
}
