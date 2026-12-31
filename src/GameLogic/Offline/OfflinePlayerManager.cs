// <copyright file="OfflinePlayerManager.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Offline;

using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.MuHelper;
using MUnique.OpenMU.GameLogic.Views.Login;

/// <summary>
/// Manages active <see cref="OfflinePlayer"/> sessions.
/// </summary>
public sealed class OfflinePlayerManager
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, OfflinePlayer> _activePlayers =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets a snapshot of all currently active offline players.
    /// </summary>
    public IReadOnlyCollection<OfflinePlayer> OfflinePlayers
        => this._activePlayers.Values.ToList();

    /// <summary>
    /// Starts an offline player session by replacing the real player with a copy.
    /// </summary>
    /// <param name="realPlayer">The real player who typed the command.</param>
    /// <param name="loginName">The pre-validated account login name.</param>
    /// <returns><c>true</c> if the offline session was started successfully.</returns>
    public async ValueTask<bool> StartAsync(Player realPlayer, string loginName)
    {
        var characterName = realPlayer.SelectedCharacter?.Name;

        if (string.IsNullOrEmpty(characterName))
        {
            return false;
        }

        var startCompletion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sentinel = new OfflinePlayer(realPlayer.GameContext)
        {
            StartCompletion = startCompletion.Task,
            IpAddress = (realPlayer as IHasIpAddress)?.IpAddress,
            PendingLoginName = loginName,
        };

        // Atomically claim the slot to prevent racing during initialization.
        if (!this._activePlayers.TryAdd(loginName, sentinel))
        {
            await sentinel.DisposeAsync().ConfigureAwait(false);
            return false;
        }

        try
        {
            if (!this.TryChargeInitialZenCost(realPlayer)
                || !this.TryTakeOverLoginServerRegistration(realPlayer, sentinel))
            {
                await this.RemoveAndDisposeAsync(loginName, sentinel).ConfigureAwait(false);
                return false;
            }

            await this.TransitionToOfflineAsync(realPlayer).ConfigureAwait(false);

            if (!await sentinel.InitializeAsync(loginName, characterName).ConfigureAwait(false))
            {
                await this.RemoveAndDisposeAsync(loginName, sentinel).ConfigureAwait(false);
                return false;
            }

            return true;
        }
        catch
        {
            await this.RemoveAndDisposeAsync(loginName, sentinel).ConfigureAwait(false);
            throw;
        }
        finally
        {
            sentinel.PendingLoginName = null;
            startCompletion.TrySetResult();
        }
    }

    /// <summary>
    /// Starts a session for an account which isn't played by anyone at the moment, e.g. for a bot which animates
    /// an existing account. Like a session of <see cref="StartAsync"/>, it's registered at the login server and
    /// ends when the owner of the account logs in.
    /// </summary>
    /// <param name="loginName">The account login name.</param>
    /// <param name="offlinePlayer">The offline player. It's disposed when the start fails.</param>
    /// <param name="initialize">Loads the account and starts the offline player. It's called after the account
    /// got registered, so that it loads the state which the previous session of the account saved.</param>
    /// <returns><c>true</c>, if the session was started; <c>false</c>, if the account is in use or the start failed.</returns>
    internal async ValueTask<bool> TryStartUnattendedAsync(string loginName, OfflinePlayer offlinePlayer, Func<ValueTask<bool>> initialize)
    {
        if (this._activePlayers.TryGetValue(loginName, out var previous)
            && previous.PlayerState.CurrentState == PlayerState.Finished)
        {
            // It was disconnected without the manager, e.g. by a game master.
            await this.StopAsync(loginName).ConfigureAwait(false);
        }

        var startCompletion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        offlinePlayer.StartCompletion = startCompletion.Task;
        if (!this._activePlayers.TryAdd(loginName, offlinePlayer))
        {
            await offlinePlayer.DisposeAsync().ConfigureAwait(false);
            return false;
        }

        try
        {
            if (offlinePlayer.GameContext is IGameServerContext gameServerContext)
            {
                if (!await gameServerContext.LoginServer.TryLoginAsync(loginName, gameServerContext.Id).ConfigureAwait(false))
                {
                    await this.RemoveAndDisposeAsync(loginName, offlinePlayer).ConfigureAwait(false);
                    return false;
                }

                offlinePlayer.SetLoginServerRegistration(loginName);
                offlinePlayer.PlayerDisconnected += this.LogOffFromLoginServerAsync;
            }

            if (!await initialize().ConfigureAwait(false))
            {
                await this.RemoveAndDisposeAsync(loginName, offlinePlayer).ConfigureAwait(false);
                return false;
            }

            return true;
        }
        catch
        {
            await this.RemoveAndDisposeAsync(loginName, offlinePlayer).ConfigureAwait(false);
            throw;
        }
        finally
        {
            startCompletion.TrySetResult();
        }
    }

    /// <summary>
    /// Stops and removes the offline session for the given account if one exists.
    /// When it returns after stopping a session, the progress is saved and the account is logged off from the login server.
    /// </summary>
    /// <param name="loginName">The account login name.</param>
    public async ValueTask StopAsync(string loginName)
    {
        if (!this._activePlayers.TryRemove(loginName, out var offlinePlayer))
        {
            // The session might have been started and stopped outside the manager (e.g. in tests).
            return;
        }

        await this.StopRemovedSessionAsync(loginName, offlinePlayer).ConfigureAwait(false);
    }

    /// <summary>
    /// Returns whether an offline player session is currently active for <paramref name="loginName"/>.
    /// </summary>
    /// <param name="loginName">The account login name.</param>
    public bool IsActive(string loginName) => this._activePlayers.ContainsKey(loginName);

    /// <summary>
    /// Tries to get the active offline player for the given account login name.
    /// </summary>
    /// <param name="loginName">The account login name.</param>
    /// <param name="player">The offline player, if found.</param>
    /// <returns><c>true</c> if an active session exists; otherwise <c>false</c>.</returns>
    public bool TryGetPlayer(string loginName, out OfflinePlayer? player)
        => this._activePlayers.TryGetValue(loginName, out player);

    /// <summary>
    /// Stops and removes the given offline session, if it's still the active one of the account.
    /// A newer session of the same account keeps running.
    /// </summary>
    /// <param name="loginName">The account login name.</param>
    /// <param name="offlinePlayer">The offline player of the session.</param>
    internal async ValueTask StopAsync(string loginName, OfflinePlayer offlinePlayer)
    {
        if (this._activePlayers.TryRemove(new KeyValuePair<string, OfflinePlayer>(loginName, offlinePlayer)))
        {
            await this.StopRemovedSessionAsync(loginName, offlinePlayer).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Adds an offline player session which was started outside of the manager.
    /// </summary>
    /// <param name="loginName">The account login name.</param>
    /// <param name="offlinePlayer">The offline player.</param>
    /// <returns><c>true</c> if the account had no active session yet.</returns>
    /// <remarks>
    /// For tests: a session which is started by <see cref="StartAsync"/> needs a player in the game,
    /// with its account and character loaded.
    /// </remarks>
    internal bool TryAdd(string loginName, OfflinePlayer offlinePlayer)
        => this._activePlayers.TryAdd(loginName, offlinePlayer);

    private async ValueTask StopRemovedSessionAsync(string loginName, OfflinePlayer offlinePlayer)
    {
        // A session which is stopped while it's still loading would continue to start afterwards, and then
        // play on unnoticed next to the player who logged in.
        await offlinePlayer.StartCompletion.ConfigureAwait(false);
        if (offlinePlayer.IsDisposed)
        {
            // The start failed and cleaned up already.
            return;
        }

        try
        {
            await offlinePlayer.StopAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            offlinePlayer.Logger.LogError(ex, "Error stopping offline player session for {0}.", loginName);
        }
        finally
        {
            await this.LogOffFromLoginServerAsync(offlinePlayer).ConfigureAwait(false);
            await offlinePlayer.GameContext.RemovePlayerAsync(offlinePlayer).ConfigureAwait(false);
            await offlinePlayer.DisposeAsync().ConfigureAwait(false);
        }
    }

    private async ValueTask TransitionToOfflineAsync(Player realPlayer)
    {
        // Send a close-game packet so the client exits cleanly without auto-reconnecting.
        // DisconnectAsync will then fire PlayerDisconnected, which triggers
        // RemovePlayerAsync (player list cleanup) and OnPlayerDisconnectedAsync (dispose).
        await realPlayer.InvokeViewPlugInAsync<ILogoutPlugIn>(p => p.LogoutAsync(LogoutType.CloseGame)).ConfigureAwait(false);

        await realPlayer.DisconnectAsync().ConfigureAwait(false);
        if (realPlayer.PlayerState.CurrentState != PlayerState.Finished)
        {
            // The connection got lost at the same time, so another flow disconnects the player and may not
            // have saved yet. The offline player must not load the account before the progress is saved.
            await realPlayer.SaveProgressAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Hands the registration at the login server over from the real player to its offline player. The account
    /// stays registered as long as the offline session runs, so that no other game server lets the account in
    /// and loads a second copy of the character, while the offline player is still playing and saving the first one.
    /// </summary>
    /// <param name="realPlayer">The real player.</param>
    /// <param name="offlinePlayer">The offline player.</param>
    /// <returns><c>false</c>, if the account isn't registered (anymore), so that the session must not start.</returns>
    private bool TryTakeOverLoginServerRegistration(Player realPlayer, OfflinePlayer offlinePlayer)
    {
        if (realPlayer.GameContext is not IGameServerContext || realPlayer.IsTemplatePlayer)
        {
            // Template accounts may be logged in several times at once, so they are never registered.
            return true;
        }

        if (realPlayer.ReleaseLoginServerRegistration() is not { } loginName)
        {
            realPlayer.Logger.LogWarning("The offline session of {Player} doesn't start, because its account isn't registered at the login server.", realPlayer);
            return false;
        }

        offlinePlayer.SetLoginServerRegistration(loginName);

        // Raised after the progress is saved, also when the session isn't ended by this manager, e.g. at a server shutdown.
        offlinePlayer.PlayerDisconnected += this.LogOffFromLoginServerAsync;
        return true;
    }

    /// <summary>
    /// Calculates and deducts the initial Zen cost for starting an offline player session.
    /// The cost is based on the first MuHelper cost stage multiplied by the player's total level.
    /// </summary>
    /// <param name="player">The player to charge.</param>
    /// <returns><c>true</c> if the cost was successfully charged or no cost applies; otherwise <c>false</c>.</returns>
    private bool TryChargeInitialZenCost(Player player)
    {
        var initialCost = this.CalculateInitialZenCost(player);

        return initialCost <= 0 || player.TryRemoveMoney(initialCost);
    }

    /// <summary>
    /// Calculates the initial Zen cost for the given player based on the MuHelper configuration
    /// and the player's combined normal and master level.
    /// </summary>
    /// <param name="player">The player for whom to calculate the cost.</param>
    /// <returns>The Zen amount to charge; 0 if no cost applies.</returns>
    private int CalculateInitialZenCost(Player player)
    {
        var config = player.GameContext.FeaturePlugIns.GetPlugIn<MuHelperFeaturePlugIn>()?.Configuration
                     ?? new MuHelperConfiguration();

        var costPerStage = config.CostPerStage.FirstOrDefault();
        if (costPerStage <= 0)
        {
            return 0;
        }

        var totalLevel = player.Level + (int)(player.Attributes?[Stats.MasterLevel] ?? 0);

        return costPerStage * totalLevel;
    }

    /// <summary>
    /// Logs the account of the offline player off from the login server, if it's still registered.
    /// Failures are logged and swallowed, because they must not break the end of the session.
    /// </summary>
    /// <param name="player">The offline player.</param>
    private async ValueTask LogOffFromLoginServerAsync(Player player)
    {
        if (player.GameContext is not IGameServerContext gsCtx
            || player.ReleaseLoginServerRegistration() is not { } loginName)
        {
            return;
        }

        try
        {
            await gsCtx.LoginServer.LogOffAsync(loginName, gsCtx.Id).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            player.Logger.LogWarning(ex, "Could not log off from login server at the end of the offline session.");
        }
    }

    /// <summary>
    /// Removes the sentinel entry from the active players dictionary and disposes the ghost.
    /// Used when startup fails before the ghost is fully initialized. The ghost is already part of the
    /// game context when the failure happened after <see cref="Player.SetSelectedCharacterAsync"/> was
    /// reached, and it is never disconnected on this path - the disposal takes it out of the player
    /// list (see <see cref="Player.DisposeAsyncCore"/>).
    /// </summary>
    /// <param name="loginName">The account login name.</param>
    /// <param name="sentinel">The ghost player to dispose.</param>
    private async ValueTask RemoveAndDisposeAsync(string loginName, OfflinePlayer sentinel)
    {
        this._activePlayers.TryRemove(new KeyValuePair<string, OfflinePlayer>(loginName, sentinel));
        await sentinel.DisposeAsync().ConfigureAwait(false);
        await this.LogOffFromLoginServerAsync(sentinel).ConfigureAwait(false);
    }
}