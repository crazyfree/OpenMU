// <copyright file="PartyPasswordAction.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions.Party;

/// <summary>
/// Actions to open a party with a password, and to join such a party without an invitation.
/// </summary>
public class PartyPasswordAction
{
    /// <summary>
    /// The maximum length of a password. It's not configurable, because it only keeps the chat command short
    /// enough for the chat input of the game client.
    /// </summary>
    internal const int MaximumPasswordLength = 10;

    /// <summary>
    /// Opens the party of the player, or changes its password.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="password">The password.</param>
    public async ValueTask OpenAsync(Player player, string password)
    {
        if (player.Party is { } party && !Equals(party.PartyMaster, player))
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.YouAreNotPartyMaster)).ConfigureAwait(false);
            return;
        }

        if (password.Length is 0 or > MaximumPasswordLength || !password.All(char.IsAsciiLetterOrDigit))
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.PartyPasswordInvalid), MaximumPasswordLength).ConfigureAwait(false);
            return;
        }

        player.GameContext.PartyManager.SetPartyPassword(player.Name, password);
        await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.PartyPasswordSet), player.Name, password).ConfigureAwait(false);
    }

    /// <summary>
    /// Closes the party of the player, so that nobody can join it with a password anymore. The members stay in the party.
    /// </summary>
    /// <param name="player">The player.</param>
    public async ValueTask CloseAsync(Player player)
    {
        var message = player.GameContext.PartyManager.RemovePartyPassword(player.Name)
            ? nameof(PlayerMessage.PartyPasswordRemoved)
            : nameof(PlayerMessage.PartyPasswordNotSet);
        await player.ShowLocalizedBlueMessageAsync(message).ConfigureAwait(false);
    }

    /// <summary>
    /// Joins the party of the leader, wherever it is on the same game server.
    /// </summary>
    /// <param name="player">The player who wants to join.</param>
    /// <param name="leaderName">The name of the leader.</param>
    /// <param name="password">The password of the party.</param>
    public async ValueTask JoinAsync(Player player, string leaderName, string password)
    {
        if (player.GameContext.GetPlayerByCharacterName(leaderName) is not { } leader)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.PartyPasswordLeaderNotFound), leaderName).ConfigureAwait(false);
            return;
        }

        if (Equals(leader, player))
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.PartyPasswordOwnParty)).ConfigureAwait(false);
            return;
        }

        if (player.Party is not null)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.PartyPasswordAlreadyInParty)).ConfigureAwait(false);
            return;
        }

        var partyManager = player.GameContext.PartyManager;
        if (partyManager.GetPartyPassword(leader.Name) is not { } expectedPassword
            || (leader.Party is { } party && !Equals(party.PartyMaster, leader)))
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.PartyPasswordNotOpen), leader.Name).ConfigureAwait(false);
            return;
        }

        if (!string.Equals(expectedPassword, password, StringComparison.Ordinal))
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.PartyPasswordWrong), leader.Name).ConfigureAwait(false);
            return;
        }

        if (player.CurrentMiniGame?.Definition.AllowParty is false
            || leader.CurrentMiniGame?.Definition.AllowParty is false)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.PartyNotPossibleDuringEvent)).ConfigureAwait(false);
            return;
        }

        // The leader is the requester, so that the plugins check all members of its party.
        if (await PartyRequestAction.IsPartyDeniedAsync(leader, player).ConfigureAwait(false))
        {
            return;
        }

        var message = await partyManager.JoinPartyAsync(leader, player).ConfigureAwait(false)
            ? nameof(PlayerMessage.PartyPasswordJoined)
            : nameof(PlayerMessage.PartyPasswordPartyFull);
        await player.ShowLocalizedBlueMessageAsync(message, leader.Name).ConfigureAwait(false);
    }
}
