// <copyright file="MaximumConnectionsPerIpPlugInConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System.ComponentModel.DataAnnotations;

/// <summary>
/// Configuration for the <see cref="MaximumConnectionsPerIpPlugIn"/>.
/// </summary>
public class MaximumConnectionsPerIpPlugInConfiguration
{
    /// <summary>
    /// Gets or sets the maximum number of concurrent connections per IP address.
    /// </summary>
    [System.ComponentModel.DataAnnotations.Display(Name = nameof(MUnique.OpenMU.GameLogic.Properties.PlugInResources.MaximumConnectionsPerIpPlugInConfiguration_MaximumConnectionsPerIp_Caption), ResourceType = typeof(MUnique.OpenMU.GameLogic.Properties.PlugInResources))]
    public int MaximumConnectionsPerIp { get; set; } = 3;

    /// <summary>
    /// Gets or sets the maximum number of accounts per IP address, which are online or in an offline session
    /// on all game servers of this process together. 0 means that there is no such limit.
    /// </summary>
    [Range(0, int.MaxValue)]
    [Display(Name = nameof(PlugInResources.MaximumConnectionsPerIpPlugInConfiguration_MaximumAccountsPerIp_Caption), Description = nameof(PlugInResources.MaximumConnectionsPerIpPlugInConfiguration_MaximumAccountsPerIp_Description), ResourceType = typeof(PlugInResources))]
    public int MaximumAccountsPerIp { get; set; } = 5;
}
