// <copyright file="PoisonDamageLimitPlugInTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.PlugIns;
using MonsterAttribute = MUnique.OpenMU.Persistence.BasicModel.MonsterAttribute;
using MonsterDefinition = MUnique.OpenMU.Persistence.BasicModel.MonsterDefinition;

/// <summary>
/// Tests for the <see cref="PoisonDamageLimitPlugIn"/>.
/// </summary>
[TestFixture]
public class PoisonDamageLimitPlugInTests
{
    private const int BossHealth = 500_000;

    /// <summary>
    /// Tests that the limit only cuts the damage above it, and only when the plugin is active.
    /// </summary>
    /// <param name="isActive">If set to <c>true</c>, the plugin is active.</param>
    /// <param name="damage">The calculated damage.</param>
    /// <param name="expectedDamage">The expected damage.</param>
    [TestCase(true, 15_000f, 600f)]
    [TestCase(true, 600f, 600f)]
    [TestCase(true, 60f, 60f)]
    [TestCase(false, 15_000f, 15_000f)]
    public async Task LimitsDamageToMonstersAsync(bool isActive, float damage, float expectedDamage)
    {
        var gameContext = CreateGameContext(isActive);
        var player = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        await using var disposePlayer = player.ConfigureAwait(false);
        using var monster = await CreateMonsterAsync(gameContext).ConfigureAwait(false);

        Assert.That(PoisonDamageLimitPlugIn.LimitDamage(player, monster, damage), Is.EqualTo(expectedDamage));
    }

    /// <summary>
    /// Tests that the poison of a player on another player isn't limited.
    /// </summary>
    [Test]
    public async Task DoesNotLimitDamageToPlayersAsync()
    {
        var gameContext = CreateGameContext(true);
        var attacker = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        await using var disposeAttacker = attacker.ConfigureAwait(false);
        var target = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        await using var disposeTarget = target.ConfigureAwait(false);

        Assert.That(PoisonDamageLimitPlugIn.LimitDamage(attacker, target, 15_000), Is.EqualTo(15_000));
    }

    /// <summary>
    /// Tests that server owners have to opt in, and that the default limit is 600.
    /// </summary>
    [Test]
    public void IsDisabledByDefaultWithLimitOf600()
    {
        var plugIn = new PoisonDamageLimitPlugIn();

        Assert.That(plugIn, Is.InstanceOf<IDisabledByDefault>());
        Assert.That(((PoisonDamageLimitPlugInConfiguration)plugIn.CreateDefaultConfig()).MaximumDamagePerTick, Is.EqualTo(600));
    }

    /// <summary>
    /// Tests that a real tick of the poison effect takes the limited damage from the health of a boss.
    /// </summary>
    /// <param name="isActive">If set to <c>true</c>, the plugin is active.</param>
    /// <param name="expectedDamage">The expected damage.</param>
    [TestCase(true, 600)]
    [TestCase(false, 15_000)]
    public async Task PoisonTickTakesLimitedDamageAsync(bool isActive, int expectedDamage)
    {
        var gameContext = CreateGameContext(isActive);
        var player = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        await using var disposePlayer = player.ConfigureAwait(false);
        player.Attributes!.AddElement(new SimpleElement(0.03f, AggregateType.AddRaw), Stats.PoisonDamageMultiplier);
        using var monster = await CreateMonsterAsync(gameContext).ConfigureAwait(false);
        using var effect = new PoisonMagicEffect(new SimpleElement(1, AggregateType.AddRaw), new MUnique.OpenMU.Persistence.BasicModel.MagicEffectDefinition(), TimeSpan.FromSeconds(10), player, monster);

        Assert.That(() => monster.Health, Is.LessThan(BossHealth).After(5000, 50));
        Assert.That(BossHealth - monster.Health, Is.EqualTo(expectedDamage).Within(1));
    }

    private static IGameContext CreateGameContext(bool isPlugInActive)
    {
        var gameContext = GameContextTestHelper.CreateGameContext(
        [
            new PlugInConfiguration { TypeId = typeof(PoisonDamageLimitPlugIn).GUID, IsActive = isPlugInActive },
        ]);
        if (gameContext.FeaturePlugIns.GetPlugIn<PoisonDamageLimitPlugIn>() is { } plugIn)
        {
            plugIn.Configuration = new PoisonDamageLimitPlugInConfiguration();
        }

        return gameContext;
    }

    private static async Task<Monster> CreateMonsterAsync(IGameContext gameContext)
    {
        // A unique id, because the attributes of monster definitions are cached by their id.
        var definition = new MonsterDefinition { Id = Guid.NewGuid(), ObjectKind = NpcObjectKind.Monster };
        definition.Attributes.Add(new MonsterAttribute { AttributeDefinition = Stats.MaximumHealth, Value = BossHealth });
        var map = await gameContext.GetMapAsync(0).ConfigureAwait(false)
                  ?? throw new InvalidOperationException("The test map is not available.");
        var spawnArea = new MonsterSpawnArea { MonsterDefinition = definition, GameMap = map.Definition, X1 = 100, Y1 = 100, X2 = 100, Y2 = 100, Quantity = 1 };
        var monster = new Monster(spawnArea, definition, map, NullDropGenerator.Instance, new Mock<INpcIntelligence>().Object, gameContext.PlugInManager, gameContext.PathFinderPool);
        monster.Initialize();
        return monster;
    }
}
