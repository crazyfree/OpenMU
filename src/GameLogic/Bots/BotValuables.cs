// <copyright file="BotValuables.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Bots;

using MUnique.OpenMU.DataModel.Configuration.Items;

/// <summary>
/// Decides which loot the bots of extra accounts keep for the owner of the account, when
/// <see cref="BotConfiguration.ExtraAccountsKeepValuables"/> is enabled.
/// </summary>
internal static class BotValuables
{
    /// <summary>
    /// Determines whether the player is a bot of an extra account which has to keep its valuables.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns><c>True</c>, if the valuables must neither be sold, used up nor destroyed.</returns>
    public static bool AreKeptBy(Player player)
    {
        return player is BotPlayer { IsExtraAccount: true }
               && BotFeaturePlugIn.GetConfiguration(player.GameContext)?.ExtraAccountsKeepValuables == true;
    }

    /// <summary>
    /// Determines whether the item is a valuable: a jewel, an excellent or an ancient item.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <returns><c>True</c>, if the item is a valuable.</returns>
    public static bool IsValuable(Item item)
    {
        if (item.Definition is not { } definition)
        {
            return false;
        }

        var identifier = new ItemIdentifier(definition.Number, definition.Group);
        return BotJewelHandler.UsableJewels.Contains(identifier)
               || BotJewelHandler.UnusableJewels.Contains(identifier)
               || item.ItemOptions.Any(o => object.Equals(o.ItemOption?.OptionType, ItemOptionTypes.Excellent))
               || item.ItemSetGroups.Any(s => s.AncientSetDiscriminator != 0);
    }
}
