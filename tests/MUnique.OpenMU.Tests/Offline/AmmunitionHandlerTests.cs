// <copyright file="AmmunitionHandlerTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests.Offline;

using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix;
using Item = MUnique.OpenMU.Persistence.BasicModel.Item;

/// <summary>
/// Tests for <see cref="AmmunitionHandler"/>, with the item definitions of season 6.
/// </summary>
[TestFixture]
public class AmmunitionHandlerTests
{
    private const byte Bolts = 7;
    private const byte SerpentCrossbow = 12;
    private const byte Arrows = 15;
    private const byte ElvenBow = 2;
    private const byte FirstBagSlot = 12;

    private GameConfiguration _seasonSix = null!;
    private IGameContext _gameContext = null!;

    /// <summary>
    /// Loads the item definitions once for all tests.
    /// </summary>
    [OneTimeSetUp]
    public async Task LoadItemsAsync()
    {
        var contextProvider = new InMemoryPersistenceContextProvider();
        await new DataInitialization(contextProvider, NullLoggerFactory.Instance).CreateInitialDataAsync(1, false).ConfigureAwait(false);
        using var context = contextProvider.CreateNewConfigurationContext();
        this._seasonSix = (await context.GetAsync<GameConfiguration>().ConfigureAwait(false)).First();
    }

    /// <summary>
    /// Sets up a fresh game context before each test.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this._gameContext = GameContextTestHelper.CreateGameContext();
    }

    /// <summary>
    /// The next stack is equipped into the empty hand: bolts for a crossbow, arrows for a bow,
    /// even if the other kind comes first in the inventory.
    /// </summary>
    /// <param name="weapon">The number of the weapon.</param>
    /// <param name="fitting">The number of the fitting ammunition.</param>
    /// <param name="other">The number of the other ammunition.</param>
    [TestCase(SerpentCrossbow, Bolts, Arrows)]
    [TestCase(ElvenBow, Arrows, Bolts)]
    public async ValueTask EquipsFirstFittingStackAsync(byte weapon, byte fitting, byte other)
    {
        var player = await this.CreatePlayerWithWeaponAsync(weapon).ConfigureAwait(false);
        await this.AddAsync(player, other, FirstBagSlot).ConfigureAwait(false);
        await this.AddAsync(player, fitting, FirstBagSlot + 2).ConfigureAwait(false);
        var expected = await this.AddAsync(player, fitting, FirstBagSlot + 1).ConfigureAwait(false);

        await new AmmunitionHandler(player).EquipNextAmmunitionAsync().ConfigureAwait(false);

        Assert.That(player.Inventory!.EquippedAmmunitionItem, Is.SameAs(expected));
        Assert.That(player.Inventory.GetItem(FirstBagSlot + 1), Is.Null);
        Assert.That(player.Inventory.GetItem(FirstBagSlot + 2), Is.Not.Null);
    }

    /// <summary>
    /// A stack which isn't used up yet stays equipped.
    /// </summary>
    [Test]
    public async ValueTask KeepsEquippedStackAsync()
    {
        var player = await this.CreatePlayerWithWeaponAsync(SerpentCrossbow).ConfigureAwait(false);
        var equipped = await this.AddAsync(player, Bolts, InventoryConstants.RightHandSlot, 1).ConfigureAwait(false);
        var next = await this.AddAsync(player, Bolts, FirstBagSlot).ConfigureAwait(false);

        await new AmmunitionHandler(player).EquipNextAmmunitionAsync().ConfigureAwait(false);

        Assert.That(player.Inventory!.EquippedAmmunitionItem, Is.SameAs(equipped));
        Assert.That(next.ItemSlot, Is.EqualTo(FirstBagSlot));
    }

    /// <summary>
    /// Without fitting ammunition the hand stays empty, nothing is created for free.
    /// </summary>
    [Test]
    public async ValueTask LeavesHandEmptyWithoutFittingStackAsync()
    {
        var player = await this.CreatePlayerWithWeaponAsync(SerpentCrossbow).ConfigureAwait(false);
        await this.AddAsync(player, Arrows, FirstBagSlot).ConfigureAwait(false);

        await new AmmunitionHandler(player).EquipNextAmmunitionAsync().ConfigureAwait(false);

        Assert.That(player.Inventory!.EquippedAmmunitionItem, Is.Null);
        Assert.That(player.Inventory.Items.Count(), Is.EqualTo(2));
    }

    /// <summary>
    /// Other weapons don't get ammunition into their empty hand.
    /// </summary>
    [Test]
    public async ValueTask IgnoresWeaponsWithoutAmmunitionAsync()
    {
        var player = await this.CreateOfflinePlayerAsync().ConfigureAwait(false);
        await this.AddAsync(player, 0, InventoryConstants.LeftHandSlot, group: 0).ConfigureAwait(false);
        await this.AddAsync(player, Bolts, FirstBagSlot).ConfigureAwait(false);

        await new AmmunitionHandler(player).EquipNextAmmunitionAsync().ConfigureAwait(false);

        Assert.That(player.Inventory!.EquippedAmmunitionItem, Is.Null);
    }

    /// <summary>
    /// The offline loop equips the next stack by itself, after the equipped one was destroyed.
    /// </summary>
    [Test]
    public async ValueTask OfflineLoopReplacesUsedUpStackAsync()
    {
        var player = await this.CreatePlayerWithWeaponAsync(SerpentCrossbow).ConfigureAwait(false);
        player.TryAddMoney(100_000_000);
        var usedUp = await this.AddAsync(player, Bolts, InventoryConstants.RightHandSlot).ConfigureAwait(false);
        var next = await this.AddAsync(player, Bolts, FirstBagSlot).ConfigureAwait(false);
        await player.DestroyInventoryItemAsync(usedUp).ConfigureAwait(false);

        await using var helper = new OfflinePlayerMuHelper(player);
        helper.Start();

        Assert.That(() => player.Inventory!.EquippedAmmunitionItem, Is.SameAs(next).After(5000, 50));
    }

    private async ValueTask<OfflinePlayer> CreatePlayerWithWeaponAsync(byte weapon)
    {
        var player = await this.CreateOfflinePlayerAsync().ConfigureAwait(false);
        var slot = weapon == ElvenBow ? InventoryConstants.RightHandSlot : InventoryConstants.LeftHandSlot;
        await this.AddAsync(player, weapon, slot).ConfigureAwait(false);
        return player;
    }

    private async ValueTask<OfflinePlayer> CreateOfflinePlayerAsync()
    {
        var player = await PlayerTestHelper.CreateOfflineLevelingPlayerAsync(this._gameContext).ConfigureAwait(false);
        player.SelectedCharacter!.CharacterClass = this._seasonSix.Items.Single(i => i.Group == 4 && i.Number == Bolts).QualifiedCharacters.First();
        return player;
    }

    private async ValueTask<Item> AddAsync(Player player, byte number, int slot, byte durability = 255, byte group = 4)
    {
        var definition = this._seasonSix.Items.Single(i => i.Group == group && i.Number == number);
        var item = new Item { Definition = definition, Durability = durability };
        Assert.That(await player.Inventory!.AddItemAsync((byte)slot, item).ConfigureAwait(false), Is.True);
        return item;
    }
}
