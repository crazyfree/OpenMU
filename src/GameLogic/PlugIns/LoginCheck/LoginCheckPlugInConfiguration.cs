// <copyright file="LoginCheckPlugInConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.LoginCheck;

/// <summary>
/// Configuration for the <see cref="LoginCheckPlugIn"/>.
/// </summary>
public class LoginCheckPlugInConfiguration
{
    /// <summary>
    /// Gets or sets the address of the list with the networks of VPN providers.
    /// </summary>
    [Display(Name = nameof(PlugInResources.LoginCheckPlugInConfiguration_VpnListUrl_Name), Description = nameof(PlugInResources.LoginCheckPlugInConfiguration_VpnListUrl_Description), ResourceType = typeof(PlugInResources), Order = 1)]
    public string VpnListUrl { get; set; } = "https://raw.githubusercontent.com/X4BNet/lists_vpn/main/output/vpn/ipv4.txt";

    /// <summary>
    /// Gets or sets the address of the list with the networks of data centers.
    /// </summary>
    [Display(Name = nameof(PlugInResources.LoginCheckPlugInConfiguration_DataCenterListUrl_Name), Description = nameof(PlugInResources.LoginCheckPlugInConfiguration_DataCenterListUrl_Description), ResourceType = typeof(PlugInResources), Order = 2)]
    public string DataCenterListUrl { get; set; } = "https://raw.githubusercontent.com/X4BNet/lists_vpn/main/output/datacenter/ipv4.txt";
}
