// <copyright file="PlayerSummonTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.NPC;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests that the summoned monster of a player is on the map of its owner, and doesn't stay on any map without it.
/// </summary>
[TestFixture]
public class PlayerSummonTests
{
    /// <summary>
    /// Verifies that the summon is removed, when its owner goes back to the character selection or logs out.
    /// </summary>
    [Test]
    public async ValueTask SummonIsRemovedWhenOwnerLeavesGameAsync()
    {
        await using var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var map = player.CurrentMap!;
        var summon = await CreateSummonAsync(player).ConfigureAwait(false);

        await player.RemoveFromGameAsync().ConfigureAwait(false);

        AssertIsRemoved(player, summon, map);
    }

    /// <summary>
    /// Verifies that the summon of an offline player is removed, when its session ends.
    /// </summary>
    [Test]
    public async ValueTask SummonIsRemovedWhenOfflineSessionEndsAsync()
    {
        await using var player = await PlayerTestHelper.CreateOfflineLevelingPlayerAsync(GameContextTestHelper.CreateGameContext()).ConfigureAwait(false);
        var map = player.CurrentMap!;
        var summon = await CreateSummonAsync(player).ConfigureAwait(false);

        await player.DisconnectAsync().ConfigureAwait(false);

        AssertIsRemoved(player, summon, map);
    }

    /// <summary>
    /// Verifies that the summon is removed, when its owner is disposed without leaving the game before.
    /// </summary>
    [Test]
    public async ValueTask SummonIsRemovedWhenOwnerIsDisposedAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var map = player.CurrentMap!;
        var summon = await CreateSummonAsync(player).ConfigureAwait(false);

        await player.DisposeAsync().ConfigureAwait(false);

        AssertIsRemoved(player, summon, map);
    }

    /// <summary>
    /// Verifies that a summon which followed its owner belongs to the new map and is removed from there,
    /// without removing the object which got its id on the previous map.
    /// </summary>
    [Test]
    public async ValueTask SummonIsRemovedFromMapToWhichItFollowedAsync()
    {
        await using var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var previousMap = player.CurrentMap!;
        var summon = await CreateSummonAsync(player).ConfigureAwait(false);

        await player.WarpToAsync(AddMapWithGate(player.GameContext)).ConfigureAwait(false);
        await player.ClientReadyAfterMapChangeAsync().ConfigureAwait(false);

        var newMap = player.CurrentMap!;
        Assert.That(newMap, Is.Not.SameAs(previousMap));
        Assert.That(summon.CurrentMap, Is.SameAs(newMap));
        Assert.That(newMap.GetObject(summon.Id), Is.SameAs(summon));

        var other = await AddObjectWithIdAsync(previousMap, summon.Id).ConfigureAwait(false);
        await player.RemoveSummonAsync().ConfigureAwait(false);

        AssertIsRemoved(player, summon, newMap);
        Assert.That(previousMap.GetObject(other.Id), Is.SameAs(other));
    }

    /// <summary>
    /// Verifies that the summon is removed when its owner leaves during a map change, without removing
    /// the object which got its id on the previous map.
    /// </summary>
    [Test]
    public async ValueTask SummonIsRemovedWhenOwnerLeavesDuringMapChangeAsync()
    {
        await using var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var previousMap = player.CurrentMap!;
        var summon = await CreateSummonAsync(player).ConfigureAwait(false);

        await player.WarpToAsync(AddMapWithGate(player.GameContext)).ConfigureAwait(false);
        Assert.That(player.CurrentMap, Is.Null);
        var other = await AddObjectWithIdAsync(previousMap, summon.Id).ConfigureAwait(false);

        await player.RemoveFromGameAsync().ConfigureAwait(false);

        AssertIsRemoved(player, summon, previousMap);
        Assert.That(previousMap.GetObject(other.Id), Is.SameAs(other));
    }

    private static async ValueTask<Monster> CreateSummonAsync(Player player)
    {
        var definition = new BasicModel.MonsterDefinition { Id = Guid.NewGuid(), ObjectKind = NpcObjectKind.Monster };
        definition.Attributes.Add(new BasicModel.MonsterAttribute { AttributeDefinition = Stats.MaximumHealth, Value = 1000 });
        await player.CreateSummonedMonsterAsync(definition).ConfigureAwait(false);

        var summon = player.Summon!.Value.Item1;
        Assert.That(player.CurrentMap!.GetObject(summon.Id), Is.SameAs(summon));
        return summon;
    }

    private static ExitGate AddMapWithGate(IGameContext gameContext)
    {
        var map = new BasicModel.GameMapDefinition { Number = 1, IsActive = true, TerrainData = new byte[ushort.MaxValue + 3] };
        gameContext.Configuration.Maps.Add(map);
        return new ExitGate { Map = map, X1 = 10, X2 = 10, Y1 = 10, Y2 = 10 };
    }

    private static async ValueTask<NonPlayerCharacter> AddObjectWithIdAsync(GameMap map, ushort id)
    {
        const int maximumAttempts = 10;
        for (var i = 0; i < maximumAttempts; i++)
        {
            var npc = new NonPlayerCharacter(new MonsterSpawnArea(), new BasicModel.MonsterDefinition(), map);
            await map.AddAsync(npc).ConfigureAwait(false);
            if (npc.Id == id)
            {
                return npc;
            }
        }

        throw new InvalidOperationException($"The id {id} wasn't assigned to another object.");
    }

    private static void AssertIsRemoved(Player player, Monster summon, GameMap map)
    {
        Assert.That(player.Summon, Is.Null);
        Assert.That(summon.IsDisposed, Is.True);
        Assert.That(map.GetAttackablesInRange(summon.Position, 5), Has.None.SameAs(summon));
        Assert.That(map.GetObject(summon.Id), Is.Not.SameAs(summon));
    }
}
