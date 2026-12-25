// <copyright file="LifeJewelConsumeHandlerPlugInConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions.ItemConsumeActions;

using System.ComponentModel.DataAnnotations;

/// <summary>
/// The configuration for the <see cref="LifeJewelConsumeHandlerPlugIn"/>.
/// </summary>
public class LifeJewelConsumeHandlerPlugInConfiguration
{
    /// <summary>
    /// The default success rate percentage, until the server owner configures another one.
    /// </summary>
    internal const byte DefaultSuccessRatePercentage = 30;

    /// <summary>
    /// Gets or sets the success rate percentage of adding or increasing the option.
    /// </summary>
    [Range(0, 100)]
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.LifeJewelConsumeHandlerPlugInConfiguration_SuccessRatePercentage_Name), Description = nameof(PlugInResources.LifeJewelConsumeHandlerPlugInConfiguration_SuccessRatePercentage_Description))]
    public byte SuccessRatePercentage { get; set; } = DefaultSuccessRatePercentage;

    /// <summary>
    /// Gets or sets what happens with an existing option when increasing it fails.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.LifeJewelConsumeHandlerPlugInConfiguration_FailResult_Name), Description = nameof(PlugInResources.LifeJewelConsumeHandlerPlugInConfiguration_FailResult_Description))]
    public ItemUpgradeConsumeHandlerPlugIn.ItemFailResult FailResult { get; set; } = ItemUpgradeConsumeHandlerPlugIn.ItemFailResult.RemoveOption;
}
