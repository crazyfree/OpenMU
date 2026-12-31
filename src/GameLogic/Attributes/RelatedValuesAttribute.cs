// <copyright file="RelatedValuesAttribute.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Attributes;

using MUnique.OpenMU.AttributeSystem;

/// <summary>
/// The value of a power-up which depends on other attributes, e.g. on the energy of the caster.
/// It owns its <see cref="AttributeRelationshipElement"/>s, which follow these attributes until this instance is disposed.
/// </summary>
internal sealed class RelatedValuesAttribute : ComposableAttribute
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RelatedValuesAttribute"/> class.
    /// </summary>
    /// <param name="definition">The definition.</param>
    /// <param name="aggregateType">The aggregate type.</param>
    /// <param name="maximumValue">The maximum value.</param>
    public RelatedValuesAttribute(AttributeDefinition definition, AggregateType aggregateType, float? maximumValue)
        : base(definition, aggregateType, maximumValue)
    {
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            this.Elements.OfType<AttributeRelationshipElement>().ForEach(element => element.Dispose());
        }
    }
}
