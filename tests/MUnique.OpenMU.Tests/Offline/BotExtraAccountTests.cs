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
using MUnique.OpenMU.GameLogic.Offline;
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
        this._configuration = new BotConfiguration { ExtraAccountsKeepValuables = true };
        if (this._gameContext.FeaturePlugIns.GetPlugIn<BotFeaturePlugIn>() is null)
        {
            this._gameContext.FeaturePlugIns.AddPlugIn(new BotFeaturePlugIn(), true);
        }

        this._gameContext.FeaturePlugIns.GetPlugIn<BotFeaturePlugIn>()!.Configuration = this._configuration;
    }

    /// <summary>
    /// Jewels are only used up or offered for sale when the valuables aren't kept.
    /// </summary>
    /// <param name="isExtraAccount">Whether the bot animates an existing account.</param>
    /// <param name="keepValuables">Whether the extra accounts keep their valuables.</param>
    /// <param name="isKept">Whether the jewels are expected to be kept.</param>
    [TestCase(true, true, true)]
    [TestCase(true, false, false)]
    [TestCase(false, true, false)]
    public async ValueTask JewelsAreKeptAsync(bool isExtraAccount, bool keepValuables, bool isKept)
    {
        this._configuration.ExtraAccountsKeepValuables = keepValuables;
        var bot = await this.CreateBotAsync(isExtraAccount).ConfigureAwait(false);
        await AddItemAsync(bot, InventoryConstants.LeftHandSlot, new ItemIdentifier(0, 0)).ConfigureAwait(false);
        await AddItemAsync(bot, FirstBackpackSlot, ItemConstants.JewelOfBless).ConfigureAwait(false);
        await AddItemAsync(bot, FirstBackpackSlot + 1, ItemConstants.JewelOfChaos).ConfigureAwait(false);

        Assert.That(BotJewelHandler.HasPendingUpgrade(bot), Is.EqualTo(!isKept));
        Assert.That(BotJewelHandler.HasSurplus(bot), Is.EqualTo(!isKept));
        Assert.That(BotShoppingHandler.NeedsShopping(bot), Is.EqualTo(!isKept));
    }

    /// <summary>
    /// An excellent item is no reason to visit a merchant when the valuables are kept, but an ordinary item still is.
    /// </summary>
    /// <param name="isExcellent">Whether the item is excellent.</param>
    /// <param name="keepValuables">Whether the extra accounts keep their valuables.</param>
    /// <param name="isSold">Whether the item is expected to be sold.</param>
    [TestCase(true, true, false)]
    [TestCase(true, false, true)]
    [TestCase(false, true, true)]
    public async ValueTask ExcellentItemsAreNotSoldAsync(bool isExcellent, bool keepValuables, bool isSold)
    {
        this._configuration.ExtraAccountsKeepValuables = keepValuables;
        var bot = await this.CreateBotAsync(true).ConfigureAwait(false);
        await AddItemAsync(bot, FirstBackpackSlot, new ItemIdentifier(0, 0), isExcellent).ConfigureAwait(false);

        Assert.That(BotShoppingHandler.NeedsShopping(bot), Is.EqualTo(isSold));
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
    /// The groups are as few as possible, and nobody is left alone when it can be avoided.
    /// </summary>
    /// <param name="count">The number of bots.</param>
    /// <param name="expectedSizes">The expected group sizes.</param>
    [TestCase(0, new int[0])]
    [TestCase(1, new[] { 1 })]
    [TestCase(5, new[] { 5 })]
    [TestCase(6, new[] { 3, 3 })]
    [TestCase(11, new[] { 4, 4, 3 })]
    [TestCase(21, new[] { 5, 4, 4, 4, 4 })]
    public void SplitsEvenly(int count, int[] expectedSizes)
    {
        var bots = Enumerable.Range(0, count).ToList();

        var groups = BotPartyComposer.SplitEvenly(bots, 5);

        Assert.That(groups.Select(g => g.Count), Is.EqualTo(expectedSizes));
        Assert.That(groups.SelectMany(g => g), Is.EqualTo(bots));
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

    private static async ValueTask AddItemAsync(Player player, int slot, ItemIdentifier identifier, bool isExcellent = false)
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
        definition.Object.Height = 1;
        definition.Object.MaximumItemLevel = 15;
        definition.Object.Durability = 1;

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
        Assert.That(await player.Inventory!.AddItemAsync((byte)slot, item.Object).ConfigureAwait(false), Is.True);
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

    private async ValueTask CreateAccountsAsync(IEnumerable<string> loginNames)
    {
        using var context = this._gameContext.PersistenceContextProvider.CreateNewContext();
        var characterClass = context.CreateNew<CharacterClass>();
        characterClass.HomeMap = this._gameContext.Configuration.Maps.First();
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
                account.Characters.Add(character);
            }
        }

        await context.SaveChangesAsync().ConfigureAwait(false);
    }
}
