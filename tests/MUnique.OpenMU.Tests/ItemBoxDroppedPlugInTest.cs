// <copyright file="ItemBoxDroppedPlugInTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlayerActions.Items;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests for the <see cref="ItemBoxDroppedPlugIn"/>, and the pick up of the content of an item box.
/// </summary>
[TestFixture]
public class ItemBoxDroppedPlugInTest
{
    private const int MoneyAmount = 250000;

    private readonly PickupItemAction _pickupAction = new();

    /// <summary>
    /// The item of a box is reserved for the player who opened it, and its way is logged.
    /// </summary>
    [Test]
    public async ValueTask ItemIsReservedForOpenerAsync()
    {
        var content = new TemporaryItem { Definition = CreateDefinition("Test Boots"), Durability = 1 };
        var (opener, stranger, logs) = await CreatePlayersAsync((content, null, ItemDropEffect.Undefined)).ConfigureAwait(false);

        await OpenBoxAsync(opener).ConfigureAwait(false);
        var drop = opener.CurrentMap!.GetDropsInRange(opener.Position, 1).OfType<DroppedItem>().Single();

        Assert.That(drop.Origin?.Type, Is.EqualTo(ItemOriginType.ItemBox));
        Assert.That(drop.Origin?.Detail, Is.EqualTo("Test Box +12"));
        Assert.That(drop.Origin?.SourceItems, Has.Count.EqualTo(1));

        await this._pickupAction.PickupItemAsync(stranger, drop.Id).ConfigureAwait(false);
        Assert.That(stranger.Inventory!.Items, Is.Empty);

        await this._pickupAction.PickupItemAsync(opener, drop.Id).ConfigureAwait(false);
        Assert.That(opener.Inventory!.Items.Single().Definition, Is.SameAs(content.Definition));

        Assert.That(logs.Messages, Has.Some.StartsWith("Item box opened:").And.Contains("Test Box").And.Contains("Test Boots"));
        Assert.That(logs.Messages, Has.Some.StartsWith("Item picked up:").And.Contains("Test Boots"));
    }

    /// <summary>
    /// The money of a box is reserved for the player who opened it, and its way is logged.
    /// </summary>
    [Test]
    public async ValueTask MoneyIsReservedForOpenerAsync()
    {
        var (opener, stranger, logs) = await CreatePlayersAsync((null, MoneyAmount, ItemDropEffect.Undefined)).ConfigureAwait(false);

        await OpenBoxAsync(opener).ConfigureAwait(false);
        var drop = opener.CurrentMap!.GetDropsInRange(opener.Position, 1).OfType<DroppedMoney>().Single();

        await this._pickupAction.PickupItemAsync(stranger, drop.Id).ConfigureAwait(false);
        Assert.That(stranger.Money, Is.Zero);

        await this._pickupAction.PickupItemAsync(opener, drop.Id).ConfigureAwait(false);
        Assert.That(opener.Money, Is.EqualTo(MoneyAmount));

        Assert.That(logs.Messages, Has.Some.StartsWith("Item box opened:").And.Contains("Test Box").And.Contains("250000"));
        Assert.That(logs.Messages, Has.Some.StartsWith("Money picked up:").And.Contains("250000"));
    }

    /// <summary>
    /// After the reservation ended, everyone can take the money.
    /// </summary>
    [Test]
    public async ValueTask MoneyIsFreeAfterReservationAsync()
    {
        var (opener, stranger, _) = await CreatePlayersAsync(default).ConfigureAwait(false);
        var money = new DroppedMoney(MoneyAmount, opener.Position, opener.CurrentMap!, owner: opener) { OwnerPickupPriority = TimeSpan.Zero };

        Assert.That(await money.TryPickUpByAsync(stranger).ConfigureAwait(false), Is.True);
        Assert.That(stranger.Money, Is.EqualTo(MoneyAmount));
    }

    private static async ValueTask OpenBoxAsync(Player player)
    {
        var definition = CreateDefinition("Test Box");
        definition.DropItems.Add(new Persistence.BasicModel.ItemDropItemGroup { SourceItemLevel = 12 });
        var box = new Persistence.BasicModel.Item { Definition = definition, Level = 12 };

        var arguments = new IItemDropPlugIn.ItemDropArguments();
        await new ItemBoxDroppedPlugIn().HandleItemDropAsync(player, box, player.Position, arguments).ConfigureAwait(false);
        Assert.That(arguments.Success, Is.True);
    }

    private static ItemDefinition CreateDefinition(string name)
    {
        return new Persistence.BasicModel.ItemDefinition { Name = name, Width = 1, Height = 1, Durability = 1 };
    }

    private static async ValueTask<(Player Opener, Player Stranger, LogCollector Logs)> CreatePlayersAsync((Item? Item, uint? Money, ItemDropEffect Effect) content)
    {
        var dropGenerator = new Mock<IDropGenerator>();
        dropGenerator.Setup(g => g.GenerateItemDrop(It.IsAny<IEnumerable<DropItemGroup>>())).Returns(content);

        var logs = new LogCollector();
        var configuration = PlayerTestHelper.CreateGameConfiguration();
        configuration.MaximumInventoryMoney = int.MaxValue;
        var mapInitializer = new MapInitializer(configuration, logs.CreateLogger<MapInitializer>(), dropGenerator.Object, null);
        var gameContext = new GameContext(configuration, new InMemoryPersistenceContextProvider(), mapInitializer, logs, new PlugInManager(null, logs, null, null), dropGenerator.Object, new ConfigurationChangeMediator());
        mapInitializer.PlugInManager = gameContext.PlugInManager;
        mapInitializer.PathFinderPool = gameContext.PathFinderPool;

        var opener = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        var stranger = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        await opener.ClientReadyAfterMapChangeAsync().ConfigureAwait(false);
        await stranger.ClientReadyAfterMapChangeAsync().ConfigureAwait(false);
        stranger.Position = opener.Position;
        opener.Money = 0;
        stranger.Money = 0;
        return (opener, stranger, logs);
    }

    /// <summary>
    /// Collects the messages which are logged as information.
    /// </summary>
    private sealed class LogCollector : ILoggerFactory, ILogger
    {
        /// <summary>
        /// Gets the collected messages.
        /// </summary>
        public ConcurrentQueue<string> Messages { get; } = new();

        /// <inheritdoc />
        public ILogger CreateLogger(string categoryName) => this;

        /// <inheritdoc />
        public void AddProvider(ILoggerProvider provider)
        {
            // not needed
        }

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Information;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (this.IsEnabled(logLevel))
            {
                this.Messages.Enqueue(formatter(state, exception));
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            // nothing to dispose
        }
    }
}
