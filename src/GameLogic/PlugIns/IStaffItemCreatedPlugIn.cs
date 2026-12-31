// <copyright file="IStaffItemCreatedPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System.Runtime.InteropServices;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// A plugin interface which is called when the staff put a new item directly into the inventory of a player.
/// </summary>
/// <remarks>
/// Items which a game master creates on the ground are marked with <see cref="DroppedItem.IsStaffCreated"/> instead,
/// and are reported by <see cref="Player.PlayerPickedUpItem"/> when a player picks them up.
/// </remarks>
[Guid("909C5242-3AA6-4445-A21A-255E83B8DFBA")]
[PlugInPoint("Staff item created", "Plugins which will be executed when the staff put a new item into the inventory of a player.")]
public interface IStaffItemCreatedPlugIn
{
    /// <summary>
    /// Is called when the staff put a new item directly into the inventory of a player.
    /// </summary>
    /// <param name="receiver">The player who received the item.</param>
    /// <param name="item">The new item in the inventory.</param>
    void StaffItemCreated(Player receiver, Item item);
}
