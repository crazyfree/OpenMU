// <copyright file="IPartyManager.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic;

/// <summary>
/// Manages party creation and tracks party membership for member reconnection.
/// </summary>
public interface IPartyManager
{
    /// <summary>
    /// Creates a new party with the configured maximum party size.
    /// </summary>
    /// <returns>The newly created party.</returns>
    Party CreateParty();

    /// <summary>
    /// Called when a party member reconnects. Restores the live player into their previous party,
    /// replacing the <see cref="OfflinePartyMember"/> snapshot that was created on disconnect.
    /// </summary>
    /// <param name="member">The reconnected member.</param>
    ValueTask OnMemberReconnectedAsync(IPartyMember member);

    /// <summary>
    /// Opens the party of a character, so that other players can join it with the password.
    /// It's possible before the character has a party; the party is then created when the first player joins.
    /// </summary>
    /// <param name="leaderName">The name of the character which leads the party.</param>
    /// <param name="password">The password.</param>
    /// <remarks>
    /// The password is only kept in memory. It belongs to the character instead of the <see cref="Party"/>,
    /// so it stays valid when the character starts an offline session or the last member leaves.
    /// </remarks>
    void SetPartyPassword(string leaderName, string password);

    /// <summary>
    /// Closes the party of a character, so that nobody can join it with a password anymore.
    /// </summary>
    /// <param name="leaderName">The name of the character which leads the party.</param>
    /// <returns><c>true</c>, if the party was open; otherwise, <c>false</c>.</returns>
    bool RemovePartyPassword(string leaderName);

    /// <summary>
    /// Gets the password of the party of a character.
    /// </summary>
    /// <param name="leaderName">The name of the character which leads the party.</param>
    /// <returns>The password; or <see langword="null"/>, if the party isn't open.</returns>
    string? GetPartyPassword(string leaderName);

    /// <summary>
    /// Adds a new member to the party of the leader. The party is created, if the leader has none yet.
    /// </summary>
    /// <param name="leader">The leader of the party.</param>
    /// <param name="newMember">The new member.</param>
    /// <returns><c>true</c>, if the member was added; <c>false</c>, if the party is full.</returns>
    ValueTask<bool> JoinPartyAsync(IPartyMember leader, IPartyMember newMember);

    /// <summary>
    /// Registers that a character belongs to a party. Called by <see cref="Party"/> internally
    /// when members are added, replaced, or removed.
    /// </summary>
    /// <param name="characterName">The character name.</param>
    /// <param name="party">The party.</param>
    internal void TrackMembership(string characterName, Party party);

    /// <summary>
    /// Removes the party tracking for a character. Called by <see cref="Party"/> internally
    /// when members leave or are replaced.
    /// </summary>
    /// <param name="characterName">The character name.</param>
    internal void UntrackMembership(string characterName);
}