// <copyright file="IllusionTempleScrollStorageUpdate.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic;
using static MUnique.OpenMU.DataModel.InventoryConstants;

/// <summary>
/// Plans placements for existing Scrolls of Blood before their definition grows from 1x2 to 2x2.
/// </summary>
internal sealed class IllusionTempleScrollStorageUpdate
{
    private static readonly ItemDefinition TicketSize = new() { Width = 2, Height = 2 };
    private static readonly ItemDefinition CovenantSize = new() { Width = 1, Height = 2 };

    private readonly List<(Item Item, ItemStorage Source, Layout Destination, byte Slot)> _moves = new();
    private readonly HashSet<string> _blockedStorages = new();

    /// <summary>
    /// Plans all moves before changing persisted items, then applies them in the update's context.
    /// </summary>
    /// <param name="context">The update's persistence context.</param>
    /// <param name="gameConfiguration">The game configuration being updated.</param>
    public async ValueTask RepositionTicketsAsync(IContext context, GameConfiguration gameConfiguration)
    {
        foreach (var account in await context.GetAsync<Account>().ConfigureAwait(false))
        {
            this.PlanAccount(account);
        }

        foreach (var npc in gameConfiguration.Monsters.Where(npc => HasTicket(npc.MerchantStore)).DistinctBy(npc => npc.MerchantStore))
        {
            var store = npc.MerchantStore!;
            var layout = new Layout(WarehouseSize, 0, _ => store);
            var owner = $"NPC shop {npc.Number}";
            if (this.PlanStorage(store, [layout], owner).Count > 0)
            {
                this._blockedStorages.Add(owner);
            }
        }

        if (this._blockedStorages.Count > 0)
        {
            throw new InvalidOperationException(
                $"Scroll of Blood resize would leave items without space in: {string.Join(", ", this._blockedStorages)}. "
                + "Free space in those inventories or vaults before applying the update.");
        }

        foreach (var (item, source, destination, slot) in this._moves)
        {
            var target = destination.GetStorage(context);
            if (!ReferenceEquals(source, target))
            {
                source.Items.Remove(item);
                target.Items.Add(item);
            }

            item.ItemSlot = slot;
        }
    }

    private static bool IsTicket(Item item) => item.Definition is { Group: 13, Number: 51 };

    private static bool HasTicket(ItemStorage? storage) => storage?.Items.Any(IsTicket) is true;

    private static ItemDefinition GetTargetDefinition(Item item)
        => item.Definition is { Group: 13, Number: 50 } ? CovenantSize : item.Definition!;

    private static IEnumerable<Layout> CreateInventoryLayouts(Character character, ItemStorage inventory)
    {
        yield return new Layout(InventoryRows * RowSize, EquippableSlotsCount, _ => inventory);
        var extensionSize = RowsOfOneExtension * RowSize;
        for (var index = 0; index < Math.Min(character.InventoryExtensions, MaximumNumberOfExtensions); index++)
        {
            yield return new Layout(extensionSize, FirstExtensionItemSlotIndex + (index * extensionSize), _ => inventory);
        }

        yield return new Layout(StoreSize, FirstStoreItemSlotIndex, _ => inventory);
    }

    private void PlanAccount(Account account)
    {
        var pending = new List<(Item Item, ItemStorage Inventory, string CharacterName)>();
        foreach (var character in account.Characters.Where(character => HasTicket(character.Inventory)))
        {
            var inventory = character.Inventory!;
            var layouts = CreateInventoryLayouts(character, inventory).ToArray();
            pending.AddRange(this.PlanStorage(inventory, layouts, $"inventory of '{character.Name}'")
                .Select(item => (item, inventory, character.Name)));
        }

        var vault = account.Vault;
        if (pending.Count == 0 && !HasTicket(vault))
        {
            return;
        }

        var vaultLayout = new Layout(
            account.IsVaultExtended ? 2 * WarehouseSize : WarehouseSize,
            0,
            context => account.Vault ??= context.CreateNew<ItemStorage>());
        var vaultOwner = $"vault of '{account.LoginName}'";
        if (vault is not null && this.PlanStorage(vault, [vaultLayout], vaultOwner).Count > 0)
        {
            this._blockedStorages.Add(vaultOwner);
            return;
        }

        foreach (var (item, inventory, characterName) in pending)
        {
            if (vaultLayout.PlaceInAnySlot(TicketSize) is { } slot)
            {
                this._moves.Add((item, inventory, vaultLayout, slot));
            }
            else
            {
                this._blockedStorages.Add($"inventory of '{characterName}' (vault of '{account.LoginName}' also has no room)");
            }
        }
    }

    private List<Item> PlanStorage(ItemStorage source, IReadOnlyList<Layout> layouts, string owner)
    {
        var tickets = new List<Item>();
        foreach (var item in source.Items.Where(item => item.Definition is not null).OrderBy(item => item.ItemSlot))
        {
            if (IsTicket(item))
            {
                tickets.Add(item);
            }
            else if (layouts.FirstOrDefault(layout => layout.ContainsSlot(item.ItemSlot)) is { } layout
                     && !layout.PlaceAt(GetTargetDefinition(item), item.ItemSlot))
            {
                this._blockedStorages.Add($"{owner} (existing items overlap or exceed the storage bounds)");
                return [];
            }
        }

        // Reserve existing 2x2 positions before looking for a new home for the other tickets.
        var remaining = tickets.Where(ticket =>
            layouts.FirstOrDefault(layout => layout.ContainsSlot(ticket.ItemSlot)) is not { } layout
            || !layout.PlaceAt(TicketSize, ticket.ItemSlot)).ToList();
        var overflow = new List<Item>();
        foreach (var ticket in remaining)
        {
            var original = layouts.FirstOrDefault(layout => layout.ContainsSlot(ticket.ItemSlot));

            // Search the original page first and use other inventory pages for overflow.
            // A ticket from an inventory page is never moved into the personal store.
            var destinations = layouts.Where(layout => layout == original || layout.StartSlot != FirstStoreItemSlotIndex)
                .OrderBy(layout => layout != original);
            var placed = false;
            foreach (var layout in destinations)
            {
                if (layout.PlaceInAnySlot(TicketSize) is { } slot)
                {
                    this._moves.Add((ticket, source, layout, slot));
                    placed = true;
                    break;
                }
            }

            if (!placed)
            {
                overflow.Add(ticket);
            }
        }

        return overflow;
    }

    private sealed class Layout(int size, int startSlot, Func<IContext, ItemStorage> getStorage)
        : Storage(size, 0, startSlot, new BasicModel.ItemStorage())
    {
        public int StartSlot { get; } = startSlot;

        public ItemStorage GetStorage(IContext context) => getStorage(context);

        public bool PlaceAt(ItemDefinition definition, byte slot) =>
            this.AddItemInternal((byte)(slot - this.StartSlot), new Item { Definition = definition });

        public byte? PlaceInAnySlot(ItemDefinition definition)
        {
            var item = new Item { Definition = definition };
            var slot = this.CheckInvSpace(item);
            if (slot is { } freeSlot && this.AddItemInternal((byte)(freeSlot - this.StartSlot), item))
            {
                return freeSlot;
            }

            return null;
        }
    }
}
