// <copyright file="SummonedMonsterIntelligenceTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.NPC;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests which objects a summoned monster picks as its target.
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
}
