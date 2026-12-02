// <copyright file="InitialMoneyPlugInConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.CharacterCreated;

/// <summary>
/// The configuration of the <see cref="InitialMoneyPlugIn"/>.
/// </summary>
public class InitialMoneyPlugInConfiguration
{
    /// <summary>
    /// Gets or sets the Zen which a newly created character gets in its inventory.
    /// </summary>
    [Display(Name = "Zen", Description = "The Zen which a newly created character gets in its inventory.")]
    public int Money { get; set; } = 100_000;
}
