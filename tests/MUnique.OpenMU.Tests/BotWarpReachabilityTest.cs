// <copyright file="BotWarpReachabilityTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.Bots;
using MUnique.OpenMU.GameLogic.Gens;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.Pathfinding;
using MUnique.OpenMU.Tests.Offline;
using NUnit.Framework;

/// <summary>
/// Tests that a bot only travels to monsters it can get to. The test map consists of two closed-off parts,
/// like the Kanturu Ruins: monsters of level 80 in the first one, and of level 60 in the second one.
/// </summary>
[TestFixture]
public class BotWarpReachabilityTest
{
    private const short MapNumber = 137;

    private static readonly Point FirstPart = new(20, 20);
    private static readonly Point SecondPart = new(200, 200);

    /// <summary>
    /// A bot takes the entry from which it reaches the strongest monsters, wherever it is in the warp list.
    /// </summary>
    /// <param name="goodEntryFirst">Whether the entry to the stronger monsters is the first one of the warp list.</param>
    [TestCase(true)]
    [TestCase(false)]
    public async ValueTask EntryToTheStrongestReachableMonstersIsPickedAsync(bool goodEntryFirst)
    {
        var bot = await CreateBotAsync().ConfigureAwait(false);
        var map = CreateTwoPartMap();
        var good = AddWarp(bot, map, FirstPart);
        var bad = AddWarp(bot, map, SecondPart);
        if (!goodEntryFirst)
        {
            bot.GameContext.Configuration.WarpList.Remove(good);
            bot.GameContext.Configuration.WarpList.Add(good);
        }

        var isPicked = new BotNavigator(bot).TryPickWarp(map, 0, out var warp, out var level);

        Assert.That(isPicked, Is.True);
        Assert.That(warp, Is.SameAs(good).And.Not.SameAs(bad));
        Assert.That(level, Is.EqualTo(80));
    }

    /// <summary>
    /// A map is rated by the monsters which can be reached from the entry, not by all of its monsters.
    /// </summary>
    [Test]
    public async ValueTask MapIsRatedByReachableMonstersAsync()
    {
        var bot = await CreateBotAsync().ConfigureAwait(false);
        var map = CreateTwoPartMap();
        AddWarp(bot, map, SecondPart);
        var navigator = new BotNavigator(bot);

        Assert.That(navigator.TryPickWarp(map, 0, out _, out var level), Is.True);
        Assert.That(level, Is.EqualTo(60));
        Assert.That(navigator.TryPickWarp(map, 70, out _, out _), Is.False);
    }

    /// <summary>
    /// The battle zone only lets gens members in, so other bots don't try to warp to it.
    /// </summary>
    /// <param name="gens">The gens of the bot.</param>
    /// <param name="isPicked">Whether the map is expected to be picked.</param>
    [TestCase(GensType.None, false)]
    [TestCase(GensType.Duprian, true)]
    public async ValueTask BattleZoneIsOnlyPickedByGensMembersAsync(GensType gens, bool isPicked)
    {
        var bot = await CreateBotAsync().ConfigureAwait(false);
        var map = CreateTwoPartMap();
        AddWarp(bot, map, FirstPart);
        var configuration = new GensConfiguration { BattleZoneMapNumbers = new List<short> { MapNumber } };
        bot.GameContext.FeaturePlugIns.GetPlugIn<GensFeaturePlugIn>()!.Configuration = configuration;
        bot.GensMember = new GensMember { Gens = gens };

        Assert.That(new BotNavigator(bot).TryPickWarp(map, 0, out _, out _), Is.EqualTo(isPicked));
    }

    /// <summary>
    /// Two parts of a map which aren't connected are different regions, and a blocked coordinate has none.
    /// </summary>
    [Test]
    public void ClosedOffPartsAreDifferentRegions()
    {
        var regions = BotMapRegions.Get(CreateTwoPartMap());

        Assert.That(regions.GetRegion(FirstPart), Is.Not.EqualTo(BotMapRegions.NoRegion));
        Assert.That(regions.GetRegion(FirstPart), Is.EqualTo(regions.GetRegion(new Point(29, 29))));
        Assert.That(regions.GetRegion(FirstPart), Is.Not.EqualTo(regions.GetRegion(SecondPart)));
        Assert.That(regions.GetRegion(new Point(100, 100)), Is.EqualTo(BotMapRegions.NoRegion));
    }

    private static async ValueTask<OfflinePlayer> CreateBotAsync()
    {
        var bot = await PlayerTestHelper.CreateOfflineLevelingPlayerAsync(GameContextTestHelper.CreateGameContext()).ConfigureAwait(false);
        bot.Attributes![Stats.Level] = 180;
        bot.Attributes.AddElement(new SimpleElement(100, AggregateType.AddRaw), Stats.MinimumPhysBaseDmg);
        bot.Attributes.AddElement(new SimpleElement(100, AggregateType.AddRaw), Stats.MaximumPhysBaseDmg);
        return bot;
    }

    private static GameMapDefinition CreateTwoPartMap()
    {
        var terrain = new byte[ushort.MaxValue + 3];
        Array.Fill(terrain, (byte)4, 3, ushort.MaxValue);
        foreach (var part in new[] { FirstPart, SecondPart })
        {
            for (var x = 0; x < 10; x++)
            {
                for (var y = 0; y < 10; y++)
                {
                    terrain[3 + ((part.Y + y) * 256) + part.X + x] = 0;
                }
            }
        }

        var map = new MUnique.OpenMU.Persistence.BasicModel.GameMapDefinition { Id = Guid.NewGuid(), Number = MapNumber, TerrainData = terrain };
        AddMonsters(map, FirstPart, 30080, 80);
        AddMonsters(map, SecondPart, 30060, 60);
        return map;
    }

    private static void AddMonsters(GameMapDefinition map, Point part, short number, int level)
    {
        // The combat stats of monsters are cached by their number, so it must not be used by other tests.
        var monster = new MUnique.OpenMU.Persistence.BasicModel.MonsterDefinition { Number = number, ObjectKind = NpcObjectKind.Monster };
        monster.Attributes.Add(new MUnique.OpenMU.Persistence.BasicModel.MonsterAttribute { AttributeDefinition = Stats.Level, Value = level });
        map.MonsterSpawns.Add(new MUnique.OpenMU.Persistence.BasicModel.MonsterSpawnArea
        {
            MonsterDefinition = monster,
            Quantity = 5,
            SpawnTrigger = SpawnTrigger.Automatic,
            X1 = (byte)(part.X + 5),
            Y1 = (byte)(part.Y + 5),
            X2 = (byte)(part.X + 8),
            Y2 = (byte)(part.Y + 8),
        });
    }

    private static WarpInfo AddWarp(Player player, GameMapDefinition map, Point landingPoint)
    {
        var gate = new MUnique.OpenMU.Persistence.BasicModel.ExitGate
        {
            Id = Guid.NewGuid(),
            Map = map,
            X1 = landingPoint.X,
            Y1 = landingPoint.Y,
            X2 = (byte)(landingPoint.X + 1),
            Y2 = (byte)(landingPoint.Y + 1),
        };
        map.ExitGates.Add(gate);
        var warp = new MUnique.OpenMU.Persistence.BasicModel.WarpInfo { Id = Guid.NewGuid(), Gate = gate };
        player.GameContext.Configuration.WarpList.Add(warp);
        return warp;
    }
}
