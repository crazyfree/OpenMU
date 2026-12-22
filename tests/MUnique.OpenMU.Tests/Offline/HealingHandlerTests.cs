// <copyright file="HealingHandlerTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests.Offline;

using Moq;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.MuHelper;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.GameLogic.PlayerActions.ItemConsumeActions;
using MUnique.OpenMU.GameServer.RemoteView.MuHelper;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests for <see cref="HealingHandler"/>.
/// </summary>
[TestFixture]
public class HealingHandlerTests
{
    private const short ManaSkillNumber = 300;
    private const int ManaSkillCost = 50;
    private const float FullDurability = 3;

    private static readonly byte BackpackSlot = (byte)(InventoryConstants.LastEquippableItemSlotIndex + 1);

    private IGameContext _gameContext = null!;

    /// <summary>
    /// Sets up a fresh game context before each test, with the potions of the tests drinkable.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this._gameContext = GameContextTestHelper.CreateGameContext(
        [
            new PlugInConfiguration { TypeId = typeof(SmallHealthPotionConsumeHandlerPlugIn).GUID, IsActive = true },
            new PlugInConfiguration { TypeId = typeof(SmallManaPotionConsumeHandler).GUID, IsActive = true },
        ]);
    }

    /// <summary>
    /// Tests that <see cref="HealingHandler.PerformHealthRecoveryAsync"/> does nothing
    /// when config is null.
    /// </summary>
    [Test]
    public async ValueTask DoesNothingWhenConfigNullAsync()
    {
        // Arrange
        var player = await this.CreateOfflinePlayerAsync().ConfigureAwait(false);
        var handler = new HealingHandler(player, null);

        // Act
        await handler.PerformHealthRecoveryAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Tests that <see cref="HealingHandler.PerformHealthRecoveryAsync"/> does not consume
    /// a potion when the player's HP is above the threshold.
    /// </summary>
    [Test]
    public async ValueTask DoesNotUsePotionAboveThresholdAsync()
    {
        // Arrange
        var player = await this.CreateOfflinePlayerAsync().ConfigureAwait(false);
        var maxHp = player.Attributes![Stats.MaximumHealth];
        player.Attributes[Stats.CurrentHealth] = maxHp * 0.9f;

        var potion = this.CreateHealthPotion();
        await player.Inventory!.AddItemAsync((byte)(InventoryConstants.FirstEquippableItemSlotIndex + 12), potion).ConfigureAwait(false);

        var config = new MuHelperSettings
        {
            UseHealPotion = true,
            PotionThresholdPercent = 50,
        };

        var handler = new HealingHandler(player, config);

        // Act
        await handler.PerformPotionRecoveryAsync().ConfigureAwait(false);

        // Assert
        Assert.That(player.Inventory?.GetItem(potion.ItemSlot), Is.Not.Null);
    }

    /// <summary>
    /// Tests that <see cref="HealingHandler.PerformPotionRecoveryAsync"/> drinks a health potion
    /// when the player's HP is at or below the threshold.
    /// </summary>
    [Test]
    public async ValueTask DrinksHealthPotionBelowThresholdAsync()
    {
        // Arrange
        var player = await this.CreateOfflinePlayerAsync().ConfigureAwait(false);
        player.Attributes![Stats.CurrentHealth] = player.Attributes[Stats.MaximumHealth] * 0.3f;
        var potion = await this.AddPotionAsync(player, ItemConstants.SmallHealingPotion, BackpackSlot).ConfigureAwait(false);
        var handler = new HealingHandler(player, new MuHelperSettings { UseHealPotion = true, PotionThresholdPercent = 50 });

        // Act
        await handler.PerformPotionRecoveryAsync().ConfigureAwait(false);

        // Assert
        Assert.That(potion.Durability, Is.EqualTo(FullDurability - 1));
    }

    /// <summary>
    /// Tests that a mana potion is drunk when the configured skill costs more mana than is left, also without
    /// the mana potion setting (<see cref="IMuHelperSettings.UseManaPotion"/> is <c>false</c>). This only
    /// applies to bots, because the skills of a human's offline session cost no mana.
    /// </summary>
    /// <param name="isBot">Whether the offline player is a bot.</param>
    [TestCase(true)]
    [TestCase(false)]
    public async ValueTask DrinksManaPotionWhenConfiguredSkillCostsMoreManaAsync(bool isBot)
    {
        // Arrange
        var player = await this.CreateOfflinePlayerAsync(isBot).ConfigureAwait(false);
        await AddManaSkillAsync(player).ConfigureAwait(false);
        player.Attributes![Stats.CurrentMana] = ManaSkillCost - 1;
        var potion = await this.AddPotionAsync(player, ItemConstants.SmallManaPotion, BackpackSlot).ConfigureAwait(false);
        var handler = new HealingHandler(player, new MuHelperSettings { BasicSkillId = ManaSkillNumber });

        // Act
        await handler.PerformPotionRecoveryAsync().ConfigureAwait(false);

        // Assert
        Assert.That(potion.Durability, Is.EqualTo(isBot ? FullDurability - 1 : FullDurability));
    }

    /// <summary>
    /// Tests that a bot keeps its mana potions while its configured skill is affordable.
    /// </summary>
    [Test]
    public async ValueTask DoesNotDrinkManaPotionWhenConfiguredSkillIsAffordableAsync()
    {
        // Arrange
        var player = await this.CreateOfflinePlayerAsync(isBot: true).ConfigureAwait(false);
        await AddManaSkillAsync(player).ConfigureAwait(false);
        player.Attributes![Stats.CurrentMana] = ManaSkillCost;
        var potion = await this.AddPotionAsync(player, ItemConstants.SmallManaPotion, BackpackSlot).ConfigureAwait(false);
        var handler = new HealingHandler(player, new MuHelperSettings { BasicSkillId = ManaSkillNumber });

        // Act
        await handler.PerformPotionRecoveryAsync().ConfigureAwait(false);

        // Assert
        Assert.That(potion.Durability, Is.EqualTo(FullDurability));
    }

    /// <summary>
    /// Tests that the offline player doesn't drink the potions it offers in its personal store.
    /// </summary>
    [Test]
    public async ValueTask DoesNotDrinkPotionOfPersonalStoreAsync()
    {
        // Arrange
        var player = await this.CreateOfflinePlayerAsync().ConfigureAwait(false);
        player.Attributes![Stats.CurrentHealth] = player.Attributes[Stats.MaximumHealth] * 0.3f;
        var potion = await this.AddPotionAsync(player, ItemConstants.SmallHealingPotion, InventoryConstants.FirstStoreItemSlotIndex).ConfigureAwait(false);
        var handler = new HealingHandler(player, new MuHelperSettings { UseHealPotion = true, PotionThresholdPercent = 50 });

        // Act
        await handler.PerformPotionRecoveryAsync().ConfigureAwait(false);

        // Assert
        Assert.That(potion.Durability, Is.EqualTo(FullDurability));
    }

    private static async ValueTask AddManaSkillAsync(OfflinePlayer player)
    {
        var skill = new Persistence.BasicModel.Skill { Number = ManaSkillNumber, SkillType = SkillType.DirectHit };
        skill.ConsumeRequirements.Add(new Persistence.BasicModel.AttributeRequirement { Attribute = Stats.CurrentMana, MinimumValue = ManaSkillCost });
        await player.SkillList!.AddLearnedSkillAsync(skill).ConfigureAwait(false);
    }

    private async ValueTask<OfflinePlayer> CreateOfflinePlayerAsync(bool isBot = false)
    {
        return await PlayerTestHelper.CreateOfflineLevelingPlayerAsync(this._gameContext, isBot).ConfigureAwait(false);
    }

    private async ValueTask<MUnique.OpenMU.DataModel.Entities.Item> AddPotionAsync(OfflinePlayer player, ItemIdentifier potionKind, byte slot)
    {
        var potion = this.CreatePotion(potionKind);
        potion.Durability = FullDurability;
        await player.Inventory!.AddItemAsync(slot, potion).ConfigureAwait(false);
        return potion;
    }

    private MUnique.OpenMU.DataModel.Entities.Item CreateHealthPotion() => this.CreatePotion(ItemConstants.SmallHealingPotion);

    private MUnique.OpenMU.DataModel.Entities.Item CreatePotion(ItemIdentifier potionKind)
    {
        var definition = new Mock<MUnique.OpenMU.DataModel.Configuration.Items.ItemDefinition>();
        definition.SetupAllProperties();
        definition.Setup(d => d.BasePowerUpAttributes).Returns(new List<ItemBasePowerUpDefinition>());
        definition.Setup(d => d.PossibleItemOptions).Returns(new List<ItemOptionDefinition>());
        definition.Object.Number = potionKind.Number!.Value;
        definition.Object.Group = potionKind.Group;

        var item = new Mock<MUnique.OpenMU.DataModel.Entities.Item>();
        item.SetupAllProperties();
        item.Setup(i => i.Definition).Returns(definition.Object);
        item.Setup(i => i.ItemOptions).Returns(new List<ItemOptionLink>());
        item.Setup(i => i.ItemSetGroups).Returns(new List<ItemOfItemSet>());
        item.Object.Durability = 1;

        return item.Object;
    }

}
