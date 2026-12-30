// <copyright file="IItemPickedUpPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System.Runtime.InteropServices;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// A plugin interface which is called when a player picked up an item from the ground.
/// </summary>
/// <remarks>
/// It isn't called when the picked up item got completely stacked on an item of the player,
/// see <see cref="IItemStackedPlugIn"/>.
/// </remarks>
[Guid("AD367E1C-3025-4579-A987-BA3C78E02EC0")]
[PlugInPoint("Item picked up", "Plugins which will be executed when a player picked up an item from the ground.")]
public interface IItemPickedUpPlugIn
{
    /// <summary>
    /// Is called when a player picked up an item from the ground.
    /// </summary>
    /// <param name="player">The player who picked up the item.</param>
    /// <param name="item">
    /// The item in the inventory of the player. It's a different instance than <see cref="DroppedItem.Item"/>,
    /// if the dropped item was a <see cref="TemporaryItem"/>, which means that the item is new in the game.
    /// </param>
    /// <param name="droppedItem">The dropped item, which is already removed from the map.</param>
    void ItemPickedUp(Player player, Item item, DroppedItem droppedItem);
}
