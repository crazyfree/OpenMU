// <copyright file="PartyPasswordChatCommandArgs.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.ChatCommands.Arguments;

/// <summary>
/// Arguments used by <see cref="PartyPasswordChatCommandPlugIn"/>.
/// </summary>
public class PartyPasswordChatCommandArgs : ArgumentsBase
{
    /// <summary>
    /// Gets or sets the password of the own party, 'off' to close it, or the name of the leader whose party should be joined.
    /// </summary>
    [Argument("target")]
    public string? PasswordOrOffOrLeader { get; set; }

    /// <summary>
    /// Gets or sets the password of the party of the leader.
    /// </summary>
    [Argument("pass", false)]
    public string? LeaderPassword { get; set; }
}
