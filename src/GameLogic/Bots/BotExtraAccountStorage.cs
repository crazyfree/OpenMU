// <copyright file="BotExtraAccountStorage.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Bots;

using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.GameLogic.PlayerActions;
using MUnique.OpenMU.GameLogic.PlayerActions.Items;
using MUnique.OpenMU.Pathfinding;

/// <summary>
/// Takes care of the items of the extra accounts (see <see cref="BotConfiguration.ProofOfConceptAccounts"/>).
/// They belong to the owner of the account, so the bot keeps them and brings them to the vault, instead of
/// selling what it can't use.
/// </summary>
internal static class BotExtraAccountStorage
{
    /// <summary>
    /// The backpack counts as full when fewer slots than this are free. It's not zero, because the bot needs
    /// some room for its potions, and a piece of armor doesn't fit into the last free row anyway.
    /// </summary>
    private const int FullBackpackFreeSlots = 8;

    private static readonly TalkNpcAction TalkAction = new();
    private static readonly MoveItemAction MoveAction = new();
    private static readonly CloseNpcDialogAction CloseAction = new();

    /// <summary>
    /// Determines whether the player is the bot of an extra account which must not use up jewels.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns><c>True</c>, if the jewels must not be used.</returns>
    public static bool MustKeepJewels(Player player)
    {
        return player is BotPlayer { IsExtraAccount: true }
               && BotFeaturePlugIn.GetConfiguration(player.GameContext)?.ExtraAccountsUseJewels != true;
    }

    /// <summary>
    /// Determines whether the bot of an extra account may sell the item. These are only excellent and ancient
    /// items which the bot looted itself and never wore, so nothing which the owner put into the inventory is sold.
    /// </summary>
    /// <param name="bot">The bot of an extra account.</param>
    /// <param name="item">The item in the backpack.</param>
    /// <returns><c>True</c>, if the item may be sold.</returns>
    public static bool MaySell(BotPlayer bot, Item item)
    {
        return BotFeaturePlugIn.GetConfiguration(bot.GameContext)?.ExtraAccountsSellExcellentItems == true
               && item.Definition?.IsSellableToNpc == true
               && bot.IsUnusedLoot(item)
               && (item.ItemOptions.Any(o => o.ItemOption?.OptionType == ItemOptionTypes.Excellent)
                   || item.ItemSetGroups.Any(s => s.AncientSetDiscriminator != 0))
               && !BotEquipmentHandler.IsUpgradeFor(bot, item);
    }

    /// <summary>
    /// Determines whether the bot should bring items to the vault: the backpack fills up, and at least one of
    /// its items fits into the vault.
    /// </summary>
    /// <param name="bot">The bot.</param>
    /// <returns><c>True</c>, if a visit of the vault keeper is worth it.</returns>
    public static bool NeedsVaultTrip(BotPlayer bot)
    {
        return bot is { IsExtraAccount: true, Inventory: { } inventory, Account: { } account }
               && BotFeaturePlugIn.GetConfiguration(bot.GameContext) is { ExtraAccountsUseVault: true } configuration
               && BotShoppingHandler.IsUnderSlotPressure(inventory)
               && GetStorableItems(bot, inventory, configuration).Any(item => FindVaultSlot(account, item) is not null);
    }

    /// <summary>
    /// Finds the position of a vault keeper on the map.
    /// </summary>
    /// <param name="map">The game map.</param>
    /// <returns>The position, or <c>null</c> if there is none.</returns>
    public static Point? FindVaultKeeperPosition(GameMap map)
    {
        // Covers the whole 256x256 map from its center.
        return map.GetNpcsInRange(new Point(128, 128), 256).FirstOrDefault(IsVaultKeeper)?.Position;
    }

    /// <summary>
    /// Puts as many items as possible into the vault. It has to run inside the MU Helper tick, because it
    /// changes the inventory.
    /// </summary>
    /// <param name="bot">The bot, which stands next to the vault keeper.</param>
    /// <param name="map">The map.</param>
    /// <param name="vaultKeeperPosition">The position of the vault keeper.</param>
    public static async ValueTask StoreItemsAsync(BotPlayer bot, GameMap map, Point vaultKeeperPosition)
    {
        if (map.GetNpcsInRange(vaultKeeperPosition, 4).FirstOrDefault(IsVaultKeeper) is not { } vaultKeeper
            || bot is not { Inventory: { } inventory, Account: { } account }
            || BotFeaturePlugIn.GetConfiguration(bot.GameContext) is not { } configuration)
        {
            return;
        }

        await TalkAction.TalkToNpcAsync(bot, vaultKeeper).ConfigureAwait(false);
        if (bot.Vault is null)
        {
            bot.Logger.LogDebug("Bot '{Name}' could not open the vault.", bot.Name);
            return;
        }

        var stored = 0;
        try
        {
            foreach (var item in GetStorableItems(bot, inventory, configuration))
            {
                if (FindVaultSlot(account, item) is not { } vaultSlot)
                {
                    continue;
                }

                await MoveAction.MoveItemAsync(bot, item.ItemSlot, Storages.Inventory, vaultSlot, Storages.Vault).ConfigureAwait(false);
                if (bot.Vault.GetItem(vaultSlot) == item)
                {
                    stored++;
                }
            }
        }
        finally
        {
            await CloseAction.CloseNpcDialogAsync(bot).ConfigureAwait(false);
        }

        bot.Logger.LogDebug("Bot '{Name}' put {Count} item(s) into the vault.", bot.Name, stored);
        if (stored == 0)
        {
            return;
        }

        try
        {
            await bot.SaveProgressAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            bot.Logger.LogWarning(ex, "Couldn't save bot '{Name}' right after using the vault; the periodic save will retry.", bot.Name);
        }
    }

    /// <summary>
    /// Updates <see cref="BotPlayer.IsStorageFull"/>. It has to run inside the MU Helper tick, so that the
    /// storages don't change meanwhile.
    /// </summary>
    /// <param name="bot">The bot.</param>
    public static void UpdateStorageState(BotPlayer bot)
    {
        var wasFull = bot.IsStorageFull;
        bot.IsStorageFull = bot is { IsExtraAccount: true, Inventory: { } inventory, Account: { } account }
                            && BotFeaturePlugIn.GetConfiguration(bot.GameContext) is { } configuration
                            && inventory.FreeSlots.Count() < FullBackpackFreeSlots
                            && !inventory.Items.Any(item => item.ItemSlot >= InventoryConstants.EquippableSlotsCount && MaySell(bot, item))
                            && !CanStoreAny(account, GetStorableItems(bot, inventory, configuration), configuration);
        if (bot.IsStorageFull && !wasFull)
        {
            bot.Logger.LogWarning("The storage of the extra account '{LoginName}' is full, so its bot '{Name}' can't collect more items.", bot.ExtraAccountLoginName, bot.Name);
        }
    }

    /// <summary>
    /// Determines whether the storage of an account is full, before its character enters the game.
    /// </summary>
    /// <param name="account">The account.</param>
    /// <param name="character">The character which the bot would play.</param>
    /// <param name="configuration">The configuration.</param>
    /// <returns><c>True</c>, if neither the backpack nor the vault can take more items.</returns>
    public static bool IsFull(Account account, Character character, BotConfiguration configuration)
    {
        if (character.Inventory is not { } inventory)
        {
            return false;
        }

        var inventorySize = InventoryConstants.GetInventorySize(character.InventoryExtensions);
        var backpack = inventory.Items
            .Where(item => item.Definition is not null
                           && item.ItemSlot >= InventoryConstants.EquippableSlotsCount
                           && item.ItemSlot < inventorySize)
            .ToList();
        var usedSlots = backpack.Sum(item => item.Definition!.Width * item.Definition.Height);
        return inventorySize - InventoryConstants.EquippableSlotsCount - usedSlots < FullBackpackFreeSlots
               && !CanStoreAny(account, GetStorableItems(backpack, configuration), configuration);
    }

    private static bool IsVaultKeeper(NonPlayerCharacter npc) => npc.Definition.NpcWindow == NpcWindow.VaultStorage;

    private static bool CanStoreAny(Account account, IEnumerable<Item> items, BotConfiguration configuration)
        => configuration.ExtraAccountsUseVault && items.Any(item => FindVaultSlot(account, item) is not null);

    /// <summary>
    /// Gets the items of the backpack which the bot doesn't need itself: not the gear which it's about to put on,
    /// and not the loot which it's going to sell.
    /// </summary>
    private static List<Item> GetStorableItems(BotPlayer bot, IStorage inventory, BotConfiguration configuration)
    {
        var backpack = inventory.Items.Where(item => item.ItemSlot >= InventoryConstants.EquippableSlotsCount);
        return GetStorableItems(backpack, configuration)
            .Where(item => !BotEquipmentHandler.IsUpgradeFor(bot, item) && !MaySell(bot, item))
            .ToList();
    }

    private static List<Item> GetStorableItems(IEnumerable<Item> backpack, BotConfiguration configuration)
    {
        var jewelStock = configuration.ExtraAccountsUseJewels ? configuration.GetEffectiveJewelStockPerKind() : 0;
        var keptJewels = new Dictionary<ItemIdentifier, int>();
        var result = new List<Item>();
        foreach (var item in backpack)
        {
            if (item.Definition is not { IsAmmunition: false, IsStorable: true } definition)
            {
                continue;
            }

            var identifier = new ItemIdentifier(definition.Number, definition.Group);
            if (HealingHandler.HealthPotionPriority.Contains(identifier)
                || HealingHandler.ManaPotionPriority.Contains(identifier))
            {
                continue;
            }

            if (BotJewelHandler.UsableJewels.Contains(identifier)
                && keptJewels.GetValueOrDefault(identifier) is var kept
                && kept < jewelStock)
            {
                keptJewels[identifier] = kept + 1;
                continue;
            }

            result.Add(item);
        }

        return result;
    }

    /// <summary>
    /// Finds a free slot in the vault of the account.
    /// </summary>
    /// <remarks>
    /// <see cref="IStorage.CheckInvSpace"/> doesn't know the boundary between the vault and its extension. The
    /// client shows them separately, so an item must not lie across it.
    /// </remarks>
    private static byte? FindVaultSlot(Account account, Item item)
    {
        var rows = InventoryConstants.WarehouseRows * (account.IsVaultExtended ? 2 : 1);
        var usedSlots = new bool[rows, InventoryConstants.RowSize];
        foreach (var storedItem in account.Vault?.Items ?? [])
        {
            var firstRow = storedItem.ItemSlot / InventoryConstants.RowSize;
            var firstColumn = storedItem.ItemSlot % InventoryConstants.RowSize;
            for (var row = firstRow; row < Math.Min(rows, firstRow + (storedItem.Definition?.Height ?? 1)); row++)
            {
                for (var column = firstColumn; column < Math.Min(InventoryConstants.RowSize, firstColumn + (storedItem.Definition?.Width ?? 1)); column++)
                {
                    usedSlots[row, column] = true;
                }
            }
        }

        var width = item.Definition!.Width;
        var height = item.Definition.Height;
        for (var row = 0; row <= rows - height; row++)
        {
            if (row / InventoryConstants.WarehouseRows != (row + height - 1) / InventoryConstants.WarehouseRows)
            {
                continue;
            }

            for (var column = 0; column <= InventoryConstants.RowSize - width; column++)
            {
                if (IsFree(row, column))
                {
                    return (byte)((row * InventoryConstants.RowSize) + column);
                }
            }
        }

        return null;

        bool IsFree(int firstRow, int firstColumn)
        {
            for (var row = firstRow; row < firstRow + height; row++)
            {
                for (var column = firstColumn; column < firstColumn + width; column++)
                {
                    if (usedSlots[row, column])
                    {
                        return false;
                    }
                }
            }

            return true;
        }
    }
}
