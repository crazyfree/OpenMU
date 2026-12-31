// <copyright file="AmmunitionHandler.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Offline;

using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.PlayerActions.Items;

/// <summary>
/// Equips the next stack of arrows or bolts of the offline player's own inventory, after the equipped one is used up.
/// </summary>
/// <remarks>
/// The server destroys an empty stack, and leaves it to the game client to equip the next one.
/// An offline player has no client, so it has to be done here.
/// </remarks>
internal sealed class AmmunitionHandler
{
    private readonly Player _player;
    private readonly MoveItemAction _moveAction = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="AmmunitionHandler"/> class.
    /// </summary>
    /// <param name="player">The player.</param>
    public AmmunitionHandler(Player player)
    {
        this._player = player;
    }

    /// <summary>
    /// Equips the next fitting stack of ammunition, if a bow or crossbow is equipped and the other hand is empty.
    /// </summary>
    public async ValueTask EquipNextAmmunitionAsync()
    {
        if (this._player.Inventory is not { } inventory
            || GetEmptyAmmunitionSlot(inventory) is not { } emptySlot)
        {
            return;
        }

        // Arrows and bolts belong into different hands, so the slot also tells which of them fits to the weapon.
        var nextAmmunition = inventory.Items
            .Where(item => item.ItemSlot > InventoryConstants.LastEquippableItemSlotIndex
                           && item.ItemSlot < InventoryConstants.FirstStoreItemSlotIndex
                           && item.Durability >= 1
                           && item.Definition is { IsAmmunition: true, ItemSlot: { } itemSlot }
                           && itemSlot.ItemSlots.Contains(emptySlot)
                           && this._player.CompliesRequirements(item))
            .MinBy(item => item.ItemSlot);
        if (nextAmmunition is null)
        {
            return;
        }

        await this._moveAction.MoveItemAsync(this._player, nextAmmunition.ItemSlot, Storages.Inventory, emptySlot, Storages.Inventory).ConfigureAwait(false);
    }

    private static byte? GetEmptyAmmunitionSlot(IInventoryStorage inventory)
    {
        var left = inventory.GetItem(InventoryConstants.LeftHandSlot);
        var right = inventory.GetItem(InventoryConstants.RightHandSlot);
        return (left, right) switch
        {
            ({ } weapon, null) when UsesAmmunition(weapon) => InventoryConstants.RightHandSlot,
            (null, { } weapon) when UsesAmmunition(weapon) => InventoryConstants.LeftHandSlot,
            _ => null,
        };
    }

    private static bool UsesAmmunition(Item weapon)
    {
        return weapon.Definition is { IsAmmunition: false } definition
               && definition.BasePowerUpAttributes.Any(powerUp => powerUp.TargetAttribute == Stats.AmmunitionConsumptionRate);
    }
}
