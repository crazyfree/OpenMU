// <copyright file="IllusionTempleScrollStorageUpdateTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Tests;

using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.Persistence.Initialization.Updates;

/// <summary>
/// Tests existing inventory layouts when Scrolls of Blood grow to 2x2.
/// </summary>
[TestFixture]
public class IllusionTempleScrollStorageUpdateTests
{
    /// <summary>
    /// A ticket next to other items moves to a free rectangle in its own inventory or its account's vault.
    /// </summary>
    /// <param name="inventoryIsFull">Whether to leave all inventory slots occupied.</param>
    [TestCase(false)]
    [TestCase(true)]
    public async Task UpdateRepositionsExistingTicketAsync(bool inventoryIsFull)
    {
        var provider = new InMemoryPersistenceContextProvider();
        using var context = provider.CreateNewContext();
        var (configuration, account, inventory, ticket) = await CreateExistingInventoryAsync(context, inventoryIsFull).ConfigureAwait(false);
        var update = new FixIllusionTempleScrollItemsUpdatePlugIn();

        await update.ApplyUpdateAsync(context, configuration).ConfigureAwait(false);
        await update.ApplyUpdateAsync(context, configuration).ConfigureAwait(false);

        var destination = inventoryIsFull ? account.Vault! : inventory;
        Assert.That(destination.Items.Single(item => item.Definition?.Number == 51), Is.SameAs(ticket));
        Assert.That(inventory.Items.Contains(ticket), Is.EqualTo(!inventoryIsFull));
        Assert.That((ticket.Definition!.Width, ticket.Definition.Height, ticket.Level), Is.EqualTo(((byte)2, (byte)2, (byte)4)));
        Assert.That(ticket.ItemSlot, Is.EqualTo(inventoryIsFull ? 0 : 13));
        Assert.DoesNotThrow(() => new Storage(InventoryConstants.GetInventorySize(0), InventoryConstants.EquippableSlotsCount, 0, inventory));
        Assert.DoesNotThrow(() => new Storage(InventoryConstants.WarehouseSize, account.Vault!));
    }

    /// <summary>
    /// A full inventory and vault abort the resize before changing the items.
    /// </summary>
    [Test]
    public async Task FullInventoryAndVaultBlockResizeAsync()
    {
        var provider = new InMemoryPersistenceContextProvider();
        using var context = provider.CreateNewContext();
        var (configuration, account, inventory, ticket) = await CreateExistingInventoryAsync(context, true).ConfigureAwait(false);
        var vault = new Storage(InventoryConstants.WarehouseSize, account.Vault!);
        await FillAsync(context, vault).ConfigureAwait(false);

        var exception = Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await new FixIllusionTempleScrollItemsUpdatePlugIn().ApplyUpdateAsync(context, configuration).ConfigureAwait(false));

        Assert.That(exception!.Message, Does.Contain("FullInventory").And.Contain("test-account"));
        Assert.That(inventory.Items, Does.Contain(ticket));
        Assert.That(account.Vault!.Items, Does.Not.Contain(ticket));
        Assert.That((ticket.Definition!.Width, ticket.ItemSlot), Is.EqualTo(((byte)1, (byte)19)));
    }

    private static async Task<(GameConfiguration, Account, ItemStorage, Item)> CreateExistingInventoryAsync(IContext context, bool fillInventory)
    {
        var configuration = context.CreateNew<GameConfiguration>();
        var definition = context.CreateNew<ItemDefinition>();
        definition.Group = 13;
        definition.Number = 51;
        definition.Width = 1;
        definition.Height = 2;
        configuration.Items.Add(definition);
        var account = context.CreateNew<Account>();
        account.LoginName = "test-account";
        account.Vault = context.CreateNew<ItemStorage>();
        var character = context.CreateNew<Character>();
        character.Name = "FullInventory";
        account.Characters.Add(character);
        var inventory = context.CreateNew<ItemStorage>();
        character.Inventory = inventory;
        var storage = new Storage(InventoryConstants.GetInventorySize(0), InventoryConstants.EquippableSlotsCount, 0, inventory);
        var ticket = context.CreateNew<Item>();
        ticket.Definition = definition;
        ticket.Level = 4;
        Assert.That(await storage.AddItemAsync(19, ticket).ConfigureAwait(false), Is.True);
        if (fillInventory)
        {
            await FillAsync(context, storage).ConfigureAwait(false);
        }
        else
        {
            var blocker = context.CreateNew<Item>();
            blocker.Definition = CreateFillerDefinition(context);
            Assert.That(await storage.AddItemAsync(12, blocker).ConfigureAwait(false), Is.True);
        }

        return (configuration, account, inventory, ticket);
    }

    private static async Task FillAsync(IContext context, Storage storage)
    {
        var definition = CreateFillerDefinition(context);
        foreach (var slot in storage.FreeSlots.ToArray())
        {
            var filler = context.CreateNew<Item>();
            filler.Definition = definition;
            Assert.That(await storage.AddItemAsync(slot, filler).ConfigureAwait(false), Is.True);
        }
    }

    private static ItemDefinition CreateFillerDefinition(IContext context)
    {
        var definition = context.CreateNew<ItemDefinition>();
        definition.Width = 1;
        definition.Height = 1;
        return definition;
    }
}
