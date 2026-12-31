// <copyright file="BotMapRegions.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Bots;

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Pathfinding;

/// <summary>
/// Divides a map into the regions which are connected by walking. Some maps consist of several closed-off
/// parts with a warp entry each: whoever enters the Kanturu Ruins through the third entry can't walk to
/// the monsters of the first two. A bot has to know that before it chooses an entry or a hunting ground.
/// </summary>
/// <remarks>
/// The regions are cached per map definition, because the terrain is static configuration.
/// </remarks>
internal sealed class BotMapRegions
{
    /// <summary>
    /// The region of coordinates which aren't walkable.
    /// </summary>
    internal const int NoRegion = 0;

    private const int MapSize = 256;

    /// <summary>
    /// The distance to a spawn area without any walkable coordinate, in which its monsters are expected.
    /// </summary>
    private const int BlockedAreaMargin = 6;

    private static readonly ConditionalWeakTable<GameMapDefinition, BotMapRegions> Cache = new();

    private readonly int[] _regions = new int[MapSize * MapSize];

    private readonly ConcurrentDictionary<MonsterSpawnArea, IReadOnlySet<int>> _regionsOfAreas = new(ReferenceEqualityComparer.Instance);

    private BotMapRegions(GameMapTerrain terrain)
    {
        var pending = new Queue<int>();
        var lastRegion = NoRegion;
        for (var start = 0; start < this._regions.Length; start++)
        {
            if (this._regions[start] != NoRegion || !terrain.WalkMap[start % MapSize, start / MapSize])
            {
                continue;
            }

            lastRegion++;
            this._regions[start] = lastRegion;
            pending.Enqueue(start);
            while (pending.TryDequeue(out var current))
            {
                this.AddNeighbors(terrain.WalkMap, current, lastRegion, pending);
            }
        }
    }

    /// <summary>
    /// Gets the regions of the map.
    /// </summary>
    /// <param name="map">The map definition.</param>
    /// <returns>The regions of the map.</returns>
    public static BotMapRegions Get(GameMapDefinition map) => Cache.GetValue(map, m => new BotMapRegions(new GameMapTerrain(m)));

    /// <summary>
    /// Gets the region of a coordinate.
    /// </summary>
    /// <param name="point">The coordinate.</param>
    /// <returns>The region, or <see cref="NoRegion"/> if the coordinate isn't walkable.</returns>
    public int GetRegion(Point point) => this._regions[(point.Y * MapSize) + point.X];

    /// <summary>
    /// Gets the regions in which a player may land who enters the map through the gate.
    /// </summary>
    /// <param name="gate">The gate.</param>
    /// <returns>The regions of the walkable landing points.</returns>
    public IReadOnlySet<int> GetRegions(ExitGate gate)
        => gate.GetPossibleLandingPoints().Select(this.GetRegion).Where(region => region != NoRegion).ToHashSet();

    /// <summary>
    /// Determines whether the monsters of the spawn area can be reached by walking.
    /// </summary>
    /// <param name="area">The spawn area.</param>
    /// <param name="startRegions">The regions from which one of them has to be reachable. If it's empty, the
    /// start is unknown and every area counts as reachable.</param>
    /// <returns><c>true</c>, if the area can be reached.</returns>
    public bool CanReach(MonsterSpawnArea area, IReadOnlySet<int> startRegions)
        => startRegions.Count == 0 || this._regionsOfAreas.GetOrAdd(area, this.FindRegions).Overlaps(startRegions);

    private IReadOnlySet<int> FindRegions(MonsterSpawnArea area)
    {
        var regions = this.FindRegions(area, 0);
        return regions.Count > 0 ? regions : this.FindRegions(area, BlockedAreaMargin);
    }

    private HashSet<int> FindRegions(MonsterSpawnArea area, int margin)
    {
        var result = new HashSet<int>();
        var maxX = Math.Min(MapSize - 1, Math.Max(area.X1, area.X2) + margin);
        var maxY = Math.Min(MapSize - 1, Math.Max(area.Y1, area.Y2) + margin);
        for (var x = Math.Max(0, Math.Min(area.X1, area.X2) - margin); x <= maxX; x++)
        {
            for (var y = Math.Max(0, Math.Min(area.Y1, area.Y2) - margin); y <= maxY; y++)
            {
                if (this._regions[(y * MapSize) + x] is var region and not NoRegion)
                {
                    result.Add(region);
                }
            }
        }

        return result;
    }

    private void AddNeighbors(bool[,] walkMap, int index, int region, Queue<int> pending)
    {
        var centerX = index % MapSize;
        var centerY = index / MapSize;
        for (var x = Math.Max(0, centerX - 1); x <= Math.Min(MapSize - 1, centerX + 1); x++)
        {
            for (var y = Math.Max(0, centerY - 1); y <= Math.Min(MapSize - 1, centerY + 1); y++)
            {
                var neighbor = (y * MapSize) + x;
                if (walkMap[x, y] && this._regions[neighbor] == NoRegion)
                {
                    this._regions[neighbor] = region;
                    pending.Enqueue(neighbor);
                }
            }
        }
    }
}
