// <copyright file="MagicEffectReleaseTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Runtime.CompilerServices;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests that the elements of magic effects are released, when their value depends on the attributes of a player.
/// </summary>
/// <remarks>
/// Such an element follows the attributes of the player and includes a constant value of the game configuration.
/// It must neither stay in the configuration, which would keep the player alive after leaving the game, nor stay
/// at the attributes of a player who is in the game for days (offline leveling).
/// </remarks>
[TestFixture]
public class MagicEffectReleaseTest
{
    private const float ConstantValue = 3;
    private const float EnergyFactor = 0.5f;

    /// <summary>
    /// Tests that the configuration doesn't keep an element alive, even if nobody disposed it. Through the element,
    /// it would keep the attributes of the player who left the game.
    /// </summary>
    [Test]
    public async ValueTask ConfigurationDoesNotKeepElementAliveAsync()
    {
        var definition = CreatePowerUpDefinition(Stats.GreaterDamageBonus);

        var reference = await CreateElementAndDisposePlayerAsync(definition).ConfigureAwait(false);

        CollectibleAssert.IsCollected(reference, "element of the disposed player");
        GC.KeepAlive(definition);
    }

    /// <summary>
    /// Tests that the element follows the attribute as long as it's used.
    /// </summary>
    [Test]
    public async ValueTask ElementFollowsAttributeUntilEffectEndsAsync()
    {
        await using var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        player.Attributes![Stats.BaseEnergy] = 100;
        var before = player.Attributes[Stats.GreaterDamageBonus];
        await using var effect = CreateEffect(player);
        await player.MagicEffectList.AddEffectAsync(effect).ConfigureAwait(false);
        var atStart = player.Attributes[Stats.GreaterDamageBonus] - before;

        player.Attributes[Stats.BaseEnergy] = 200;
        var afterChange = player.Attributes[Stats.GreaterDamageBonus] - before;
        await effect.DisposeAsync().ConfigureAwait(false);

        Assert.Multiple(() =>
        {
            Assert.That(atStart, Is.EqualTo(ConstantValue + (100 * EnergyFactor)).Within(0.01f));
            Assert.That(afterChange, Is.EqualTo(ConstantValue + (200 * EnergyFactor)).Within(0.01f));
            Assert.That(player.Attributes[Stats.GreaterDamageBonus], Is.EqualTo(before).Within(0.01f));
        });
    }

    /// <summary>
    /// Tests that an ended effect leaves nothing at the attributes of a player who stays in the game.
    /// </summary>
    [Test]
    public async ValueTask EndedEffectIsReleasedByPlayerAsync()
    {
        await using var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);

        var handlersBefore = CountHandlers(player);

        await player.MagicEffectList.AddEffectAsync(CreateEffect(player)).ConfigureAwait(false);
        var handlersWhileActive = CountHandlers(player);
        await player.MagicEffectList.ClearAllEffectsAsync().ConfigureAwait(false);

        Assert.That(handlersWhileActive, Is.GreaterThan(handlersBefore));
        Assert.That(CountHandlers(player), Is.EqualTo(handlersBefore));
    }

    /// <summary>
    /// Tests that a recast releases the previous elements, while the new ones keep following the attribute.
    /// </summary>
    [Test]
    public async ValueTask RecastReleasesPreviousElementsOnlyAsync()
    {
        await using var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        player.Attributes![Stats.BaseEnergy] = 100;
        var before = player.Attributes[Stats.GreaterDamageBonus];

        await player.MagicEffectList.AddEffectAsync(CreateEffect(player)).ConfigureAwait(false);
        var handlersOfOneEffect = CountHandlers(player);
        await player.MagicEffectList.AddEffectAsync(CreateEffect(player)).ConfigureAwait(false);
        player.Attributes[Stats.BaseEnergy] = 200;

        Assert.That(player.Attributes[Stats.GreaterDamageBonus] - before, Is.EqualTo(ConstantValue + (200 * EnergyFactor)).Within(0.01f));
        Assert.That(CountHandlers(player), Is.EqualTo(handlersOfOneEffect));
    }

    /// <summary>
    /// Tests that a regeneration skill, like heal, detaches its value from the attributes after using it.
    /// </summary>
    [Test]
    public async ValueTask RegenerationReleasesItsValueAsync()
    {
        await using var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        player.Attributes![Stats.BaseEnergy] = 20;
        player.Attributes[Stats.CurrentHealth] = 1;
        var effect = new BasicModel.MagicEffectDefinition { Number = 1 };
        effect.PowerUpDefinitions.Add(CreatePowerUpDefinition(Stats.CurrentHealth));
        var skillEntry = new BasicModel.SkillEntry { Skill = new BasicModel.Skill { Number = 26, MagicEffectDef = effect } };
        var handlersBefore = CountHandlers(player);

        await player.ApplyRegenerationAsync(player, skillEntry).ConfigureAwait(false);

        Assert.That(player.Attributes[Stats.CurrentHealth], Is.EqualTo(1 + ConstantValue + (20 * EnergyFactor)).Within(0.01f));
        Assert.That(CountHandlers(player), Is.EqualTo(handlersBefore));
    }

    private static int CountHandlers(Player player)
    {
        var element = player.Attributes!.GetOrCreateAttribute(Stats.BaseEnergy);
        for (var type = element.GetType(); type is not null; type = type.BaseType)
        {
            if (type.GetField(nameof(IElement.ValueChanged), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic) is { } field)
            {
                return (field.GetValue(element) as EventHandler)?.GetInvocationList().Length ?? 0;
            }
        }

        throw new InvalidOperationException("The event of the attribute was not found.");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask<WeakReference> CreateElementAndDisposePlayerAsync(BasicModel.PowerUpDefinition definition)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var reference = new WeakReference(player.Attributes!.CreateElement(definition));
        await player.DisposeAsync().ConfigureAwait(false);
        return reference;
    }

    private static MagicEffect CreateEffect(Player player)
    {
        var element = player.Attributes!.CreateElement(CreatePowerUpDefinition(Stats.GreaterDamageBonus));
        return new MagicEffect(TimeSpan.FromMinutes(1), new BasicModel.MagicEffectDefinition { Number = 1 }, new MagicEffect.ElementWithTarget(element, Stats.GreaterDamageBonus));
    }

    private static BasicModel.PowerUpDefinition CreatePowerUpDefinition(AttributeDefinition target)
    {
        var boost = new BasicModel.PowerUpDefinitionValue();
        boost.ConstantValue.Value = ConstantValue;
        boost.RelatedValues.Add(new BasicModel.AttributeRelationship
        {
            InputAttribute = Stats.BaseEnergy,
            InputOperand = EnergyFactor,
            InputOperator = InputOperator.Multiply,
        });
        return new BasicModel.PowerUpDefinition { TargetAttribute = target, Boost = boost };
    }
}
