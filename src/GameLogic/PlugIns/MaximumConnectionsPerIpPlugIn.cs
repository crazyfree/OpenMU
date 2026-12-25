// <copyright file="MaximumConnectionsPerIpPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.PlugIns;
using Nito.AsyncEx;

/// <summary>
/// A plugin that limits the number of simultaneous active player sessions connected from the same IP address.
/// </summary>
[PlugIn]
[Display(Name = nameof(MUnique.OpenMU.GameLogic.Properties.PlugInResources.MaximumConnectionsPerIpPlugIn_Name), Description = nameof(MUnique.OpenMU.GameLogic.Properties.PlugInResources.MaximumConnectionsPerIpPlugIn_Description), ResourceType = typeof(MUnique.OpenMU.GameLogic.Properties.PlugInResources))]
[Guid("2C779F5E-379E-4CE0-BFCC-CA6455D757B3")]
public class MaximumConnectionsPerIpPlugIn : IPlayerStateChangingPlugIn, ISupportCustomConfiguration<MaximumConnectionsPerIpPlugInConfiguration>, ISupportDefaultCustomConfiguration, IDisabledByDefault
{
    /// <summary>
    /// The logins are checked one after another, so that logins at the same time can't exceed the limits together.
    /// </summary>
    private readonly AsyncLock _checkLock = new();

    /// <summary>
    /// The game contexts on which somebody logged in. All game servers of the process share this plugin instance.
    /// A session can't exist on a game server without a login, so all relevant ones are known.
    /// </summary>
    private readonly ConditionalWeakTable<IGameContext, object> _gameContexts = new();

    /// <summary>
    /// The players whose last login was admitted. They count already before their state changed.
    /// </summary>
    private readonly ConditionalWeakTable<Player, object> _admittedPlayers = new();

    /// <inheritdoc />
    public MaximumConnectionsPerIpPlugInConfiguration? Configuration { get; set; }

    /// <inheritdoc />
    public async ValueTask PlayerStateChangingAsync(Player player, StateMachine.StateChangeEventArgs eventArgs)
    {
        // An offline player continues a session which counted already, and a logged in player just returns to the character selection.
        if (eventArgs.NextState != PlayerState.Authenticated
            || player is OfflinePlayer
            || player.PlayerState.CurrentState.IsLoggedIn())
        {
            return;
        }

        var ipAddress = (player as IHasIpAddress)?.IpAddress;
        if (string.IsNullOrEmpty(ipAddress))
        {
            return;
        }

        var config = this.Configuration ?? CreateDefaultConfiguration();
        using var checkLock = await this._checkLock.LockAsync().ConfigureAwait(false);
        this._admittedPlayers.Remove(player);
        this._gameContexts.TryAdd(player.GameContext, player.GameContext);

        if (await this.CountOnlinePlayersAsync(player, ipAddress).ConfigureAwait(false) >= config.MaximumConnectionsPerIp)
        {
            Refuse(player, eventArgs, ipAddress, "connection", config.MaximumConnectionsPerIp);
            return;
        }

        if (config.MaximumAccountsPerIp > 0
            && await this.CountOtherAccountsAsync(player, ipAddress).ConfigureAwait(false) >= config.MaximumAccountsPerIp)
        {
            Refuse(player, eventArgs, ipAddress, "account", config.MaximumAccountsPerIp);
            return;
        }

        this._admittedPlayers.Add(player, player);
    }

    /// <inheritdoc />
    public object CreateDefaultConfig()
    {
        return CreateDefaultConfiguration();
    }

    private static void Refuse(Player player, StateMachine.StateChangeEventArgs eventArgs, string ipAddress, string limitName, int limit)
    {
        player.Logger.LogWarning(
            "Login request for IP '{IpAddress}' was cancelled. It exceeded the maximum {LimitName} limit of {Limit}.",
            ipAddress,
            limitName,
            limit);
        player.LoginResultOverride = Views.Login.LoginResult.ServerIsFull;
        eventArgs.Cancel = true;
    }

    private static MaximumConnectionsPerIpPlugInConfiguration CreateDefaultConfiguration()
    {
        return new MaximumConnectionsPerIpPlugInConfiguration();
    }

    /// <summary>
    /// Counts the other online players of the IP address on the game server of the player, without offline sessions.
    /// </summary>
    private async ValueTask<int> CountOnlinePlayersAsync(Player player, string ipAddress)
    {
        var players = await player.GameContext.GetPlayersAsync().ConfigureAwait(false);
        return players.Count(p => p != player && p is not OfflinePlayer && this.IsActiveOnIpAddress(p, ipAddress));
    }

    /// <summary>
    /// Counts the accounts of the IP address on all game servers, online or in an offline session.
    /// The account which logs in doesn't count, because the player takes over the place of its offline session.
    /// </summary>
    private async ValueTask<int> CountOtherAccountsAsync(Player player, string ipAddress)
    {
        // An account counts once, also while its offline session takes over from the online player.
        var accounts = new HashSet<object>();
        foreach (var (gameContext, _) in this._gameContexts)
        {
            // The offline sessions which are still starting aren't in the player list yet.
            var players = (await gameContext.GetPlayersAsync().ConfigureAwait(false))
                .Concat(gameContext.OfflinePlayerManager.OfflinePlayers);
            foreach (var other in players)
            {
                if (other == player || !this.IsActiveOnIpAddress(other, ipAddress))
                {
                    continue;
                }

                var loginName = other.Account?.LoginName ?? other.PendingLoginName;
                if (loginName is null || loginName != player.PendingLoginName)
                {
                    accounts.Add((object?)loginName ?? other);
                }
            }
        }

        return accounts.Count;
    }

    private bool IsActiveOnIpAddress(Player player, string ipAddress)
    {
        if ((player as IHasIpAddress)?.IpAddress != ipAddress)
        {
            return false;
        }

        return player.PlayerState.CurrentState.IsLoggedIn()
            || (player.PendingLoginName is not null
                && (player is OfflinePlayer || this._admittedPlayers.TryGetValue(player, out _)));
    }
}
