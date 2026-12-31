// <copyright file="NewPlayerExperiencePlugInConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System.ComponentModel.DataAnnotations;

/// <summary>
/// Configuration for the <see cref="NewPlayerExperiencePlugIn"/>.
/// </summary>
public class NewPlayerExperiencePlugInConfiguration
{
    /// <summary>
    /// Gets or sets the factor by which the experience of new players is multiplied. 1 means no bonus.
    /// </summary>
    /// <remarks>
    /// It's applied on top of the experience rate of the game server: 1.5 on a server with a rate of 0.8 results in 1.2.
    /// </remarks>
    [Range(1.0, 100.0)]
    [Display(Name = nameof(PlugInResources.NewPlayerExperiencePlugInConfiguration_ExperienceMultiplier_Name), Description = nameof(PlugInResources.NewPlayerExperiencePlugInConfiguration_ExperienceMultiplier_Description), ResourceType = typeof(PlugInResources))]
    public double ExperienceMultiplier { get; set; } = 1.0;

    /// <summary>
    /// Gets or sets the number of days after the registration of the account, in which its player counts as new.
    /// </summary>
    [Range(0, int.MaxValue)]
    [Display(Name = nameof(PlugInResources.NewPlayerExperiencePlugInConfiguration_DurationInDays_Name), Description = nameof(PlugInResources.NewPlayerExperiencePlugInConfiguration_DurationInDays_Description), ResourceType = typeof(PlugInResources))]
    public int DurationInDays { get; set; } = 30;

    /// <summary>
    /// Gets or sets the timestamp (UTC) from which on an account must have been registered to get the bonus,
    /// e.g. the release date of the server.
    /// </summary>
    [Display(Name = nameof(PlugInResources.NewPlayerExperiencePlugInConfiguration_RegisteredSinceUtc_Name), Description = nameof(PlugInResources.NewPlayerExperiencePlugInConfiguration_RegisteredSinceUtc_Description), ResourceType = typeof(PlugInResources))]
    public DateTime RegisteredSinceUtc { get; set; } = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
}
