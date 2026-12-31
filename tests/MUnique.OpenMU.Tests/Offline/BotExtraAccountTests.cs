// <copyright file="BotExtraAccountTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests.Offline;

using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Bots;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.GameLogic.Resets;
using Moq;

/// <summary>
/// Tests for the bots which animate existing accounts, see <see cref="BotConfiguration.ProofOfConceptAccounts"/>.
/// </summary>
[TestFixture]
public class BotExtraAccountTests
{
    private const byte FirstBackpackSlot = 12;

    private IGameContext _gameContext = null!;
    private BotConfiguration _configuration = null!;

    /// <summary>
    /// Sets up a game context with the bot feature.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this._gameContext = GameContextTestHelper.CreateGameContext();
        this._configuration = new BotConfiguration();
        if (this._gameContext.FeaturePlugIns.GetPlugIn<BotFeaturePlugIn>() is null)
        {
            this._gameContext.FeaturePlugIns.AddPlugIn(new BotFeaturePlugIn(), true);
        }

        this._gameContext.FeaturePlugIns.GetPlugIn<BotFeaturePlugIn>()!.Configuration = this._configuration;
    }

    /// <summary>
    /// Extra accounts never sell jewels, and only use them up when it's allowed.
    /// </summary>
    /// <param name="isExtraAccount">Whether the bot animates an existing account.</param>
    /// <param name="useJewels">Whether the extra accounts use jewels.</param>
    /// <param name="isUsed">Whether the jewels are expected to be used.</param>
    /// <param name="isSold">Whether the unusable jewels are expected to be sold.</param>
    [TestCase(true, false, false, false)]
    [TestCase(true, true, true, false)]
    [TestCase(false, false, true, true)]
    public async ValueTask JewelsAreKeptAsync(bool isExtraAccount, bool useJewels, bool isUsed, bool isSold)
    {
        this._configuration.ExtraAccountsUseJewels = useJewels;
        var bot = await this.CreateBotAsync(isExtraAccount).ConfigureAwait(false);
        await AddItemAsync(bot, InventoryConstants.LeftHandSlot, new ItemIdentifier(0, 0)).ConfigureAwait(false);
        await AddItemAsync(bot, FirstBackpackSlot, ItemConstants.JewelOfBless).ConfigureAwait(false);
        await AddItemAsync(bot, FirstBackpackSlot + 1, ItemConstants.JewelOfChaos).ConfigureAwait(false);

        Assert.That(BotJewelHandler.HasPendingUpgrade(bot), Is.EqualTo(isUsed));
        Assert.That(BotJewelHandler.HasSurplus(bot), Is.EqualTo(isSold));
        Assert.That(BotShoppingHandler.NeedsShopping(bot), Is.EqualTo(isUsed || isSold));
    }

    /// <summary>
    /// Extra accounts only sell excellent items which they looted, and only when it's allowed.
    /// </summary>
    /// <param name="isExcellent">Whether the item is excellent.</param>
    /// <param name="isLoot">Whether the bot looted the item.</param>
    /// <param name="sellExcellent">Whether the extra accounts sell excellent items.</param>
    /// <param name="isSold">Whether the item is expected to be sold.</param>
    [TestCase(true, true, true, true)]
    [TestCase(true, true, false, false)]
    [TestCase(true, false, true, false)]
    [TestCase(false, true, true, false)]
    public async ValueTask OnlyLootedExcellentItemsAreSoldAsync(bool isExcellent, bool isLoot, bool sellExcellent, bool isSold)
    {
        this._configuration.ExtraAccountsSellExcellentItems = sellExcellent;
        var bot = await this.CreateBotAsync(true).ConfigureAwait(false);
        var item = await AddItemAsync(bot, FirstBackpackSlot, new ItemIdentifier(0, 0), isExcellent).ConfigureAwait(false);
        if (isLoot)
        {
            bot.AddLoot([item]);
        }

        Assert.That(BotExtraAccountStorage.MaySell(bot, item), Is.EqualTo(isSold));
        Assert.That(BotShoppingHandler.NeedsShopping(bot), Is.EqualTo(isSold));

        bot.ForgetLoot(item);
        Assert.That(BotExtraAccountStorage.MaySell(bot, item), Is.False);
    }

    /// <summary>
    /// The items are brought to the vault when the backpack fills up, as long as the vault is used and has room.
    /// </summary>
    /// <param name="itemCount">The number of items in the backpack of 64 slots.</param>
    /// <param name="useVault">Whether the extra accounts use the vault.</param>
    /// <param name="isVaultFull">Whether the vault is full.</param>
    /// <param name="needsTrip">Whether a trip to the vault is expected.</param>
    /// <param name="isFull">Whether the storage is expected to be full.</param>
    [TestCase(44, true, false, false, false)]
    [TestCase(45, true, false, true, false)]
    [TestCase(57, true, false, true, false)]
    [TestCase(57, false, false, false, true)]
    [TestCase(56, true, true, false, false)]
    [TestCase(57, true, true, false, true)]
    public async ValueTask UsesVaultUntilFullAsync(int itemCount, bool useVault, bool isVaultFull, bool needsTrip, bool isFull)
    {
        this._configuration.ExtraAccountsUseVault = useVault;
        var bot = await this.CreateBotAsync(true).ConfigureAwait(false);
        SetVault(bot, isVaultFull ? InventoryConstants.WarehouseSize : 0);
        for (var i = 0; i < itemCount; i++)
        {
            await AddItemAsync(bot, FirstBackpackSlot + i, ItemConstants.JewelOfChaos).ConfigureAwait(false);
        }

        BotExtraAccountStorage.UpdateStorageState(bot);

        Assert.That(BotExtraAccountStorage.NeedsVaultTrip(bot), Is.EqualTo(needsTrip));
        Assert.That(bot.IsStorageFull, Is.EqualTo(isFull));
        Assert.That(BotExtraAccountStorage.IsFull(bot.Account!, bot.SelectedCharacter!, this._configuration), Is.EqualTo(isFull));
    }

    /// <summary>
    /// An item doesn't fit when the only free slots are in the last row of the vault and in the first row of its extension.
    /// </summary>
    /// <param name="firstFreeSlot">The first slot of the two free rows.</param>
    /// <param name="fits">Whether an item with a height of two rows is expected to fit.</param>
    [TestCase(112, false)]
    [TestCase(104, true)]
    [TestCase(120, true)]
    public async ValueTask ItemsDoNotCrossVaultExtensionAsync(int firstFreeSlot, bool fits)
    {
        var bot = await this.CreateBotAsync(true).ConfigureAwait(false);
        SetVault(bot, Enumerable.Range(0, InventoryConstants.WarehouseSize * 2).Where(slot => slot < firstFreeSlot || slot >= firstFreeSlot + 16));
        bot.Account!.IsVaultExtended = true;
        for (var i = 0; i < 24; i++)
        {
            var item = CreateItem(ItemConstants.JewelOfChaos, false, 2);
            Assert.That(await bot.Inventory!.AddItemAsync((byte)(FirstBackpackSlot + (i / 8 * 16) + (i % 8)), item).ConfigureAwait(false), Is.True);
        }

        Assert.That(BotExtraAccountStorage.NeedsVaultTrip(bot), Is.EqualTo(fits));
    }

    /// <summary>
    /// The vault keeper gets everything but the jewels which the bot uses itself.
    /// </summary>
    /// <param name="useJewels">Whether the extra accounts use jewels.</param>
    /// <param name="expectedInBackpack">The expected number of items which remain in the backpack.</param>
    [TestCase(false, 0)]
    [TestCase(true, 2)]
    public async ValueTask StoresItemsInVaultAsync(bool useJewels, int expectedInBackpack)
    {
        this._configuration.ExtraAccountsUseJewels = useJewels;
        this._configuration.JewelStockPerKind = 2;
        var bot = await this.CreateBotAsync(true).ConfigureAwait(false);
        SetVault(bot, 5);
        for (var i = 0; i < 3; i++)
        {
            await AddItemAsync(bot, FirstBackpackSlot + i, ItemConstants.JewelOfBless).ConfigureAwait(false);
        }

        await AddItemAsync(bot, FirstBackpackSlot + 3, new ItemIdentifier(0, 0), true).ConfigureAwait(false);
        await bot.PlayerState.TryAdvanceToAsync(PlayerState.EnteredWorld).ConfigureAwait(false);
        var map = (await this._gameContext.GetMapAsync(0).ConfigureAwait(false))!;
        var definition = new Mock<MonsterDefinition>();
        definition.SetupAllProperties();
        definition.Setup(d => d.ItemCraftings).Returns(new List<MUnique.OpenMU.DataModel.Configuration.ItemCrafting.ItemCrafting>());
        definition.Setup(d => d.Attributes).Returns(new List<MonsterAttribute>());
        definition.Setup(d => d.Quests).Returns(new List<MUnique.OpenMU.DataModel.Configuration.Quests.QuestDefinition>());
        definition.Object.NpcWindow = NpcWindow.VaultStorage;
        definition.Object.ObjectKind = NpcObjectKind.PassiveNpc;
        var vaultKeeper = new NonPlayerCharacter(new MonsterSpawnArea { X1 = 100, X2 = 100, Y1 = 100, Y2 = 100, MonsterDefinition = definition.Object, GameMap = map.Definition }, definition.Object, map);
        vaultKeeper.Initialize();
        await map.AddAsync(vaultKeeper).ConfigureAwait(false);

        var position = BotExtraAccountStorage.FindVaultKeeperPosition(map);
        Assert.That(position, Is.EqualTo(vaultKeeper.Position));
        await BotExtraAccountStorage.StoreItemsAsync(bot, map, position!.Value).ConfigureAwait(false);

        Assert.That(bot.Inventory!.Items.Count(), Is.EqualTo(expectedInBackpack));
        Assert.That(bot.Account!.Vault!.Items, Has.Count.EqualTo(5 + 4 - expectedInBackpack));
        Assert.That(bot.Account.Vault.Items.Select(i => i.ItemSlot), Is.Unique);
        Assert.That(bot.OpenedNpc, Is.Null);
        Assert.That(bot.PlayerState.CurrentState, Is.EqualTo(PlayerState.EnteredWorld));
    }

    /// <summary>
    /// The bot of a full account is stopped, and doesn't start again before there is room.
    /// </summary>
    [Test]
    public async ValueTask StopsWhenFullAsync()
    {
        this._configuration.ExtraAccountsStopWhenFull = true;
        await this.CreateAccountsAsync(["extra1", "extra2"]).ConfigureAwait(false);
        var manager = new BotManager();
        try
        {
            await manager.SpawnExtraAccountAsync(this._gameContext, "extra1").ConfigureAwait(false);
            await manager.SpawnExtraAccountAsync(this._gameContext, "extra2").ConfigureAwait(false);
            manager.Bots.Single(b => b.ExtraAccountLoginName == "extra1").IsStorageFull = true;

            await manager.StopFullExtraAccountsAsync(this._gameContext).ConfigureAwait(false);

            Assert.That(manager.Bots.Select(b => b.ExtraAccountLoginName), Is.EqualTo(new[] { "extra2" }));
            Assert.That(await manager.SpawnExtraAccountAsync(this._gameContext, "extra1").ConfigureAwait(false), Is.False);
        }
        finally
        {
            await manager.StopAllAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The characters of extra accounts are not reset automatically.
    /// </summary>
    /// <param name="isExtraAccount">Whether the bot animates an existing account.</param>
    [TestCase(true)]
    [TestCase(false)]
    public async ValueTask ExtraAccountsAreNotResetAsync(bool isExtraAccount)
    {
        var bot = await this.CreateBotAsync(isExtraAccount).ConfigureAwait(false);
        bot.Attributes![MUnique.OpenMU.GameLogic.Attributes.Stats.Level] = 400;

        Assert.That(BotResetHandler.IsResetDue(bot, new ResetConfiguration { RequiredLevel = 400 }), Is.EqualTo(!isExtraAccount));
    }

    /// <summary>
    /// The bot of an account whose inventory is full only starts when it's not configured to stop.
    /// </summary>
    /// <param name="stopWhenFull">Whether the extra accounts stop when full.</param>
    /// <param name="useVault">Whether the extra accounts use the vault, which is empty.</param>
    /// <param name="starts">Whether the bot is expected to start.</param>
    [TestCase(true, false, false)]
    [TestCase(true, true, true)]
    [TestCase(false, false, true)]
    public async ValueTask StartsOnlyWithRoomAsync(bool stopWhenFull, bool useVault, bool starts)
    {
        this._configuration.ExtraAccountsStopWhenFull = stopWhenFull;
        this._configuration.ExtraAccountsUseVault = useVault;
        await this.CreateAccountsAsync(["extra1"], 60).ConfigureAwait(false);
        var manager = new BotManager();
        try
        {
            Assert.That(await manager.SpawnExtraAccountAsync(this._gameContext, "extra1").ConfigureAwait(false), Is.EqualTo(starts));
            Assert.That(this._gameContext.OfflinePlayerManager.OfflinePlayers.Count(), Is.EqualTo(starts ? 1 : 0));
        }
        finally
        {
            await manager.StopAllAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The bot of an extra account keeps hunting when it can't pay the fee, because it couldn't earn it otherwise.
    /// </summary>
    [Test]
    public async ValueTask KeepsHuntingWithoutZenAsync()
    {
        var bot = await this.CreateBotAsync(true).ConfigureAwait(false);
        bot.Attributes![MUnique.OpenMU.GameLogic.Attributes.Stats.Level] = 100;
        var handler = new ZenConsumptionHandler(bot);
        typeof(ZenConsumptionHandler)
            .GetField("_lastPayTimestamp", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(handler, DateTime.UtcNow.AddDays(-1));

        Assert.That(await handler.DeductZenAsync().ConfigureAwait(false), Is.True);
    }

    /// <summary>
    /// The bots play the first character of each account, and form one party although all have the same class.
    /// </summary>
    [Test]
    public async ValueTask FormOnePartyAsync()
    {
        string[] loginNames = ["extra1", "extra2", "extra3"];
        await this.CreateAccountsAsync(loginNames).ConfigureAwait(false);
        var manager = new BotManager();
        try
        {
            foreach (var loginName in loginNames)
            {
                Assert.That(await manager.SpawnExtraAccountAsync(this._gameContext, loginName).ConfigureAwait(false), Is.True);
                Assert.That(await manager.SpawnExtraAccountAsync(this._gameContext, loginName).ConfigureAwait(false), Is.False);
            }

            await manager.FormExtraAccountPartiesAsync(this._gameContext).ConfigureAwait(false);

            Assert.That(manager.Bots.Select(b => b.Name), Is.EquivalentTo(new[] { "extra1a", "extra2a", "extra3a" }));
            Assert.That(manager.Bots.Select(b => b.Party).Distinct().Single()?.PartyList, Has.Count.EqualTo(3));
            Assert.That(await manager.StopRandomBotAsync().ConfigureAwait(false), Is.Null, "The presence rotation must not stop them.");
        }
        finally
        {
            await manager.StopAllAsync().ConfigureAwait(false);
        }

        Assert.That(manager.BotCount, Is.Zero);
        Assert.That(this._gameContext.OfflinePlayerManager.OfflinePlayers, Is.Empty);
    }

    /// <summary>
    /// Six bots form two parties, and one again after a bot left.
    /// </summary>
    [Test]
    public async ValueTask RegroupsWhenBotLeavesAsync()
    {
        string[] loginNames = ["extra1", "extra2", "extra3", "extra4", "extra5", "extra6"];
        await this.CreateAccountsAsync(loginNames).ConfigureAwait(false);
        var manager = new BotManager();
        try
        {
            foreach (var loginName in loginNames)
            {
                await manager.SpawnExtraAccountAsync(this._gameContext, loginName).ConfigureAwait(false);
            }

            await manager.FormExtraAccountPartiesAsync(this._gameContext).ConfigureAwait(false);
            Assert.That(manager.Bots.GroupBy(b => b.Party).Select(p => p.Count()), Is.EqualTo(new[] { 3, 3 }));

            manager.Bots.First().IsStorageFull = true;
            await manager.StopFullExtraAccountsAsync(this._gameContext).ConfigureAwait(false);
            typeof(BotManager)
                .GetField("_nextExtraAccountRegroupUtc", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .SetValue(manager, DateTime.MinValue);
            await manager.FormExtraAccountPartiesAsync(this._gameContext).ConfigureAwait(false);

            Assert.That(manager.Bots.Select(b => b.Party).Distinct().Single()?.PartyList, Has.Count.EqualTo(5));
        }
        finally
        {
            await manager.StopAllAsync().ConfigureAwait(false);
        }
    }

    private static void SetVault(Player player, int itemCount) => SetVault(player, Enumerable.Range(0, itemCount));

    private static void SetVault(Player player, IEnumerable<int> usedSlots)
    {
        var vault = new Mock<ItemStorage>();
        vault.SetupAllProperties();
        vault.Setup(v => v.Items).Returns(usedSlots.Select(slot =>
        {
            var item = CreateItem(ItemConstants.JewelOfChaos, false);
            item.ItemSlot = (byte)slot;
            return item;
        }).ToList());
        Mock.Get(player.Account!).SetupProperty(a => a.Vault, vault.Object);
    }

    private static async ValueTask<Item> AddItemAsync(Player player, int slot, ItemIdentifier identifier, bool isExcellent = false)
    {
        var item = CreateItem(identifier, isExcellent);
        Assert.That(await player.Inventory!.AddItemAsync((byte)slot, item).ConfigureAwait(false), Is.True);
        return item;
    }

    private static Item CreateItem(ItemIdentifier identifier, bool isExcellent, byte height = 1)
    {
        var definition = new Mock<ItemDefinition>();
        definition.SetupAllProperties();
        definition.Setup(d => d.PossibleItemSetGroups).Returns(new List<ItemSetGroup>());
        definition.Setup(d => d.PossibleItemOptions).Returns(new List<ItemOptionDefinition>());
        definition.Setup(d => d.QualifiedCharacters).Returns(new List<CharacterClass>());
        definition.Setup(d => d.Requirements).Returns(new List<AttributeRequirement>());
        definition.Setup(d => d.BasePowerUpAttributes).Returns(new List<ItemBasePowerUpDefinition>());
        var slotType = new Mock<ItemSlotType>();
        slotType.Setup(s => s.ItemSlots).Returns(new List<int> { InventoryConstants.LeftHandSlot });
        definition.Setup(d => d.ItemSlot).Returns(slotType.Object);
        definition.Object.Group = identifier.Group;
        definition.Object.Number = identifier.Number ?? 0;
        definition.Object.Width = 1;
        definition.Object.Height = height;
        definition.Object.MaximumItemLevel = 15;
        definition.Object.Durability = 1;
        definition.Object.IsStorable = true;
        definition.Object.IsSellableToNpc = true;

        var options = new List<ItemOptionLink>();
        if (isExcellent)
        {
            options.Add(new ItemOptionLink { ItemOption = new Mock<IncreasableItemOption>().SetupAllProperties().Object });
            options[0].ItemOption!.OptionType = ItemOptionTypes.Excellent;
        }

        var item = new Mock<Item>();
        item.SetupAllProperties();
        item.Setup(i => i.ItemOptions).Returns(options);
        item.Setup(i => i.ItemSetGroups).Returns(new List<ItemOfItemSet>());
        item.Object.Definition = definition.Object;
        item.Object.Durability = 1;
        return item.Object;
    }

    private async ValueTask<BotPlayer> CreateBotAsync(bool isExtraAccount)
    {
        var donor = await PlayerTestHelper.CreatePlayerAsync(this._gameContext).ConfigureAwait(false);
        var bot = new BotPlayer(this._gameContext) { Account = donor.Account, ExtraAccountLoginName = isExtraAccount ? "extra" : null };
        await bot.PlayerState.TryAdvanceToAsync(PlayerState.LoginScreen).ConfigureAwait(false);
        await bot.PlayerState.TryAdvanceToAsync(PlayerState.Authenticated).ConfigureAwait(false);
        await bot.PlayerState.TryAdvanceToAsync(PlayerState.CharacterSelection).ConfigureAwait(false);
        await bot.SetSelectedCharacterAsync(donor.SelectedCharacter!).ConfigureAwait(false);
        return bot;
    }

    private async ValueTask CreateAccountsAsync(IEnumerable<string> loginNames, int itemCount = 0)
    {
        using var context = this._gameContext.PersistenceContextProvider.CreateNewContext();
        var characterClass = context.CreateNew<CharacterClass>();
        characterClass.HomeMap = this._gameContext.Configuration.Maps.First();
        var itemDefinition = context.CreateNew<ItemDefinition>();
        itemDefinition.Width = 1;
        itemDefinition.Height = 1;
        itemDefinition.IsStorable = true;
        foreach (var loginName in loginNames)
        {
            var account = context.CreateNew<Account>();
            account.LoginName = loginName;
            foreach (var (suffix, slot) in new[] { ("b", (byte)2), ("a", (byte)1) })
            {
                var character = context.CreateNew<Character>();
                character.Name = loginName + suffix;
                character.CharacterSlot = slot;
                character.CharacterClass = characterClass;
                character.Inventory = context.CreateNew<ItemStorage>();
                for (var i = 0; i < itemCount; i++)
                {
                    var item = context.CreateNew<Item>();
                    item.Definition = itemDefinition;
                    item.ItemSlot = (byte)(FirstBackpackSlot + i);
                    character.Inventory.Items.Add(item);
                }

                account.Characters.Add(character);
            }
        }

        await context.SaveChangesAsync().ConfigureAwait(false);
    }
}
