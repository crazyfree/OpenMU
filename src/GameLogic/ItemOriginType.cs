// <copyright file="ItemOriginType.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic;

/// <summary>
/// The way in which a new item came into the game, other than by a monster, a merchant or the staff.
/// </summary>
public enum ItemOriginType
{
    /// <summary>
    /// The item was made at a crafting NPC, e.g. with the chaos machine.
    /// </summary>
    Crafting,

    /// <summary>
    /// The item is the reward of a quest.
    /// </summary>
    Quest,

    /// <summary>
    /// The item is the reward of an event.
    /// </summary>
    GameEvent,

    /// <summary>
    /// The item was in an item box, e.g. a box of kundun.
    /// </summary>
    ItemBox,

    /// <summary>
    /// The item was bought in the cash shop.
    /// </summary>
    CashShop,

    /// <summary>
    /// The item is a pack of jewels, or a jewel which was taken out of a pack.
    /// </summary>
    JewelPack,
}
