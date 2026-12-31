// <copyright file="OfflineSessionLoginTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests.Offline;

using System.Reflection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.Bots;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.GameLogic.PlayerActions;
using MUnique.OpenMU.GameLogic.Views.Login;
using MUnique.OpenMU.GameServer;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.LoginServer;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests that an account is never played by an offline session and a logged in player at the same time,
/// with two game servers which share the login server.
/// </summary>
[TestFixture]
public class OfflineSessionLoginTests
{
    private const string LoginName = "test";
    private const string CharacterName = "testChar";
    private const string Password = "pw";

    private InMemoryPersistenceContextProvider _persistence = null!;
    private GameConfiguration _configuration = null!;
    private LoginServer _loginServer = null!;
    private GameServer _server0 = null!;
    private GameServer _server1 = null!;

    /// <summary>
    /// Sets up two game servers, whose events are published to both of them.
    /// </summary>
    [SetUp]
    public async Task SetUpAsync()
    {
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

            var account = context.CreateNew<Account>();
            account.LoginName = LoginName;
            account.PasswordHash = BCrypt.Net.BCrypt.HashPassword(Password, 4);
            var character = context.CreateNew<Character>();
            character.Name = CharacterName;
            character.CharacterClass = characterClass;
            account.Characters.Add(character);
            await context.SaveChangesAsync().ConfigureAwait(false);
        }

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
    /// Stops the offline sessions and the timers of the game servers.
    /// </summary>
    [TearDown]
    public async Task TearDownAsync()
    {
        foreach (var server in new[] { this._server0, this._server1 })
        {
            await server.Context.OfflinePlayerManager.StopAsync(LoginName).ConfigureAwait(false);
            await ((GameServerContext)server.Context).DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The account stays registered during the offline session, and is logged off when it's stopped.
    /// </summary>
    [Test]
    public async ValueTask AccountStaysRegisteredDuringTheOfflineSessionAsync()
    {
        await this.StartOfflineSessionAsync(this._server0).ConfigureAwait(false);
        Assert.That(await this._loginServer.GetSnapshotAsync().ConfigureAwait(false), Does.ContainKey(LoginName).WithValue((byte)0));

        await this._server0.Context.OfflinePlayerManager.StopAsync(LoginName).ConfigureAwait(false);

        Assert.That(await this._loginServer.GetSnapshotAsync().ConfigureAwait(false), Is.Empty);
    }

    /// <summary>
    /// The account is logged off when the offline player gets disconnected without the manager, e.g. at a shutdown.
    /// </summary>
    [Test]
    public async ValueTask AccountIsLoggedOffWhenTheOfflinePlayerIsDisconnectedAsync()
    {
        var offlinePlayer = await this.StartOfflineSessionAsync(this._server0).ConfigureAwait(false);

        await offlinePlayer.DisconnectAsync().ConfigureAwait(false);

        Assert.That(await this._loginServer.GetSnapshotAsync().ConfigureAwait(false), Is.Empty);
    }

    /// <summary>
    /// A failed start of the offline session doesn't lock the account out.
    /// </summary>
    [Test]
    public async ValueTask AccountIsLoggedOffWhenTheOfflineSessionFailsToStartAsync()
    {
        var player = await this.CreatePlayerInGameAsync(this._server0).ConfigureAwait(false);
        player.SelectedCharacter!.Name = "unknown";

        var started = await this._server0.Context.OfflinePlayerManager.StartAsync(player, LoginName).ConfigureAwait(false);

        Assert.That(started, Is.False);
        Assert.That(this._server0.Context.OfflinePlayerManager.IsActive(LoginName), Is.False);
        Assert.That(await this._loginServer.GetSnapshotAsync().ConfigureAwait(false), Is.Empty);
    }

    /// <summary>
    /// A login stops the offline session of the account, no matter on which game server it runs.
    /// </summary>
    /// <param name="onOtherServer">Whether the player logs in on the other game server.</param>
    [TestCase(false)]
    [TestCase(true)]
    public async ValueTask LoginStopsTheOfflineSessionAsync(bool onOtherServer)
    {
        var offlinePlayer = await this.StartOfflineSessionAsync(this._server0).ConfigureAwait(false);
        var loginServer = onOtherServer ? this._server1 : this._server0;
        var player = await CreatePlayerAtLoginScreenAsync(loginServer).ConfigureAwait(false);

        await new LoginAction().LoginAsync(player, LoginName, Password).ConfigureAwait(false);

        VerifyLoginResult(player, LoginResult.Ok);
        Assert.That(this._server0.Context.OfflinePlayerManager.IsActive(LoginName), Is.False);
        Assert.That(offlinePlayer.PlayerState.CurrentState, Is.EqualTo(PlayerState.Finished));
        Assert.That(await this._loginServer.GetSnapshotAsync().ConfigureAwait(false), Does.ContainKey(LoginName).WithValue(loginServer.Id));
    }

    /// <summary>
    /// A login stops the bot which animates the account, no matter on which game server it runs. The bot
    /// doesn't come back while the owner is logging in.
    /// </summary>
    /// <param name="onOtherServer">Whether the player logs in on the other game server.</param>
    [TestCase(false)]
    [TestCase(true)]
    public async ValueTask LoginStopsTheBotOfTheAccountAsync(bool onOtherServer)
    {
        var botManager = new BotManager();
        Assert.That(await botManager.SpawnExtraAccountAsync(this._server0.Context, LoginName).ConfigureAwait(false), Is.True);
        var bot = botManager.Bots.Single();
        Assert.That(await this._loginServer.GetSnapshotAsync().ConfigureAwait(false), Does.ContainKey(LoginName).WithValue((byte)0));
        var loginServer = onOtherServer ? this._server1 : this._server0;
        var player = await CreatePlayerAtLoginScreenAsync(loginServer).ConfigureAwait(false);

        await new LoginAction().LoginAsync(player, LoginName, Password).ConfigureAwait(false);

        VerifyLoginResult(player, LoginResult.Ok);
        Assert.That(bot.PlayerState.CurrentState, Is.EqualTo(PlayerState.Finished));
        Assert.That(botManager.BotCount, Is.Zero);
        Assert.That(await botManager.SpawnExtraAccountAsync(this._server0.Context, LoginName).ConfigureAwait(false), Is.False);
        Assert.That(await this._loginServer.GetSnapshotAsync().ConfigureAwait(false), Does.ContainKey(LoginName).WithValue(loginServer.Id));
    }

    /// <summary>
    /// A bot doesn't take an account which is in use, and leaves its registration alone.
    /// </summary>
    [Test]
    public async ValueTask BotDoesNotStartWhileTheAccountIsInUseAsync()
    {
        await this._loginServer.TryLoginAsync(LoginName, 1).ConfigureAwait(false);
        var botManager = new BotManager();

        Assert.That(await botManager.SpawnExtraAccountAsync(this._server0.Context, LoginName).ConfigureAwait(false), Is.False);

        Assert.That(botManager.BotCount, Is.Zero);
        Assert.That(this._server0.Context.OfflinePlayerManager.IsActive(LoginName), Is.False);
        Assert.That(await this._loginServer.GetSnapshotAsync().ConfigureAwait(false), Does.ContainKey(LoginName).WithValue((byte)1));
    }

    /// <summary>
    /// A bot which was disconnected without the manager, e.g. by a game master, can be started again.
    /// </summary>
    [Test]
    public async ValueTask BotStartsAgainAfterItWasDisconnectedAsync()
    {
        var botManager = new BotManager();
        await botManager.SpawnExtraAccountAsync(this._server0.Context, LoginName).ConfigureAwait(false);
        await botManager.Bots.Single().DisconnectAsync().ConfigureAwait(false);
        Assert.That(await this._loginServer.GetSnapshotAsync().ConfigureAwait(false), Is.Empty);

        Assert.That(await new BotManager().SpawnExtraAccountAsync(this._server0.Context, LoginName).ConfigureAwait(false), Is.True);
    }

    /// <summary>
    /// A full game server refuses the login without stopping the offline session on the other game server.
    /// </summary>
    [Test]
    public async ValueTask FullServerKeepsTheOfflineSessionOfTheOtherServerAsync()
    {
        await this.StartOfflineSessionAsync(this._server0).ConfigureAwait(false);
        this._server1.Context.ServerConfiguration.MaximumPlayers = 0;
        var player = await CreatePlayerAtLoginScreenAsync(this._server1).ConfigureAwait(false);

        await new LoginAction().LoginAsync(player, LoginName, Password).ConfigureAwait(false);

        Assert.That(player.PlayerState.CurrentState, Is.EqualTo(PlayerState.LoginScreen));
        Assert.That(await this._loginServer.GetSnapshotAsync().ConfigureAwait(false), Does.ContainKey(LoginName).WithValue((byte)0));
    }

    /// <summary>
    /// Stopping a session which is still starting waits for the start, so that no session is left over
    /// which nobody knows anymore.
    /// </summary>
    [Test]
    public async ValueTask StopWaitsForTheStartOfTheSessionAsync()
    {
        var manager = this._server0.Context.OfflinePlayerManager;
        var startCompletion = new TaskCompletionSource();
        var offlinePlayer = new OfflinePlayer(this._server0.Context) { StartCompletion = startCompletion.Task };
        Assert.That(manager.TryAdd(LoginName, offlinePlayer), Is.True);

        var stop = manager.StopAsync(LoginName).AsTask();
        await Task.Delay(50).ConfigureAwait(false);
        Assert.That(stop.IsCompleted, Is.False);
        Assert.That(await offlinePlayer.InitializeAsync(LoginName, CharacterName).ConfigureAwait(false), Is.True);
        startCompletion.SetResult();
        await stop.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);

        Assert.That(offlinePlayer.PlayerState.CurrentState, Is.EqualTo(PlayerState.Finished));
        Assert.That(await this._server0.Context.GetPlayersAsync().ConfigureAwait(false), Is.Empty);
    }

    /// <summary>
    /// A session which ends itself, because the character died or can't pay anymore, is stopped completely.
    /// It must not wait for its own loop, which would keep the player in memory until the server restarts.
    /// </summary>
    /// <param name="byDeath">Whether the character died; otherwise, it has no zen left.</param>
    [TestCase(true)]
    [TestCase(false)]
    public async ValueTask SessionWhichEndsItselfIsDisposedAsync(bool byDeath)
    {
        var offlinePlayer = await this.StartOfflineSessionAsync(this._server0).ConfigureAwait(false);

        LetSessionEndItself(offlinePlayer, byDeath);
        await WaitUntilAsync(() => offlinePlayer.IsDisposed, "The offline player was not disposed.").ConfigureAwait(false);

        Assert.That(this._server0.Context.OfflinePlayerManager.IsActive(LoginName), Is.False);
        Assert.That(offlinePlayer.PlayerState.CurrentState, Is.EqualTo(PlayerState.Finished));
        Assert.That(await this._loginServer.GetSnapshotAsync().ConfigureAwait(false), Is.Empty);
        Assert.That(await this._server0.Context.GetPlayersAsync().ConfigureAwait(false), Is.Empty);
    }

    /// <summary>
    /// A login while the session ends itself neither hangs nor fails.
    /// </summary>
    [Test]
    public async ValueTask LoginWhileSessionEndsItselfSucceedsAsync()
    {
        var offlinePlayer = await this.StartOfflineSessionAsync(this._server0).ConfigureAwait(false);
        LetSessionEndItself(offlinePlayer, true);
        var player = await CreatePlayerAtLoginScreenAsync(this._server0).ConfigureAwait(false);

        await new LoginAction().LoginAsync(player, LoginName, Password).AsTask().WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
        await WaitUntilAsync(() => offlinePlayer.IsDisposed, "The offline player was not disposed.").ConfigureAwait(false);

        VerifyLoginResult(player, LoginResult.Ok);
        Assert.That(await this._loginServer.GetSnapshotAsync().ConfigureAwait(false), Does.ContainKey(LoginName).WithValue((byte)0));
    }

    /// <summary>
    /// A session can only stop itself, and not a newer one of the same account.
    /// </summary>
    [Test]
    public async ValueTask EndedSessionDoesNotStopNewerSessionAsync()
    {
        var manager = this._server0.Context.OfflinePlayerManager;
        var first = await this.StartOfflineSessionAsync(this._server0).ConfigureAwait(false);
        await manager.StopAsync(LoginName).ConfigureAwait(false);
        var second = await this.StartOfflineSessionAsync(this._server0).ConfigureAwait(false);

        await manager.StopAsync(LoginName, first).ConfigureAwait(false);

        Assert.That(manager.TryGetPlayer(LoginName, out var active), Is.True);
        Assert.That(active, Is.SameAs(second));
        Assert.That(second.IsDisposed, Is.False);
    }

    private static void LetSessionEndItself(OfflinePlayer offlinePlayer, bool byDeath)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var helper = typeof(OfflinePlayer).GetField("_intelligence", flags)!.GetValue(offlinePlayer)!;
        if (byDeath)
        {
            // It died and respawned already. A real death would need the respawn delay.
            offlinePlayer.Attributes![Stats.CurrentHealth] = 1;
            typeof(OfflinePlayerMuHelper).GetField("_isDead", flags)!.SetValue(helper, true);
            return;
        }

        offlinePlayer.TryRemoveMoney(offlinePlayer.Money);
        offlinePlayer.Attributes!.AddElement(new SimpleElement(10, AggregateType.AddRaw), Stats.Level);
        var zenHandler = typeof(OfflinePlayerMuHelper).GetField("_zenHandler", flags)!.GetValue(helper)!;
        zenHandler.GetType().GetField("_lastPayTimestamp", flags)!.SetValue(zenHandler, DateTime.MinValue);
    }

    private static async Task WaitUntilAsync(Func<bool> condition, string failureMessage)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.That(DateTime.UtcNow, Is.LessThan(deadline), failureMessage);
            await Task.Delay(20).ConfigureAwait(false);
        }
    }

    private static async ValueTask<Player> CreatePlayerAtLoginScreenAsync(GameServer server)
    {
        var player = new LoginTestPlayer(server.Context);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.LoginScreen).ConfigureAwait(false);
        return player;
    }

    private static void VerifyLoginResult(Player player, LoginResult result)
    {
        Mock.Get(player.ViewPlugIns.GetPlugIn<IShowLoginResultPlugIn>()!)
            .Verify(p => p.ShowLoginResultAsync(result), Times.Once);
    }

    private async ValueTask<Player> CreatePlayerInGameAsync(GameServer server)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync(server.Context).ConfigureAwait(false);
        player.SelectedCharacter!.Name = CharacterName;
        Assert.That(await this._loginServer.TryLoginAsync(LoginName, server.Id).ConfigureAwait(false), Is.True);
        player.SetLoginServerRegistration(LoginName);
        player.TryAddMoney(1_000_000);
        return player;
    }

    private async ValueTask<OfflinePlayer> StartOfflineSessionAsync(GameServer server)
    {
        var player = await this.CreatePlayerInGameAsync(server).ConfigureAwait(false);
        var manager = server.Context.OfflinePlayerManager;
        Assert.That(await manager.StartAsync(player, LoginName).ConfigureAwait(false), Is.True);
        Assert.That(manager.TryGetPlayer(LoginName, out var offlinePlayer), Is.True);
        return offlinePlayer!;
    }

    private GameServer CreateGameServer(byte id, IEventPublisher publisher)
    {
        var serverConfiguration = new BasicModel.GameServerConfiguration { MaximumPlayers = 10 };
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
            new PlugInManager([], NullLoggerFactory.Instance, null, null),
            new ConfigurationChangeMediator());
    }
}
