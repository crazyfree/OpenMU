// <copyright file="PoisonDamageLimitPlugInConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System.ComponentModel.DataAnnotations;

/// <summary>
/// Configuration for the <see cref="PoisonDamageLimitPlugIn"/>.
/// </summary>
public class PoisonDamageLimitPlugInConfiguration
{
    /// <summary>
    /// Gets or sets the maximum damage which poison deals to a monster each time it hurts it.
    /// </summary>
    /// <remarks>
    /// With the usual 3 % of the current health per tick, a limit of 600 only affects monsters with more than 20000 health.
    /// </remarks>
    [Range(1, int.MaxValue)]
    [Display(Name = nameof(PlugInResources.PoisonDamageLimitPlugInConfiguration_MaximumDamagePerTick_Name), Description = nameof(PlugInResources.PoisonDamageLimitPlugInConfiguration_MaximumDamagePerTick_Description), ResourceType = typeof(PlugInResources))]
    public int MaximumDamagePerTick { get; set; } = 600;
}
