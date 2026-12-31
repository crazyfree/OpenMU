// <copyright file="QuestItemRewardTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.DataModel.Configuration.Quests;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlayerActions.Quests;
using MUnique.OpenMU.GameLogic.PlugIns;
using CharacterQuestState = MUnique.OpenMU.Persistence.BasicModel.CharacterQuestState;
using Item = MUnique.OpenMU.Persistence.BasicModel.Item;
using ItemDefinition = MUnique.OpenMU.Persistence.BasicModel.ItemDefinition;
using QuestDefinition = MUnique.OpenMU.Persistence.BasicModel.QuestDefinition;
using QuestReward = MUnique.OpenMU.Persistence.BasicModel.QuestReward;

/// <summary>
/// Tests for the items which are rewarded by quests.
/// </summary>
[TestFixture]
public class QuestItemRewardTests
{
    /// <summary>
    /// Tests that a rewarded item has at least one piece, even if the configured reward has none,
    /// and that a configured number of pieces is kept.
    /// </summary>
    /// <param name="maximumPieces">The maximum number of pieces of the item.</param>
    /// <param name="configuredPieces">The configured number of pieces of the reward.</param>
    /// <param name="expectedPieces">The expected number of pieces in the inventory.</param>
    [TestCase(1, 0, 1)]
    [TestCase(1, 1, 1)]
    [TestCase(20, 0, 1)]
    [TestCase(20, 3, 3)]
    public async ValueTask RewardedItemHasAtLeastOnePieceAsync(byte maximumPieces, byte configuredPieces, byte expectedPieces)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var definition = new ItemDefinition { Group = 12, Number = 15, Width = 1, Height = 1, Durability = maximumPieces };
        var template = new Item { Definition = definition, Durability = configuredPieces };
        var quest = new QuestDefinition { Group = 15, Number = 4, Name = "Test Quest" };
        quest.Rewards.Add(new QuestReward { RewardType = QuestRewardType.Item, ItemReward = template });
        var questState = new CharacterQuestState { Group = quest.Group, ActiveQuest = quest };
        Mock.Get(player.SelectedCharacter!).Setup(c => c.QuestStates).Returns(new List<DataModel.Entities.CharacterQuestState> { questState });

        var plugIn = new Mock<IItemCreatedPlugIn>();
        player.GameContext.PlugInManager.RegisterPlugInAtPlugInPoint(plugIn.Object);

        await new QuestCompletionAction().CompleteQuestAsync(player, quest.Group, quest.Number).ConfigureAwait(false);

        var rewardedItem = player.Inventory!.Items.Single(item => item.Definition == definition);
        Assert.That(rewardedItem.Durability, Is.EqualTo(expectedPieces));
        plugIn.Verify(p => p.ItemCreated(player, rewardedItem, It.Is<ItemOrigin>(o => o.Type == ItemOriginType.Quest && o.Detail == "Test Quest")), Times.Once);
        Assert.That(template.Durability, Is.EqualTo(configuredPieces));
    }
}
