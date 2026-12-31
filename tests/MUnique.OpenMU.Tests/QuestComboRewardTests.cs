// <copyright file="QuestComboRewardTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.DataModel.Configuration.Quests;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.PlayerActions.Quests;
using CharacterQuestState = MUnique.OpenMU.Persistence.BasicModel.CharacterQuestState;
using QuestDefinition = MUnique.OpenMU.Persistence.BasicModel.QuestDefinition;
using QuestReward = MUnique.OpenMU.Persistence.BasicModel.QuestReward;
using Skill = MUnique.OpenMU.Persistence.BasicModel.Skill;
using SkillComboDefinition = MUnique.OpenMU.Persistence.BasicModel.SkillComboDefinition;
using SkillComboStep = MUnique.OpenMU.Persistence.BasicModel.SkillComboStep;

/// <summary>
/// Tests for the skill combo of the blade knight, which is the reward of the quest "Secret of the Dark Stone".
/// </summary>
[TestFixture]
public class QuestComboRewardTests
{
    /// <summary>
    /// Tests that the combo is available right after the quest was completed, without entering the game again.
    /// </summary>
    [Test]
    public async ValueTask ComboIsAvailableRightAfterTheQuestAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var quest = new QuestDefinition { Group = 0, Number = 3 };
        quest.Rewards.Add(new QuestReward { RewardType = QuestRewardType.Attribute, AttributeReward = Stats.IsSkillComboAvailable, Value = 1 });
        var questState = new CharacterQuestState { Group = quest.Group, ActiveQuest = quest };
        Mock.Get(player.SelectedCharacter!).Setup(c => c.QuestStates).Returns(new List<DataModel.Entities.CharacterQuestState> { questState });
        Assert.That(player.Attributes![Stats.IsSkillComboAvailable], Is.Zero);

        await new QuestCompletionAction().CompleteQuestAsync(player, quest.Group, quest.Number).ConfigureAwait(false);

        Assert.That(questState.LastFinishedQuest, Is.SameAs(quest));
        Assert.That(player.SelectedCharacter!.Attributes.Single(a => a.Definition == Stats.IsSkillComboAvailable).Value, Is.EqualTo(1));
        Assert.That(player.Attributes[Stats.IsSkillComboAvailable], Is.EqualTo(1));
    }

    /// <summary>
    /// Tests that Falling Slash, Twisting Slash and Death Stab complete a combo, again and again, but not without the first skill.
    /// </summary>
    [Test]
    public async ValueTask FallingSlashTwistingSlashDeathStabIsAComboAsync()
    {
        var fallingSlash = new Skill { Number = 19 };
        var twistingSlash = new Skill { Number = 41 };
        var deathStab = new Skill { Number = 43 };
        var definition = new SkillComboDefinition { MaximumCompletionTime = TimeSpan.FromSeconds(3) };
        definition.Steps.Add(new SkillComboStep { Order = 1, Skill = fallingSlash });
        definition.Steps.Add(new SkillComboStep { Order = 2, Skill = twistingSlash });
        definition.Steps.Add(new SkillComboStep { Order = 2, Skill = deathStab });
        definition.Steps.Add(new SkillComboStep { Order = 3, Skill = twistingSlash, IsFinalStep = true });
        definition.Steps.Add(new SkillComboStep { Order = 3, Skill = deathStab, IsFinalStep = true });
        var combo = ComboStateMachine.Create(definition);

        Assert.That(await combo.RegisterSkillAsync(twistingSlash).ConfigureAwait(false), Is.False);
        Assert.That(await combo.RegisterSkillAsync(deathStab).ConfigureAwait(false), Is.False);
        for (var i = 0; i < 2; i++)
        {
            Assert.That(await combo.RegisterSkillAsync(fallingSlash).ConfigureAwait(false), Is.False);
            Assert.That(await combo.RegisterSkillAsync(twistingSlash).ConfigureAwait(false), Is.False);
            Assert.That(await combo.RegisterSkillAsync(deathStab).ConfigureAwait(false), Is.True);
        }
    }
}
