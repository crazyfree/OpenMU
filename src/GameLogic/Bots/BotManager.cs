// <copyright file="BotManager.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Bots;

using System.Collections.Concurrent;
using System.Linq;
using MUnique.OpenMU.GameLogic.Offline;

/// <summary>
/// Manages the lifecycle of server-side bots.
/// </summary>
/// <remarks>
/// A bot reuses the connection-less <see cref="OfflinePlayer"/> together with its MU Helper AI,
/// but is spawned in a fully standalone way: the account is loaded fresh in the bot's own
/// persistence context (see <see cref="OfflinePlayer.InitializeAsync"/>), so there is no
/// cross-context attach of entities owned by another player - which is the root cause of the
/// known data-corruption issue of the <c>/offlevel</c> handover. Because each bot drives a
/// distinct character in its own context, several bots can animate different characters of the
/// same account at once (the shared account row is only attached, never modified).
/// </remarks>
public sealed class BotManager
{
    /// <summary>
    /// How long an extra account stays offline after its session was ended by someone else. It gives the owner
    /// the time to finish the login which ended it, before the bot tries to take the account again.
    /// </summary>
    private static readonly TimeSpan ExtraAccountPause = TimeSpan.FromMinutes(2);

    /// <summary>
    /// How long the parties of the extra accounts stay as they are, so that a bot which can't follow its leader
    /// doesn't make all of them regroup in every pass.
    /// </summary>
    private static readonly TimeSpan ExtraAccountRegroupInterval = TimeSpan.FromMinutes(5);

    /// <summary>
    /// How long an extra account stays offline after its storage was found to be full, before it's checked again.
    /// </summary>
    private static readonly TimeSpan FullStoragePause = TimeSpan.FromMinutes(5);

    private readonly ConcurrentDictionary<string, BotPlayer> _bots = new(StringComparer.OrdinalIgnoreCase);

    private readonly ConcurrentDictionary<string, DateTime> _pausedExtraAccounts = new(StringComparer.OrdinalIgnoreCase);

    private DateTime _nextExtraAccountRegroupUtc;

    /// <summary>
    /// Gets a snapshot of the currently active bots.
    /// </summary>
    public IReadOnlyCollection<BotPlayer> Bots => this._bots.Values.ToList();

    /// <summary>
    /// Gets the number of currently active bots, without taking a snapshot of them - the periodic task
    /// asks every second whether there is anything to stop.
    /// </summary>
    public int BotCount => this._bots.Count;

    /// <summary>
    /// Spawns a bot which drives a specific character of the given account.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    /// <param name="loginName">The login name of an existing account.</param>
    /// <param name="characterSlot">The character slot to drive; <c>null</c> drives the first character by slot.</param>
    /// <returns><c>true</c> if a bot was started; <c>false</c> if it could not be started or was already active.</returns>
    public async ValueTask<bool> SpawnBotAsync(IGameContext gameContext, string loginName, byte? characterSlot = null)
    {
        if (string.IsNullOrWhiteSpace(loginName))
        {
            return false;
        }

        var bot = new BotPlayer(gameContext);
        var added = false;
        string? key = null;
        try
        {
            // Load the account through the bot's OWN persistence context (no cross-context attach).
            var account = await bot.PersistenceContext.GetAccountByLoginNameAsync(loginName).ConfigureAwait(false);
            var character = characterSlot is { } slot
                ? account?.Characters.FirstOrDefault(c => c.CharacterSlot == slot)
                : account?.Characters.OrderBy(c => c.CharacterSlot).FirstOrDefault();
            if (account is null || character is null)
            {
                bot.Logger.LogWarning("Bot account '{LoginName}' (slot {Slot}) could not be loaded or has no character.", loginName, characterSlot);
                await bot.DisposeAsync().ConfigureAwait(false);
                return false;
            }

            key = GetKey(loginName, character.CharacterSlot);
            if (!this._bots.TryAdd(key, bot))
            {
                // Already animating this character.
                await bot.DisposeAsync().ConfigureAwait(false);
                return false;
            }

            added = true;

            // Provide AI settings so the bot actually hunts (a missing config means a single-tile range).
            bot.MuHelperSettings = new BotMuHelperSettings();

            if (!await bot.InitializeAsync(loginName, character.Name).ConfigureAwait(false))
            {
                await this.RemoveAndDisposeAsync(key, bot).ConfigureAwait(false);
                return false;
            }

            BotSkillProgressionPlugIn.CatchUpPendingProgress(bot);

            bot.Logger.LogDebug("Bot started for account '{LoginName}', character '{Character}'.", loginName, character.Name);
            return true;
        }
        catch (Exception ex)
        {
            bot.Logger.LogError(ex, "Failed to spawn bot for account '{LoginName}' (slot {Slot}).", loginName, characterSlot);
            if (added && key is not null)
            {
                await this.RemoveAndDisposeAsync(key, bot).ConfigureAwait(false);
            }
            else
            {
                await bot.DisposeAsync().ConfigureAwait(false);
            }

            return false;
        }
    }

    /// <summary>
    /// Spawns a bot which drives the first character of an existing account of a player. The account is
    /// registered at the login server, so that its owner can log in at any time: that ends the bot first,
    /// instead of loading a second copy of the character. An account without a character gets one, if that's configured.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    /// <param name="loginName">The login name of the existing account.</param>
    /// <returns><c>true</c> if a bot was started; <c>false</c> if it could not be started, was already active, or the account is in use.</returns>
    public async ValueTask<bool> SpawnExtraAccountAsync(IGameContext gameContext, string loginName)
    {
        if (this._bots.Values.Any(b => string.Equals(b.ExtraAccountLoginName, loginName, StringComparison.OrdinalIgnoreCase))
            || (this._pausedExtraAccounts.TryGetValue(loginName, out var pausedUntil) && DateTime.UtcNow < pausedUntil))
        {
            return false;
        }

        this._pausedExtraAccounts.TryRemove(loginName, out _);
        var bot = new BotPlayer(gameContext) { ExtraAccountLoginName = loginName, MuHelperSettings = new BotMuHelperSettings() };
        string? key = null;
        var started = false;
        try
        {
            started = await gameContext.OfflinePlayerManager.TryStartUnattendedAsync(loginName, bot, InitializeAsync).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            bot.Logger.LogError(ex, "Failed to spawn bot for the extra account '{LoginName}'.", loginName);
        }

        if (!started && key is not null)
        {
            this._bots.TryRemove(new KeyValuePair<string, BotPlayer>(key, bot));
        }

        return started;

        async ValueTask<bool> InitializeAsync()
        {
            var account = await bot.PersistenceContext.GetAccountByLoginNameAsync(loginName).ConfigureAwait(false);
            var configuration = BotFeaturePlugIn.GetConfiguration(gameContext);
            var character = account?.Characters.OrderBy(c => c.CharacterSlot).FirstOrDefault();
            if (account is not null && character is null && configuration is { PrepareExtraAccounts: true })
            {
                character = await new BotExtraAccountPreparer(gameContext).PrepareAsync(bot.PersistenceContext, account, configuration).ConfigureAwait(false);
                if (character is not null)
                {
                    bot.Logger.LogInformation("Created the character '{CharacterName}' ({CharacterClass}) for the extra account '{LoginName}'.", character.Name, character.CharacterClass?.Name, loginName);
                }
            }

            if (account is null || account.IsBot || character is null)
            {
                bot.Logger.LogWarning("The extra account '{LoginName}' does not exist, has no character, or belongs to the generated bots.", loginName);
                return false;
            }

            if (configuration is { ExtraAccountsStopWhenFull: true }
                && BotExtraAccountStorage.IsFull(account, character, configuration))
            {
                this._pausedExtraAccounts[loginName] = DateTime.UtcNow + FullStoragePause;
                bot.Logger.LogDebug("The bot of the extra account '{LoginName}' doesn't start, because the storage is still full.", loginName);
                return false;
            }

            key = GetKey(loginName, character.CharacterSlot);
            if (!this._bots.TryAdd(key, bot))
            {
                return false;
            }

            bot.PlayerDisconnected += this.OnExtraAccountDisconnectedAsync;
            return await bot.InitializeAsync(loginName, character.Name).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Stops the bots of the extra accounts whose storage is full. They are started again when there is room.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    public async ValueTask StopFullExtraAccountsAsync(IGameContext gameContext)
    {
        foreach (var bot in this._bots.Values.Where(b => b.IsStorageFull).ToList())
        {
            if (bot.ExtraAccountLoginName is { } loginName
                && await this.RemoveExtraAccountAsync(gameContext, bot, loginName).ConfigureAwait(false))
            {
                this._pausedExtraAccounts[loginName] = DateTime.UtcNow + FullStoragePause;
                bot.Logger.LogInformation("The bot of the extra account '{LoginName}' stopped, because its storage is full.", loginName);
            }
        }
    }

    /// <summary>
    /// Stops all bots of the extra accounts, because they play on another game server.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    public async ValueTask StopExtraAccountsAsync(IGameContext gameContext)
    {
        foreach (var bot in this._bots.Values.ToList())
        {
            if (bot.ExtraAccountLoginName is { } loginName)
            {
                await this.RemoveExtraAccountAsync(gameContext, bot, loginName).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Stops and removes all currently active bots.
    /// </summary>
    /// <returns>The task.</returns>
    public async ValueTask StopAllAsync()
    {
        foreach (var key in this._bots.Keys.ToList())
        {
            if (this._bots.TryRemove(key, out var bot))
            {
                await StopAndDisposeAsync(bot, key, "shutdown").ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Determines whether the given character of the given account is currently animated by a bot.
    /// </summary>
    /// <param name="loginName">The account login name.</param>
    /// <param name="slot">The character slot.</param>
    public bool IsActive(string loginName, byte slot) => this._bots.ContainsKey(GetKey(loginName, slot));

    /// <summary>
    /// Stops one randomly chosen bot of the generated population (used by the presence rotation, so the population ebbs and flows
    /// like a real player base). The bot leaves its party cleanly first, then disconnects - which also
    /// saves its progress, like a regular logout.
    /// </summary>
    /// <returns>The name of the stopped bot's character, or null if no bot was active.</returns>
    public async ValueTask<string?> StopRandomBotAsync()
    {
        var key = this._bots.Where(b => !b.Value.IsExtraAccount).Select(b => b.Key).ToList().SelectRandom();
        if (key is null || !this._bots.TryRemove(key, out var bot))
        {
            return null;
        }

        var name = bot.Name;
        if (bot.IsDisposed || bot.IsDisposing)
        {
            // Already torn down concurrently (e.g. by the server shutdown disconnecting it) -
            // nothing left to stop or dispose.
            return name;
        }

        try
        {
            if (bot.Party is { } party)
            {
                await party.KickMySelfAsync(bot).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            // A failed party goodbye must not skip the stop below - the party cleans up a
            // disconnected member itself.
            bot.Logger.LogWarning(ex, "Bot '{Key}' couldn't leave its party for the presence rotation.", key);
        }

        await StopAndDisposeAsync(bot, key, "presence rotation").ConfigureAwait(false);
        return name;
    }

    /// <summary>
    /// Stops the given bot like a regular logout and immediately brings the same character back
    /// online - the ghost equivalent of a player relogging. Used after the master evolution: the
    /// master class's base attributes (master experience rate, master points per level) and the
    /// master level stat are only mounted when the character enters the world, so the class change
    /// must be followed by a fresh world entry before master experience can flow.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    /// <param name="bot">The bot to restart.</param>
    /// <returns><c>true</c> if the bot came back online.</returns>
    public async ValueTask<bool> RestartBotAsync(IGameContext gameContext, BotPlayer bot)
    {
        if (bot.ExtraAccountLoginName is { } extraAccountLoginName)
        {
            return await this.RestartExtraAccountAsync(gameContext, bot, extraAccountLoginName).ConfigureAwait(false);
        }

        // Captured before the stop - the disposed bot loses its account and character.
        var loginName = bot.Account?.LoginName;
        var characterSlot = bot.SelectedCharacter?.CharacterSlot;
        if (loginName is null
            || characterSlot is not { } slot
            || !this._bots.TryRemove(GetKey(loginName, slot), out var removed))
        {
            return false;
        }

        if (removed.IsDisposed || removed.IsDisposing)
        {
            // Already torn down concurrently (e.g. by the server shutdown disconnecting it) - no
            // stop or dispose left to do, just bring the character back online.
            return await this.SpawnBotAsync(gameContext, loginName, slot).ConfigureAwait(false);
        }

        if (removed.Party is { } party)
        {
            try
            {
                await party.KickMySelfAsync(removed).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // A failed party goodbye must not skip the stop below - the party cleans up a
                // disconnected member itself.
                removed.Logger.LogWarning(ex, "Bot '{Login}/{Slot}' couldn't leave its party for the restart.", loginName, slot);
            }
        }

        try
        {
            await removed.StopAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // The old instance may still be (partially) alive - put it back under management and
            // don't spawn a second player driving the same character (two persistence contexts
            // saving one character would be last-write-wins data loss). Retried on a later pass.
            removed.Logger.LogError(ex, "Error while stopping bot '{Login}/{Slot}' for a restart; keeping the old instance.", loginName, slot);
            this._bots.TryAdd(GetKey(loginName, slot), removed);
            return false;
        }

        // The stopped instance is done for good - release its persistence context and the tracked
        // account graph before the fresh one loads them again.
        try
        {
            await removed.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            removed.Logger.LogWarning(ex, "Error while disposing bot '{Login}/{Slot}' for a restart; spawning a fresh instance anyway.", loginName, slot);
        }

        return await this.SpawnBotAsync(gameContext, loginName, slot).ConfigureAwait(false);
    }

    /// <summary>
    /// Groups a share of the active bots into small hunting parties of level-wise similar characters.
    /// Members follow their leader, the elf heals the group, buffs are shared
    /// and the party experience bonus applies. The rest keeps hunting solo.
    /// </summary>
    /// <param name="gameContext">The game context (provides the party manager).</param>
    public async ValueTask FormPartiesAsync(IGameContext gameContext)
    {
        var candidates = this._bots.Values
            .Where(b => b.Party is null && b.Attributes is not null && !b.IsExtraAccount)
            .OrderBy(BotResetHandler.GetEffectiveLevel)
            .ToList();

        var formation = BotPartyComposer.Compose(candidates);
        await this.CreatePartiesAsync(gameContext, formation.Parties).ConfigureAwait(false);
        this.LogWaitingBuffers(formation.UnplacedBuffers);
    }

    /// <summary>
    /// Groups all bots of the extra accounts into balanced parties (see <see cref="BotTeamBuilder"/>). The
    /// parties stay as they are, until a bot joins or leaves.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    public async ValueTask FormExtraAccountPartiesAsync(IGameContext gameContext)
    {
        if (DateTime.UtcNow < this._nextExtraAccountRegroupUtc)
        {
            return;
        }

        var candidates = this._bots.Values
            .Where(b => b.IsExtraAccount
                        && b.Attributes is not null
                        && b.SelectedCharacter?.CharacterClass is not null
                        && b.PlayerState.CurrentState == PlayerState.EnteredWorld
                        && b.CurrentMiniGame is null
                        && !BotPartyHandler.HasHumanCompanion(b))
            .Select(BotTeamBuilder.CreateCandidate)
            .ToList();
        var teams = BotTeamBuilder.Build(candidates, gameContext.Configuration.MaximumPartySize);
        if (!BotTeamBuilder.NeedsRegroup(candidates, teams))
        {
            return;
        }

        this._nextExtraAccountRegroupUtc = DateTime.UtcNow + ExtraAccountRegroupInterval;
        foreach (var bot in candidates.Select(c => c.Bot))
        {
            if (bot.Party is { } party)
            {
                await party.KickMySelfAsync(bot).ConfigureAwait(false);
            }
        }

        await this.CreatePartiesAsync(gameContext, teams.Where(t => t.Count >= BotPartyPolicy.MinPartySize).ToList()).ConfigureAwait(false);
    }

    private static string GetKey(string loginName, byte slot) => $"{loginName}/{slot}";

    /// <summary>
    /// Stops the bot like a regular logout (which saves its progress) and releases its resources.
    /// A stopped-but-not-disposed player keeps its persistence context - and with it the whole tracked
    /// account graph - alive; with the presence rotation stopping bots around the clock, that adds up
    /// to a leak. Mirrors the teardown of the <see cref="Offline.OfflinePlayerManager"/>: the removal
    /// from the game context normally happens through the disconnect event, and when the stop threw
    /// before it could raise that event, the disposal removes the bot as its own safety net (see
    /// <see cref="Player.DisposeAsyncCore"/>).
    /// </summary>
    private static async ValueTask StopAndDisposeAsync(BotPlayer bot, string key, string reason)
    {
        if (bot.IsDisposed || bot.IsDisposing)
        {
            // Already torn down concurrently (e.g. by the server shutdown disconnecting it) -
            // nothing left to stop or dispose.
            return;
        }

        if (bot.ExtraAccountLoginName is { } extraAccountLoginName)
        {
            await bot.GameContext.OfflinePlayerManager.StopAsync(extraAccountLoginName).ConfigureAwait(false);
            return;
        }

        try
        {
            await bot.StopAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            bot.Logger.LogError(ex, "Error while stopping bot '{Key}' ({Reason}).", key, reason);
        }
        finally
        {
            try
            {
                await bot.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // Disposal must not fail the teardown - e.g. Npgsql throws when the underlying
                // connection is still opening while it is being closed during a shutdown race.
                bot.Logger.LogWarning(ex, "Error while disposing bot '{Key}' ({Reason}).", key, reason);
            }
        }
    }

    private async ValueTask CreatePartiesAsync(IGameContext gameContext, IReadOnlyList<IReadOnlyList<OfflinePlayer>> parties)
    {
        foreach (var members in parties)
        {
            var party = gameContext.PartyManager.CreateParty();
            var added = 0;
            foreach (var member in members)
            {
                if (!await party.AddAsync(member).ConfigureAwait(false))
                {
                    break;
                }

                added++;
            }

            var leader = members[0];
            if (added < members.Count)
            {
                leader.Logger.LogWarning(
                    "Bot party around '{Leader}' lost {Missing} of {Count} members on join; they regroup on the next pass.",
                    leader.Name,
                    members.Count - added,
                    members.Count);
            }

            leader.Logger.LogDebug(
                "Formed bot party of {Count} around '{Leader}' (level {Level}).",
                added,
                leader.Name,
                BotResetHandler.GetEffectiveLevel(leader));
        }
    }

    private async ValueTask<bool> RestartExtraAccountAsync(IGameContext gameContext, BotPlayer bot, string loginName)
    {
        return await this.RemoveExtraAccountAsync(gameContext, bot, loginName).ConfigureAwait(false)
               && await this.SpawnExtraAccountAsync(gameContext, loginName).ConfigureAwait(false);
    }

    private async ValueTask<bool> RemoveExtraAccountAsync(IGameContext gameContext, BotPlayer bot, string loginName)
    {
        if (this._bots.FirstOrDefault(b => ReferenceEquals(b.Value, bot)) is not { Key: { } key }
            || !this._bots.TryRemove(new KeyValuePair<string, BotPlayer>(key, bot)))
        {
            // Its owner logged in meanwhile.
            return false;
        }

        if (bot.Party is { } party)
        {
            await party.KickMySelfAsync(bot).ConfigureAwait(false);
        }

        await gameContext.OfflinePlayerManager.StopAsync(loginName).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// Forgets the bot of an extra account whose session was ended by someone else, usually by the login of its owner.
    /// The bots which are stopped by this manager are removed before.
    /// </summary>
    private ValueTask OnExtraAccountDisconnectedAsync(Player player)
    {
        if (player is BotPlayer { ExtraAccountLoginName: { } loginName } bot
            && this._bots.FirstOrDefault(b => ReferenceEquals(b.Value, bot)) is { Key: { } key }
            && this._bots.TryRemove(new KeyValuePair<string, BotPlayer>(key, bot)))
        {
            this._pausedExtraAccounts[loginName] = DateTime.UtcNow + ExtraAccountPause;
            bot.Logger.LogInformation("The bot of the extra account '{LoginName}' stopped. It continues when the account is free again.", loginName);
        }

        return ValueTask.CompletedTask;
    }

    private void LogWaitingBuffers(IReadOnlyList<OfflinePlayer> waitingBuffers)
    {
        foreach (var buffer in waitingBuffers)
        {
            buffer.Logger.LogDebug("Buffer '{Name}' found no party and hunts solo.", buffer.Name);
        }
    }

    /// <summary>
    /// Drops a bot which never got as far as playing. It was already added to the game context if its
    /// initialization failed after <see cref="Player.SetSelectedCharacterAsync"/> was reached, and it is
    /// never disconnected on this path - the disposal takes it out of the player list (see
    /// <see cref="Player.DisposeAsyncCore"/>).
    /// </summary>
    /// <param name="key">The key of the bot.</param>
    /// <param name="bot">The bot to drop.</param>
    private async ValueTask RemoveAndDisposeAsync(string key, BotPlayer bot)
    {
        this._bots.TryRemove(key, out _);
        await bot.DisposeAsync().ConfigureAwait(false);
    }
}
