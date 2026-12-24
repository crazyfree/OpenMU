// <copyright file="RageSkillAttackActionTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.PlayerActions.Skills;
using MUnique.OpenMU.Pathfinding;

/// <summary>
/// Tests the <see cref="RageSkillAttackAction"/>.
/// </summary>
[TestFixture]
internal class RageSkillAttackActionTest
{
    /// <summary>
    /// Tests that a rage attack during a map change (no current map) is ignored
    /// instead of throwing a <see cref="NullReferenceException"/>.
    /// </summary>
    [Test]
    public async ValueTask AttackWithoutMapIsIgnoredAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        await player.SkillList!.AddLearnedSkillAsync(new Skill { Number = 263, Range = 4 }).ConfigureAwait(false);
        player.CurrentMap = null;

        Assert.DoesNotThrowAsync(async () => await new RageSkillAttackAction().AttackAsync(player, 0xFFFF, 263).ConfigureAwait(false));
    }

    /// <summary>
    /// Tests that dark side costs an online player its mana once per cast, although it hits twice,
    /// and that it isn't performed without enough mana.
    /// </summary>
    /// <param name="skillNumber">The number of the skill.</param>
    /// <param name="mana">The mana before the attack.</param>
    /// <param name="expectedMana">The expected mana after the attack.</param>
    /// <param name="expectedHits">The expected number of hits on the target.</param>
    [TestCase(263, 100, 30, 2)]
    [TestCase(559, 100, 30, 2)]
    [TestCase(263, 70, 0, 2)]
    [TestCase(263, 69, 69, 0)]
    public async ValueTask AttackCostsManaAsync(short skillNumber, int mana, int expectedMana, int expectedHits)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        player.Position = new Point(100, 100);
        player.IsAlive = true;
        player.Attributes![Stats.CurrentMana] = mana;
        var skill = new Persistence.BasicModel.Skill { Number = skillNumber, Range = 4, SkillType = SkillType.DirectHit };
        skill.ConsumeRequirements.Add(new Persistence.BasicModel.AttributeRequirement { Attribute = Stats.CurrentMana, MinimumValue = 70 });
        await player.SkillList!.AddLearnedSkillAsync(skill).ConfigureAwait(false);
        var target = new Mock<IAttackable>();
        target.Setup(t => t.Position).Returns(new Point(101, 100));

        await new RageSkillAttackAction().AttackAsync(player, target.Object, player.SkillList.GetSkill((ushort)skillNumber)!).ConfigureAwait(false);
        await Task.Delay(1000).ConfigureAwait(false);

        Assert.That(player.Attributes[Stats.CurrentMana], Is.EqualTo(expectedMana));
        target.Verify(t => t.AttackByAsync(player, It.IsAny<SkillEntry?>(), It.IsAny<bool>(), It.IsAny<double>(), It.IsAny<bool?>()), Times.Exactly(expectedHits));
    }
}
