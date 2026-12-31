// <copyright file="ChaosMixRatesPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System.Runtime.InteropServices;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Makes the chances configurable with which mixes of the chaos machine add luck, the skill or an item option.
/// </summary>
/// <remarks>
/// It only covers the chances which have no other setting. The luck of second and third level wings is
/// configured in the settings of their mixes.
/// </remarks>
[PlugIn]
[Display(Name = nameof(PlugInResources.ChaosMixRatesPlugIn_Name), Description = nameof(PlugInResources.ChaosMixRatesPlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("A8D0BDA8-8CC9-4EE9-818D-DA0C4EE90C2E")]
public class ChaosMixRatesPlugIn : IFeaturePlugIn, ISupportCustomConfiguration<ChaosMixRatesPlugInConfiguration>, ISupportDefaultCustomConfiguration, IDisabledByDefault
{
    /// <inheritdoc />
    public ChaosMixRatesPlugInConfiguration? Configuration { get; set; }

    /// <inheritdoc />
    public object CreateDefaultConfig() => new ChaosMixRatesPlugInConfiguration();

    /// <summary>
    /// Gets the configured rates.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    /// <returns>The configured rates, or <c>null</c>, if the plugin isn't active and the built-in rates apply.</returns>
    internal static ChaosMixRatesPlugInConfiguration? GetActiveRates(IGameContext gameContext)
        => gameContext.FeaturePlugIns.GetPlugIn<ChaosMixRatesPlugIn>()?.Configuration;

    /// <summary>
    /// Rolls a chance.
    /// </summary>
    /// <param name="percent">The chance in percent.</param>
    /// <returns><c>true</c>, if the roll was successful.</returns>
    internal static bool Roll(double percent) => Rand.NextDouble() * 100 < percent;

    /// <summary>
    /// Rolls the level of the item option.
    /// </summary>
    /// <param name="chances">The chances.</param>
    /// <returns>The level between 1 and 3, or 0 if the item doesn't get an option.</returns>
    internal static int RollOptionLevel(ChaosMixChances chances) => chances.GetOptionLevel(Rand.NextDouble() * 100);
}
