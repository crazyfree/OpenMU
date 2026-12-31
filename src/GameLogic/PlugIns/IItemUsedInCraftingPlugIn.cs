// <copyright file="IItemUsedInCraftingPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System.Runtime.InteropServices;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// A plugin interface which is called when a crafting changed or consumed an existing item of a player.
/// </summary>
/// <remarks>
/// New items are reported by <see cref="IItemCreatedPlugIn"/> instead.
/// </remarks>
[Guid("7C0C1B0E-52E5-4B8A-9E0B-3D7D0C0A4F61")]
[PlugInPoint("Item used in crafting", "Plugins which will be executed when a crafting changed or consumed an existing item, e.g. by an upgrade to +10.")]
public interface IItemUsedInCraftingPlugIn
{
    /// <summary>
    /// Is called when a crafting changed an item, e.g. because it was upgraded, or downgraded by a failure.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="item">The changed item.</param>
    /// <param name="previousLevel">The level of the item before the crafting.</param>
    /// <param name="success">If set to <c>true</c>, the crafting succeeded.</param>
    void ItemChanged(Player player, Item item, byte previousLevel, bool success);

    /// <summary>
    /// Is called when a crafting consumed an item, right before <see cref="IItemDestroyedPlugIn.ItemDestroyed"/> is called for it.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="item">The consumed item.</param>
    /// <param name="success">If set to <c>true</c>, the crafting succeeded.</param>
    void ItemConsumed(Player player, Item item, bool success);
}
