// <copyright file="LoggedInAccountService.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Shared.Services;

using Microsoft.Extensions.Caching.Memory;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence.AdminAuth;
using MUnique.OpenMU.Web.AdminPanel.Operations;

/// <summary>
/// Services for the <see cref="LoggedInAccount"/> page.
/// </summary>
public class LoggedInAccountService : IDataService<LoggedInAccount>, ISupportDataChangedNotification
{
    private const string LookupCacheKey = "LoggedInAccountService.PlayerLookup";

    private static readonly TimeSpan LookupCacheLifetime = TimeSpan.FromSeconds(5);

    private readonly AdminOperationExecutor _executor;

    private readonly ILoginServer _loginServer;
    private readonly IServerProvider _serverProvider;
    private readonly IMemoryCache _cache;

    /// <summary>
    /// Initializes a new instance of the <see cref="LoggedInAccountService"/> class.
    /// </summary>
    /// <param name="loginServer">The login server.</param>
    /// <param name="serverProvider">The server provider.</param>
    /// <param name="executor">The shared audit executor.</param>
    /// <param name="cache">The memory cache.</param>
    public LoggedInAccountService(ILoginServer loginServer, IServerProvider serverProvider, IMemoryCache cache, AdminOperationExecutor executor)
    {
        this._loginServer = loginServer;
        this._serverProvider = serverProvider;
        this._cache = cache;
        this._executor = executor;
    }

    /// <summary>
    /// Event raised when the data has changed.
    /// </summary>
    public event EventHandler? DataChanged;

    /// <summary>
    /// Disconnects the account through its game server, or releases its stale login
    /// when no game server has the account online.
    /// </summary>
    /// <param name="account">The account.</param>
    /// <returns>What happened to the account.</returns>
    /// <remarks>
    /// The login is only released directly when the game server doesn't have the account,
    /// because a disconnect releases it by itself after saving the session. Releasing it earlier
    /// would allow a new login while the old session is still being saved.
    /// A game server in another process (distributed deployment) always accepts the request,
    /// because its result isn't known, so the stale login fallback only applies to in-process
    /// game servers and to game servers which aren't available anymore.
    /// </remarks>
    public async ValueTask<AccountDisconnectResult> SetAccountOfflineAsync(LoggedInAccount account)
    {
        var result = await this._executor.ExecuteAsync(
            AdminRoles.Operator,
            "players_set_offline",
            new { account.LoginName, account.Server },
            async _ =>
            {
                // Connect and chat servers can have the same id as a game server.
                var server = this._serverProvider.Servers.OfType<IGameServer>().FirstOrDefault(s => s.Id == account.Server);
                if (server is not null && await server.DisconnectAccountAsync(account.LoginName).ConfigureAwait(false))
                {
                    return AccountDisconnectResult.Disconnected;
                }

                // The login server only removes the login when it's still registered for this server.
                await this._loginServer.LogOffAsync(account.LoginName, account.Server).ConfigureAwait(false);
                return AccountDisconnectResult.LoginReleased;
            },
            default).ConfigureAwait(false);

        this._cache.Remove(LookupCacheKey);
        this.DataChanged?.Invoke(this, EventArgs.Empty);
        return result;
    }

    /// <inheritdoc />
    public async Task<List<LoggedInAccount>> GetAsync(int offset, int count)
    {
        var snapshot = await this._loginServer.GetSnapshotAsync().ConfigureAwait(false);
        var playerLookup = await this.GetPlayerLookupAsync().ConfigureAwait(false);
        return snapshot
            .Select(entry =>
            {
                if (playerLookup.TryGetValue(entry.Key, out var playerInfo))
                {
                    return new LoggedInAccount(entry.Key, entry.Value, playerInfo.CharacterName, playerInfo.Guild?.Name, playerInfo.PartyMaster, playerInfo.PartySize, playerInfo.Guild?.PersistentId);
                }

                return new LoggedInAccount(entry.Key, entry.Value);
            })
            .OrderPartyGrouped()
            .Skip(offset)
            .Take(count)
            .ToList();
    }

    /// <summary>
    /// Builds a lookup of account login name to character, guild and party info from the in-process game servers.
    /// Empty when the servers run in another process (distributed deployment).
    /// The lookup is cached for a few seconds: building it copies the whole player list of every
    /// game server, while the table only renders one page. External changes (logins, party changes)
    /// become visible with a short delay; the service's own mutations invalidate the cache.
    /// </summary>
    private async Task<Dictionary<string, PlayerInfo>> GetPlayerLookupAsync()
    {
        if (this._cache.TryGetValue<Dictionary<string, PlayerInfo>>(LookupCacheKey, out var cached) && cached is not null)
        {
            return cached;
        }

        var result = new Dictionary<string, PlayerInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var context in this._serverProvider.Servers.OfType<IGameServerContextProvider>().Select(s => s.Context))
        {
            var players = await context.GetPlayersAsync().ConfigureAwait(false);
            foreach (var player in players)
            {
                if (player is OfflinePlayer)
                {
                    // Defensive only: offline sessions are logged off from the login server when they start,
                    // so their accounts are normally absent from the snapshot. Bots never log in at all.
                    continue;
                }

                var loginName = player.Account?.LoginName;
                if (string.IsNullOrEmpty(loginName))
                {
                    continue;
                }

                var (partyMaster, partySize) = PartyDisplay.From(player.Party);
                result.TryAdd(loginName, new PlayerInfo(player.SelectedCharacter?.Name, partyMaster, partySize, player.GuildStatus?.GuildId));
            }
        }

        var guildIds = result.Values.Select(v => v.GuildId).OfType<uint>().ToList();
        var guilds = await GuildNames.ResolveAsync(GuildNames.FindServer(this._serverProvider), guildIds).ConfigureAwait(false);
        foreach (var key in result.Keys.ToList())
        {
            var info = result[key];
            if (info.GuildId is { } guildId)
            {
                result[key] = info with { Guild = guilds.GetValueOrDefault(guildId) };
            }
        }

        this._cache.Set(LookupCacheKey, result, LookupCacheLifetime);
        return result;
    }

    private sealed record PlayerInfo(string? CharacterName, string? PartyMaster, int PartySize, uint? GuildId, GuildNames.GuildInfo? Guild = null);
}
