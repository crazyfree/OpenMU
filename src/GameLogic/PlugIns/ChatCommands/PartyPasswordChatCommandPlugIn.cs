// <copyright file="PartyPasswordChatCommandPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.PlayerActions.Party;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands.Arguments;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// A chat command plugin which opens the own party with a password, closes it, or joins the party of another player.
/// </summary>
/// <remarks>
/// The arguments are not parsed by <see cref="CommandExtensions.TryParseArgumentsAsync{T}"/>, because it drops arguments
/// with a slash and ignores surplus ones. Then a mistyped password would open a party with the name of the leader as password.
/// </remarks>
[Guid("E05EF2DC-7A7A-426E-BF6A-3EAFF38F5385")]
[PlugIn]
[Display(Name = nameof(PlugInResources.PartyPasswordChatCommandPlugIn_Name), Description = nameof(PlugInResources.PartyPasswordChatCommandPlugIn_Description), ResourceType = typeof(PlugInResources))]
[ChatCommandHelp(Command, typeof(PartyPasswordChatCommandArgs), CharacterStatus.Normal)]
public class PartyPasswordChatCommandPlugIn : IChatCommandPlugIn
{
    private const string Command = "/setpt";

    private const string CloseArgument = "off";

    private readonly PartyPasswordAction _action = new();

    /// <inheritdoc />
    public string Key => Command;

    /// <inheritdoc />
    public CharacterStatus MinCharacterStatusRequirement => CharacterStatus.Normal;

    /// <inheritdoc />
    public async ValueTask HandleCommandAsync(Player player, string command)
    {
        var arguments = command.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).ToArray();
        switch (arguments)
        {
            case [var argument] when argument.Equals(CloseArgument, StringComparison.OrdinalIgnoreCase):
                await this._action.CloseAsync(player).ConfigureAwait(false);
                break;
            case [var password]:
                await this._action.OpenAsync(player, password).ConfigureAwait(false);
                break;
            case [var leaderName, var password]:
                await this._action.JoinAsync(player, leaderName, password).ConfigureAwait(false);
                break;
            default:
                await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.PartyPasswordUsage)).ConfigureAwait(false);
                break;
        }
    }
}
