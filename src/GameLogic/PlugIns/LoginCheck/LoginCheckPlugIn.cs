// <copyright file="LoginCheckPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.LoginCheck;

using System.Net;
using System.Runtime.InteropServices;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Logs for every login the device, and whether it seems to come from a VPN or an emulator. It never refuses a login.
/// </summary>
[PlugIn]
[Display(Name = nameof(PlugInResources.LoginCheckPlugIn_Name), Description = nameof(PlugInResources.LoginCheckPlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("87225DDF-A087-47E3-9466-B1E4E11F50BB")]
public class LoginCheckPlugIn : IPlayerStateChangedPlugIn, ISupportCustomConfiguration<LoginCheckPlugInConfiguration>, ISupportDefaultCustomConfiguration, IDisabledByDefault
{
    private readonly IpRangeListSource _vpnList;

    private readonly IpRangeListSource _dataCenterList;

    /// <summary>
    /// Initializes a new instance of the <see cref="LoginCheckPlugIn"/> class.
    /// </summary>
    public LoginCheckPlugIn()
        : this(new IpRangeListSource(), new IpRangeListSource())
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="LoginCheckPlugIn"/> class.
    /// </summary>
    /// <param name="vpnList">The source of the networks of VPN providers.</param>
    /// <param name="dataCenterList">The source of the networks of data centers.</param>
    internal LoginCheckPlugIn(IpRangeListSource vpnList, IpRangeListSource dataCenterList)
    {
        this._vpnList = vpnList;
        this._dataCenterList = dataCenterList;
    }

    /// <inheritdoc />
    public LoginCheckPlugInConfiguration? Configuration { get; set; }

    /// <summary>
    /// Gets the task of the last started check.
    /// </summary>
    internal Task LastCheck { get; private set; } = Task.CompletedTask;

    /// <inheritdoc />
    public object CreateDefaultConfig() => new LoginCheckPlugInConfiguration();

    /// <inheritdoc />
    public ValueTask PlayerStateChangedAsync(Player player, State previousState, State currentState)
    {
        // A player which returns to the character selection comes from another state.
        if (previousState == PlayerState.LoginScreen
            && currentState == PlayerState.Authenticated
            && player.PendingLoginName is { } loginName
            && (player as IHasIpAddress)?.IpAddress is { } ipAddress)
        {
            // Not awaited, so that the login doesn't wait for the download of the lists.
            this.LastCheck = this.CheckAsync(player.Logger, loginName, ipAddress, (player as IHasClientSerial)?.ClientSerial);
        }

        return ValueTask.CompletedTask;
    }

    private async Task CheckAsync(ILogger logger, string loginName, string ipAddress, string? clientSerial)
    {
        try
        {
            var network = await this.GetNetworkAsync(logger, ipAddress).ConfigureAwait(false);
            var report = ClientReport.TryParse(clientSerial);
            logger.LogInformation(
                "Login check: account [{LoginName}], IP {IpAddress}, network: {Network}, app: {App}, device: {DeviceId}, emulator: {Emulator}, VPN on device: {Vpn}, mobile data: {MobileData}.",
                loginName,
                ipAddress,
                network,
                report?.Platform ?? "PC or old mobile version",
                report?.DeviceId ?? "unknown",
                report?.Emulator ?? "unknown",
                report?.Vpn ?? "unknown",
                report?.MobileData ?? "unknown");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "The login check failed for [{LoginName}].", loginName);
        }
    }

    private async ValueTask<string> GetNetworkAsync(ILogger logger, string ipAddress)
    {
        var configuration = this.Configuration ?? new LoginCheckPlugInConfiguration();
        var address = IPAddress.Parse(ipAddress);
        var vpnRanges = await this._vpnList.GetAsync(configuration.VpnListUrl, logger).ConfigureAwait(false);
        if (vpnRanges?.Contains(address) is true)
        {
            return "VPN";
        }

        var dataCenterRanges = await this._dataCenterList.GetAsync(configuration.DataCenterListUrl, logger).ConfigureAwait(false);
        if (dataCenterRanges?.Contains(address) is true)
        {
            return "data center";
        }

        return vpnRanges is null || dataCenterRanges is null ? "unknown" : "normal";
    }
}
