// <copyright file="NonPvpServerTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.MiniGames;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.Pet;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests the game server's PvP setting and its exceptions.
/// </summary>
[TestFixture]
public class NonPvpServerTests
{
    /// <summary>
    /// Verifies whether player attacks are blocked by the server's PvP setting.
    /// </summary>
    /// <param name="pvpEnabled">Whether the server allows PvP.</param>
    /// <param name="hasBattleZone">Whether the map has a battle zone.</param>
    /// <param name="allowMiniGamePvp">Whether the mini-game allows player killing, or null outside a mini-game.</param>
    /// <param name="expectHit">Whether the attack should be processed.</param>
    [TestCase(false, false, null, false)]
    [TestCase(true, false, null, true)]
    [TestCase(false, true, null, true)]
    [TestCase(false, false, false, false)]
    [TestCase(false, false, true, true)]
    public async ValueTask PlayerAttacksRespectServerSettingsAsync(bool pvpEnabled, bool hasBattleZone, bool? allowMiniGamePvp, bool expectHit)
    {
        var context = GameContextTestHelper.CreateGameContext(pvpEnabled: pvpEnabled);
        await using var attacker = await PlayerTestHelper.CreatePlayerAsync(context).ConfigureAwait(false);
        await using var target = await PlayerTestHelper.CreatePlayerAsync(context).ConfigureAwait(false);
        if (hasBattleZone)
        {
            target.CurrentMap!.Definition.BattleZone = new BattleZoneDefinition();
        }

        await using var miniGame = allowMiniGamePvp is { } allowPvp ? CreateMiniGame(target, allowPvp) : null;
        target.CurrentMiniGame = miniGame;

        var hit = await target.AttackByAsync(attacker, null, false).ConfigureAwait(false);

        Assert.That(hit.HasValue, Is.EqualTo(expectHit));
    }

    /// <summary>
    /// Verifies that monsters can damage players even in a non-PvP mini-game, and that summons and ravens cannot.
    /// </summary>
    [Test]
    public async ValueTask MonsterDamageRemainsEnabledWhilePlayerOwnedAttacksAreBlockedAsync()
    {
        await using var owner = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var context = owner.GameContext;
        await using var target = await PlayerTestHelper.CreatePlayerAsync(context).ConfigureAwait(false);
        await using var miniGame = CreateMiniGame(target, false);
        var map = target.CurrentMap!;
        var definition = new BasicModel.MonsterDefinition { Id = Guid.NewGuid() };
        definition.Attributes.Add(new BasicModel.MonsterAttribute { AttributeDefinition = Stats.AttackRatePvm, Value = 1000 });
        definition.Attributes.Add(new BasicModel.MonsterAttribute { AttributeDefinition = Stats.MinimumPhysBaseDmg, Value = 10 });
        definition.Attributes.Add(new BasicModel.MonsterAttribute { AttributeDefinition = Stats.MaximumPhysBaseDmg, Value = 10 });
        var spawn = new BasicModel.MonsterSpawnArea { MonsterDefinition = definition, GameMap = map.Definition };
        await using var monster = new Monster(spawn, definition, map, context.DropGenerator, new BasicMonsterIntelligence(), context.PlugInManager, context.PathFinderPool);
        await using var summon = new Monster(spawn, definition, map, context.DropGenerator, new SummonedMonsterIntelligence(owner), context.PlugInManager, context.PathFinderPool);
        var raven = new AttackerSurrogate(owner, owner.Attributes!);
        var summonHit = await target.AttackByAsync(summon, null, false).ConfigureAwait(false);
        var ravenHit = await target.AttackByAsync(raven, null, false).ConfigureAwait(false);
        target.CurrentMiniGame = miniGame;
        target.Attributes![Stats.CurrentHealth] = 100;

        var monsterHit = await target.AttackByAsync(monster, null, false).ConfigureAwait(false);

        Assert.Multiple(() =>
        {
            Assert.That(summonHit, Is.Null);
            Assert.That(ravenHit, Is.Null);
            Assert.That(monsterHit?.HealthDamage, Is.GreaterThan(0));
            Assert.That(target.Attributes[Stats.CurrentHealth], Is.LessThan(100));
        });
    }

    /// <summary>
    /// Verifies that indirect player damage respects the non-PvP setting.
    /// </summary>
    [Test]
    public async ValueTask IndirectPlayerDamageIsBlockedAsync()
    {
        await using var attacker = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        await using var target = await PlayerTestHelper.CreatePlayerAsync(attacker.GameContext).ConfigureAwait(false);
        target.Attributes![Stats.CurrentHealth] = 100;
        target.Attributes[Stats.CurrentShield] = 0;

        await target.ApplyPoisonDamageAsync(attacker, 10).ConfigureAwait(false);
        await target.ApplyBleedingDamageAsync(attacker, 10).ConfigureAwait(false);
        await target.ReflectDamageAsync(attacker, 10).ConfigureAwait(false);

        Assert.That(target.Attributes[Stats.CurrentHealth], Is.EqualTo(100));
    }

    private static MiniGameContext CreateMiniGame(Player target, bool allowPlayerKilling)
    {
        var mapDefinition = target.CurrentMap!.Definition;
        var definition = new BasicModel.MiniGameDefinition { Entrance = new BasicModel.ExitGate { Map = mapDefinition } };
        var initializer = new Mock<IMapInitializer>();
        initializer.Setup(i => i.CreateGameMap(mapDefinition)).Returns(new GameMap(mapDefinition, TimeSpan.FromMinutes(1), 8));
        var miniGame = new Mock<MiniGameContext>(new MiniGameMapKey(mapDefinition.Number, 0, string.Empty), definition, target.GameContext, initializer.Object) { CallBase = true };
        miniGame.SetupGet(g => g.AllowPlayerKilling).Returns(allowPlayerKilling);
        return miniGame.Object;
    }
}
