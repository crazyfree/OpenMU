// <copyright file="ExitGateExtensionsTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.Pathfinding;

/// <summary>
/// Tests the placement-specific landing-point contract of exit gates.
/// </summary>
[TestFixture]
public class ExitGateExtensionsTest
{
    /// <summary>
    /// The possible points must preserve the existing random-placement bounds without defining how other
    /// consumers interpret the gate rectangle.
    /// </summary>
    [Test]
    public void PossibleLandingPointsMatchRandomPlacementBounds()
    {
        var gate = CreateGate(10, 20, 12, 22);
        var expected = new[]
        {
            new Point(10, 20),
            new Point(10, 21),
            new Point(11, 20),
            new Point(11, 21),
        };

        Assert.That(gate.GetPossibleLandingPoints(), Is.EquivalentTo(expected));
    }

    /// <summary>
    /// Equal bounds describe one landing coordinate, including at the edge of the byte coordinate range.
    /// </summary>
    [Test]
    public void PossibleLandingPointsSupportSinglePointGateAtMapEdge()
    {
        var gate = CreateGate(byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue);

        Assert.That(gate.GetPossibleLandingPoints(), Is.EqualTo(new[] { new Point(byte.MaxValue, byte.MaxValue) }));
        Assert.That(gate.GetRandomPoint(), Is.EqualTo(new Point(byte.MaxValue, byte.MaxValue)));
    }

    /// <summary>
    /// Invalid reversed bounds must not be silently normalized into a different landing area.
    /// </summary>
    [Test]
    public void PossibleLandingPointsRejectReversedBounds()
    {
        var gate = CreateGate(12, 22, 10, 20);

        Assert.That(() => gate.GetPossibleLandingPoints().ToList(), Throws.TypeOf<ArgumentOutOfRangeException>());
    }

    /// <summary>
    /// Random gate placement and possible-point enumeration must use the same coordinate domain.
    /// </summary>
    [Test]
    public void RandomPointAlwaysBelongsToPossibleLandingPoints()
    {
        var gate = CreateGate(10, 20, 13, 23);
        var possiblePoints = gate.GetPossibleLandingPoints().ToHashSet();

        Assert.That(Enumerable.Range(0, 100).Select(_ => gate.GetRandomPoint()), Is.All.Matches<Point>(possiblePoints.Contains));
    }

    /// <summary>
    /// A random walkable point never lands on an obstacle inside of the gate area, like the fountain
    /// in the safezone of Lorencia, but can land on every walkable point.
    /// </summary>
    [Test]
    public void RandomWalkablePointSkipsBlockedPoints()
    {
        var gate = CreateGate(10, 20, 14, 24);
        var blocked = new[] { new Point(11, 21), new Point(12, 21), new Point(11, 22), new Point(12, 22) };
        var terrain = CreateTerrain(blocked);
        var walkablePoints = gate.GetPossibleLandingPoints().Except(blocked).ToHashSet();

        var results = Enumerable.Range(0, 1000).Select(_ => gate.GetRandomWalkablePoint(terrain)).ToList();

        Assert.That(results, Is.All.Matches<Point>(walkablePoints.Contains));
        Assert.That(results.ToHashSet(), Is.EquivalentTo(walkablePoints));
    }

    /// <summary>
    /// A gate without any walkable landing point, e.g. the single point of a teleport onto an obstacle,
    /// still gives its point, as before.
    /// </summary>
    [Test]
    public void RandomWalkablePointFallsBackWhenNothingIsWalkable()
    {
        var gate = CreateGate(30, 40, 30, 40);
        var terrain = CreateTerrain([new Point(30, 40)]);

        Assert.That(gate.GetRandomWalkablePoint(terrain), Is.EqualTo(new Point(30, 40)));
    }

    /// <summary>
    /// Without a known terrain, any landing point of the gate is selected, as before.
    /// </summary>
    [Test]
    public void RandomWalkablePointWithoutTerrainUsesAllLandingPoints()
    {
        var gate = CreateGate(10, 20, 13, 23);
        var possiblePoints = gate.GetPossibleLandingPoints().ToHashSet();

        Assert.That(Enumerable.Range(0, 100).Select(_ => gate.GetRandomWalkablePoint(null)), Is.All.Matches<Point>(possiblePoints.Contains));
    }

    /// <summary>
    /// Creates a terrain on which everything is walkable, except the specified points.
    /// </summary>
    private static GameMapTerrain CreateTerrain(IEnumerable<Point> blockedPoints)
    {
        // The data of an *.att file: a header of 3 bytes, then one attribute byte per coordinate (index = y * 256 + x).
        var data = new byte[3 + (256 * 256)];
        foreach (var point in blockedPoints)
        {
            data[3 + (point.Y * 256) + point.X] = (byte)DataModel.Configuration.TerrainAttributeType.Blocked;
        }

        return new GameMapTerrain(data);
    }

    private static DataModel.Configuration.ExitGate CreateGate(byte x1, byte y1, byte x2, byte y2)
    {
        return new MUnique.OpenMU.Persistence.BasicModel.ExitGate
        {
            X1 = x1,
            Y1 = y1,
            X2 = x2,
            Y2 = y2,
        };
    }
}
