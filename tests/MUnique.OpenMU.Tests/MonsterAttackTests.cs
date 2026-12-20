// <copyright file="MonsterAttackTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.Views.World;
using MUnique.OpenMU.Persistence.BasicModel;
using MUnique.OpenMU.Persistence.Initialization.Skills;
using AttributeSystem = MUnique.OpenMU.AttributeSystem.AttributeSystem;
using StatAttribute = MUnique.OpenMU.AttributeSystem.StatAttribute;

/// <summary>
/// Tests monster attacks and the skill animations sent to observers.
/// </summary>
[TestFixture]
public class MonsterAttackTests
{
    /// <summary>
    /// Verifies that the animation reports poison only if it was applied to the target.
    /// </summary>
    /// <param name="poisonResistance">The resistance of the target.</param>
    /// <param name="expectedPoison">Whether the poison should be applied.</param>
    [TestCase(255, false)]
    [TestCase(0, true)]
    public async ValueTask PoisonAnimationReportsWhetherPoisonWasAppliedAsync(int poisonResistance, bool expectedPoison)
    {
        await using var observer = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var context = observer.GameContext;
        var map = observer.CurrentMap!;
        var poison = new MagicEffectDefinition
        {
            Number = (short)MagicEffectNumber.Poisoned,
            Duration = new PowerUpDefinitionValue { ConstantValue = { Value = 20 } },
        };
        poison.PowerUpDefinitions.Add(new PowerUpDefinition
        {
            TargetAttribute = Stats.IsPoisoned,
            Boost = new PowerUpDefinitionValue { ConstantValue = { Value = 1 } },
        });
        var skill = new Skill { Number = (short)SkillNumber.Poison, ElementalModifierTarget = Stats.PoisonResistance, MagicEffectDef = poison };
        var definition = new MonsterDefinition { AttackSkill = skill };
        var spawn = new MonsterSpawnArea { MonsterDefinition = definition, GameMap = map.Definition };
        await using var monster = new Monster(spawn, definition, map, context.DropGenerator, Mock.Of<INpcIntelligence>(), context.PlugInManager, context.PathFinderPool);
        await monster.AddObserverAsync(observer).ConfigureAwait(false);

        var target = new Mock<IAttackable>();
        using var attributes = new AttributeSystem([], [new StatAttribute(Stats.PoisonResistance, poisonResistance)], []);
        await using var effects = new MagicEffectsList(target.Object);
        target.SetupGet(t => t.IsAlive).Returns(true);
        target.SetupGet(t => t.Attributes).Returns(attributes);
        target.SetupGet(t => t.MagicEffectList).Returns(effects);
        target.Setup(t => t.AttackByAsync(monster, null, false, 1, null)).ReturnsAsync(new HitInfo(1, 0, default));

        await monster.AttackAsync(target.Object).ConfigureAwait(false);

        Assert.That(effects.ContainsEffect(poison.Number), Is.EqualTo(expectedPoison));
        var animation = Mock.Get(observer.ViewPlugIns.GetPlugIn<IShowSkillAnimationPlugIn>()!);
        animation.Verify(v => v.ShowSkillAnimationAsync(monster, target.Object, skill, expectedPoison), Times.Once);
    }
}
