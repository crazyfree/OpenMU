// <copyright file="SummonedMonsterIntelligenceTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Reflection;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.Pathfinding;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests which objects a summoned monster picks as its target, and how far it goes for them.
/// </summary>
[TestFixture]
public class SummonedMonsterIntelligenceTest
{
    /// <summary>
    /// Verifies that a summon picks living monsters, and neither guards, which can't be damaged, nor other summons.
    /// </summary>
    /// <param name="objectKind">The kind of the object near the summon's owner.</param>
    /// <param name="summoned">Whether the object is another player's summon.</param>
    /// <param name="expected">Whether the summon picks it as its target.</param>
    [TestCase(NpcObjectKind.Monster, false, true)]
    [TestCase(NpcObjectKind.Guard, false, false)]
    [TestCase(NpcObjectKind.Monster, true, false)]
    public async ValueTask SummonPicksOnlyMonstersAsync(NpcObjectKind objectKind, bool summoned, bool expected)
    {
        await using var owner = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        await using var otherOwner = await PlayerTestHelper.CreatePlayerAsync(owner.GameContext).ConfigureAwait(false);
        var context = owner.GameContext;
        var map = owner.CurrentMap!;
        var definition = new BasicModel.MonsterDefinition { Id = Guid.NewGuid(), ObjectKind = objectKind };
        definition.Attributes.Add(new BasicModel.MonsterAttribute { AttributeDefinition = Stats.MaximumHealth, Value = 100 });
        var spawn = new BasicModel.MonsterSpawnArea { MonsterDefinition = definition, GameMap = map.Definition };
        INpcIntelligence intelligence = summoned ? new SummonedMonsterIntelligence(otherOwner) : new BasicMonsterIntelligence();
        await using var candidate = new Monster(spawn, definition, map, context.DropGenerator, intelligence, context.PlugInManager, context.PathFinderPool);
        candidate.Initialize();

        Assert.That(SummonedMonsterIntelligence.IsTarget(candidate), Is.EqualTo(expected));
    }

    /// <summary>
    /// Verifies that a summon reaches and attacks every monster which it may pick as target, also when its own view range is short.
    /// </summary>
    /// <param name="viewRange">The view range of the summon.</param>
    /// <param name="attackRange">The attack range of the summon.</param>
    /// <param name="distance">The distance between the owner and the monster.</param>
    [TestCase(3, 2, 4)]
    [TestCase(3, 2, 8)]
    [TestCase(7, 1, 6)]
    [TestCase(7, 1, 8)]
    [TestCase(7, 4, 8)]
    public async ValueTask SummonAttacksMonstersAroundItsOwnerAsync(short viewRange, byte attackRange, byte distance)
    {
        await using var owner = await CreateOwnerAsync().ConfigureAwait(false);
        await using var target = await AddMonsterAsync(owner, (byte)(owner.Position.X + distance)).ConfigureAwait(false);
        await owner.CreateSummonedMonsterAsync(CreateDefinition(viewRange, attackRange)).ConfigureAwait(false);
        var health = target.Health;

        for (var i = 0; i < 20 && target.Health == health; i++)
        {
            await TickAsync(owner).ConfigureAwait(false);
        }

        Assert.That(target.Health, Is.LessThan(health));
    }

    /// <summary>
    /// Verifies that a summon leaves its living target and comes back when its owner walks away.
    /// </summary>
    [Test]
    public async ValueTask SummonFollowsOwnerAwayFromTargetAsync()
    {
        await using var owner = await CreateOwnerAsync().ConfigureAwait(false);
        await using var target = await AddMonsterAsync(owner, (byte)(owner.Position.X + 4)).ConfigureAwait(false);
        await owner.CreateSummonedMonsterAsync(CreateDefinition(7, 1)).ConfigureAwait(false);
        var health = target.Health;
        for (var i = 0; i < 20 && target.Health == health; i++)
        {
            await TickAsync(owner).ConfigureAwait(false);
        }

        await owner.MoveAsync(new Point((byte)(owner.Position.X - 8), owner.Position.Y)).ConfigureAwait(false);
        for (var i = 0; i < 5; i++)
        {
            await TickAsync(owner).ConfigureAwait(false);
        }

        // It moves around its owner by up to 3 coordinates.
        Assert.That(target.IsAlive, Is.True);
        Assert.That(owner.Summon!.Value.Item1.IsInRange(owner.Position, 5), Is.True);
    }

    private static async ValueTask<Player> CreateOwnerAsync()
    {
        var owner = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var terrain = owner.CurrentMap!.Terrain;
        for (var x = 60; x < 140; x++)
        {
            for (var y = 60; y < 140; y++)
            {
                terrain.AIgrid[x, y] = 1;
                terrain.WalkMap[x, y] = true;
                terrain.SafezoneMap[x, y] = false;
            }
        }

        // Without it, the owner would only see a small part of the map around it.
        owner.GameContext.Configuration.InfoRange = 12;
        await owner.ClientReadyAfterMapChangeAsync().ConfigureAwait(false);
        await owner.MoveAsync(new Point(100, 100)).ConfigureAwait(false);
        return owner;
    }

    private static BasicModel.MonsterDefinition CreateDefinition(short viewRange, byte attackRange)
    {
        // The timer never elapses, because the tests execute the ticks.
        var definition = new BasicModel.MonsterDefinition
        {
            Id = Guid.NewGuid(),
            ObjectKind = NpcObjectKind.Monster,
            ViewRange = viewRange,
            AttackRange = attackRange,
            MoveRange = 3,
            AttackDelay = TimeSpan.FromHours(1),
            MoveDelay = TimeSpan.FromMilliseconds(2),
        };
        definition.Attributes.Add(new BasicModel.MonsterAttribute { AttributeDefinition = Stats.Level, Value = 50 });
        definition.Attributes.Add(new BasicModel.MonsterAttribute { AttributeDefinition = Stats.MaximumHealth, Value = 1000000 });
        definition.Attributes.Add(new BasicModel.MonsterAttribute { AttributeDefinition = Stats.MinimumPhysBaseDmg, Value = 10 });
        definition.Attributes.Add(new BasicModel.MonsterAttribute { AttributeDefinition = Stats.MaximumPhysBaseDmg, Value = 20 });
        definition.Attributes.Add(new BasicModel.MonsterAttribute { AttributeDefinition = Stats.AttackRatePvm, Value = 1000 });
        return definition;
    }

    private static async ValueTask<Monster> AddMonsterAsync(Player owner, byte x)
    {
        var context = owner.GameContext;
        var map = owner.CurrentMap!;
        var definition = CreateDefinition(0, 1);
        var spawn = new BasicModel.MonsterSpawnArea { MonsterDefinition = definition, GameMap = map.Definition, X1 = x, X2 = x, Y1 = owner.Position.Y, Y2 = owner.Position.Y, Quantity = 1 };
        var monster = new Monster(spawn, definition, map, context.DropGenerator, new BasicMonsterIntelligence(), context.PlugInManager, context.PathFinderPool);
        monster.Initialize();
        await map.AddAsync(monster).ConfigureAwait(false);
        return monster;
    }

    /// <summary>
    /// Executes one tick of the summon and waits until its walk ended.
    /// </summary>
    private static async ValueTask TickAsync(Player owner)
    {
        var (summon, intelligence) = owner.Summon!.Value;
        var tick = typeof(BasicMonsterIntelligence).GetMethod("TickAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
        await ((ValueTask)tick.Invoke(intelligence, null)!).ConfigureAwait(false);
        for (var i = 0; i < 200 && summon.IsWalking; i++)
        {
            await Task.Delay(5).ConfigureAwait(false);
        }
    }
}
