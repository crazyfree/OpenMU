// <copyright file="IItemCreatedPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System.Runtime.InteropServices;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// A plugin interface which is called when a player got a new item which didn't come from a monster, a merchant or the staff,
/// e.g. by crafting or as a reward.
/// </summary>
/// <remarks>
/// New items which are put on the ground are marked with <see cref="DroppedItem.Origin"/> instead,
/// and are reported by <see cref="Player.PlayerPickedUpItem"/> when a player picks them up.
/// </remarks>
[Guid("5B0E6D0B-9C1D-4C36-8F0E-6A2D7B9143C8")]
[PlugInPoint("Item created", "Plugins which will be executed when a player got a new item, e.g. by crafting or as a reward.")]
public interface IItemCreatedPlugIn
{
    /// <summary>
    /// Is called when a player got a new item.
    /// </summary>
    /// <param name="player">The player who got the item.</param>
    /// <param name="item">The new item.</param>
    /// <param name="origin">The origin of the item.</param>
    void ItemCreated(Player player, Item item, ItemOrigin origin);
}
