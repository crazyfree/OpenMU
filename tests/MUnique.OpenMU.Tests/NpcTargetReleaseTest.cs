// <copyright file="NpcTargetReleaseTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Reflection;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.NPC;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests that monsters and traps release their target when nobody observes them anymore. Otherwise, they would
/// keep the last player who was near them alive, until another player comes along.
/// </summary>
[TestFixture]
public class NpcTargetReleaseTest
{
    /// <summary>
    /// Tests that a paused monster has no target.
    /// </summary>
    [Test]
    public async ValueTask PausedMonsterReleasesTargetAsync()
    {
        await using var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        using var intelligence = new BasicMonsterIntelligence();
        await using var monster = CreateMonster(player, intelligence, TimeSpan.FromHours(1));
        intelligence.Start();
        intelligence.RegisterHit(player);
        var targetedWhileRunning = intelligence.IsTargetingPlayer(player);

        intelligence.Pause();

        Assert.That(targetedWhileRunning, Is.True);
        Assert.That(intelligence.IsTargetingPlayer(player), Is.False);
    }

    /// <summary>
    /// Tests that a hit which arrives after the pause, e.g. of a delayed skill, doesn't set the target again.
    /// </summary>
    [Test]
    public async ValueTask HitAfterPauseDoesNotSetTargetAsync()
    {
        await using var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        using var intelligence = new BasicMonsterIntelligence();
        await using var monster = CreateMonster(player, intelligence, TimeSpan.FromHours(1));
        intelligence.Start();
        intelligence.Pause();

        intelligence.RegisterHit(player);

        Assert.That(intelligence.IsTargetingPlayer(player), Is.False);
    }

    /// <summary>
    /// Tests that a tick which is still running when the monster is paused doesn't set the target again.
    /// </summary>
    [Test]
    public async ValueTask TickDuringPauseDoesNotSetTargetAsync()
    {
        await using var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        using var intelligence = new PausedWhileSearchingIntelligence(player);
        await using var monster = CreateMonster(player, intelligence, TimeSpan.FromMilliseconds(10));

        intelligence.Start();
        await intelligence.Searched.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);

        // The tick continues in the background after the search.
        await Task.Delay(100).ConfigureAwait(false);
        Assert.That(intelligence.IsTargetingPlayer(player), Is.False);
    }

    /// <summary>
    /// Tests that a paused trap has no target.
    /// </summary>
    [Test]
    public async ValueTask PausedTrapReleasesTargetAsync()
    {
        await using var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var targetField = typeof(RandomAttackInRangeTrapIntelligence).GetField("_currentTarget", BindingFlags.Instance | BindingFlags.NonPublic)!;
        using var intelligence = new RandomAttackInRangeTrapIntelligence(player.CurrentMap!);
        targetField.SetValue(intelligence, player);

        intelligence.Pause();

        Assert.That(targetField.GetValue(intelligence), Is.Null);
    }

    private static Monster CreateMonster(Player player, INpcIntelligence intelligence, TimeSpan attackDelay)
    {
        var context = player.GameContext;
        var map = player.CurrentMap!;
        var definition = new BasicModel.MonsterDefinition { Id = Guid.NewGuid(), ObjectKind = NpcObjectKind.Monster, AttackDelay = attackDelay };
        definition.Attributes.Add(new BasicModel.MonsterAttribute { AttributeDefinition = Stats.MaximumHealth, Value = 100 });
        var spawn = new BasicModel.MonsterSpawnArea { MonsterDefinition = definition, GameMap = map.Definition };
        var monster = new Monster(spawn, definition, map, context.DropGenerator, intelligence, context.PlugInManager, context.PathFinderPool);
        monster.Initialize();
        return monster;
    }

    /// <summary>
    /// An intelligence whose monster loses its last observer while it searches for the next target.
    /// </summary>
    private sealed class PausedWhileSearchingIntelligence : BasicMonsterIntelligence
    {
        private readonly Player _player;
        private readonly TaskCompletionSource _searched = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public PausedWhileSearchingIntelligence(Player player)
        {
            this._player = player;
        }

        public Task Searched => this._searched.Task;

        protected override ValueTask<IAttackable?> SearchNextTargetAsync()
        {
            this.Pause();
            this._searched.TrySetResult();
            return ValueTask.FromResult<IAttackable?>(this._player);
        }
    }
}
