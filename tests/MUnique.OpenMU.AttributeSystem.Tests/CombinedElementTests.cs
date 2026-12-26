// <copyright file="CombinedElementTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.AttributeSystem.Tests;

/// <summary>
/// Tests for the <see cref="CombinedElement"/>.
/// </summary>
[TestFixture]
public class CombinedElementTests
{
    /// <summary>
    /// Tests that the value follows both elements.
    /// </summary>
    [Test]
    public void ValueFollowsBothElements()
    {
        var first = new SimpleElement(1, AggregateType.AddRaw);
        var second = new SimpleElement(2, AggregateType.AddRaw);
        using var combined = new CombinedElement(first, second);
        var changes = 0;
        combined.ValueChanged += (_, _) => changes++;

        first.Value = 10;
        second.Value = 20;

        Assert.That(combined.Value, Is.EqualTo(30));
        Assert.That(changes, Is.EqualTo(2));
    }

    /// <summary>
    /// Tests that a disposed instance doesn't listen to its elements anymore.
    /// </summary>
    [Test]
    public void DisposeDetachesFromElements()
    {
        var first = new SimpleElement(1, AggregateType.AddRaw);
        var second = new SimpleElement(2, AggregateType.AddRaw);
        var combined = new CombinedElement(first, second);
        var changes = 0;
        combined.ValueChanged += (_, _) => changes++;

        combined.Dispose();
        first.Value = 10;
        second.Value = 20;

        Assert.That(changes, Is.Zero);
    }

    /// <summary>
    /// Tests that the combined elements are disposed as well, so that they release what they follow.
    /// </summary>
    [Test]
    public void DisposeDisposesElements()
    {
        var input = new SimpleElement(1, AggregateType.AddRaw);
        var relationship = new AttributeRelationshipElement([input], new ConstantElement(2), InputOperator.Multiply);
        var combined = new CombinedElement(relationship, new ConstantElement(1));
        var changes = 0;
        relationship.ValueChanged += (_, _) => changes++;

        combined.Dispose();
        input.Value = 10;

        Assert.That(changes, Is.Zero);
    }
}
