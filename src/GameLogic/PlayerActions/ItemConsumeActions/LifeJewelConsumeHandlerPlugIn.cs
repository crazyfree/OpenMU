// -----------------------------------------------------------------------
// <copyright file="LifeJewelConsumeHandlerPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>
// -----------------------------------------------------------------------

namespace MUnique.OpenMU.GameLogic.PlayerActions.ItemConsumeActions;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Consume handler for the Jewel of Life which adds and increases the item option of <see cref="ItemOptionTypes.Option"/>.
/// </summary>
[Guid("8AC6592D-D51C-47C9-B491-4778C615691D")]
[PlugIn]
[Display(Name = nameof(PlugInResources.LifeJewelConsumeHandlerPlugIn_Name), Description = nameof(PlugInResources.LifeJewelConsumeHandlerPlugIn_Description), ResourceType = typeof(PlugInResources))]
public class LifeJewelConsumeHandlerPlugIn : ItemUpgradeConsumeHandlerPlugIn, ISupportCustomConfiguration<LifeJewelConsumeHandlerPlugInConfiguration>, ISupportDefaultCustomConfiguration
{
    /// <summary>
    /// Initializes a new instance of the <see cref="LifeJewelConsumeHandlerPlugIn" /> class.
    /// </summary>
    public LifeJewelConsumeHandlerPlugIn()
        : base(new ItemUpgradeConfiguration(ItemOptionTypes.Option, true, true, LifeJewelConsumeHandlerPlugInConfiguration.DefaultSuccessRatePercentage / 100.0, ItemFailResult.RemoveOption))
    {
    }

    /// <inheritdoc />
    public override ItemIdentifier Key => ItemConstants.JewelOfLife;

    /// <inheritdoc />
    public LifeJewelConsumeHandlerPlugInConfiguration? Configuration { get; set; }

    /// <inheritdoc />
    protected override double SuccessChance => this.Configuration is { } configuration ? configuration.SuccessRatePercentage / 100.0 : base.SuccessChance;

    /// <inheritdoc />
    protected override ItemFailResult FailResult => this.Configuration?.FailResult ?? base.FailResult;

    /// <inheritdoc />
    public object CreateDefaultConfig() => new LifeJewelConsumeHandlerPlugInConfiguration();
}