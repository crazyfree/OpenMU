// <copyright file="ItemOriginPlugInPointsTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Administration;
using MUnique.OpenMU.GameLogic.PlayerActions.Items;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests for what tells plugins how an item came to a player:
/// <see cref="Player.PlayerPickedUpItem"/>, <see cref="IStaffItemCreatedPlugIn"/> and <see cref="IItemCreatedPlugIn"/>.
/// </summary>
[TestFixture]
public class ItemOriginPlugInPointsTest
{
    /// <summary>
    /// The pick up event leads to the new, persistent item of the inventory and to the origin of the drop.
    /// </summary>
    /// <param name="isStaffCreated">If set to <c>true</c>, the item was created by the staff.</param>
    [TestCase(true)]
    [TestCase(false)]
    public async ValueTask PickedUpItemIsReportedOnceAsync(bool isStaffCreated)
    {
        var (player, recorder) = await CreatePlayerAsync().ConfigureAwait(false);
        var pickedUp = new List<DroppedItem>();
        player.PlayerPickedUpItem += args =>
        {
            pickedUp.Add((DroppedItem)args.Item2);
            return ValueTask.CompletedTask;
        };
        var content = new TemporaryItem { Definition = CreateDefinition(), Durability = 1 };
        var drop = new DroppedItem(content, player.Position, player.CurrentMap!, null, null) { IsStaffCreated = isStaffCreated };
        await player.CurrentMap!.AddAsync(drop).ConfigureAwait(false);

        var action = new PickupItemAction();
        await action.PickupItemAsync(player, drop.Id).ConfigureAwait(false);
        await action.PickupItemAsync(player, drop.Id).ConfigureAwait(false);

        var reportedDrop = pickedUp.Single();
        var item = player.Inventory!.GetItem(reportedDrop.Item.ItemSlot);
        Assert.That(item, Is.Not.Null);
        Assert.That(item, Is.SameAs(player.Inventory.Items.Single()));
        Assert.That(item, Is.Not.InstanceOf<TemporaryItem>());
        Assert.That(reportedDrop.IsStaffCreated, Is.EqualTo(isStaffCreated));
        Assert.That(recorder.StaffCreated, Is.Empty);
    }

    /// <summary>
    /// An item which the staff puts into the inventory is reported.
    /// </summary>
    [Test]
    public async ValueTask GivenItemIsReportedAsync()
    {
        var (player, recorder) = await CreatePlayerAsync().ConfigureAwait(false);
        var definition = CreateDefinition();
        definition.Group = 14;
        definition.Number = 13;
        player.GameContext.Configuration.Items.Add(definition);

        var result = await GameMasterActions.GiveItemAsync(player, new ItemSpecification(14, 13)).ConfigureAwait(false);

        Assert.That(result.Succeeded, Is.True, result.Error);
        var (receiver, item) = recorder.StaffCreated.Single();
        Assert.That(receiver, Is.SameAs(player));
        Assert.That(item, Is.SameAs(player.Inventory!.Items.Single()));
    }

    /// <summary>
    /// A crafted item is reported together with the items it was made of.
    /// </summary>
    [Test]
    public async ValueTask CraftedItemIsReportedAsync()
    {
        var (player, recorder) = await CreatePlayerAsync().ConfigureAwait(false);
        var ingredient = new Persistence.BasicModel.Item { Id = Guid.NewGuid(), Definition = CreateDefinition(), Durability = 1 };
        await player.TemporaryStorage!.AddItemAsync(ingredient).ConfigureAwait(false);
        var required = new Persistence.BasicModel.ItemCraftingRequiredItem { MinimumAmount = 1, MaximumAmount = 1, MaximumItemLevel = 15 };
        required.PossibleItems.Add(ingredient.Definition);
        var settings = new Persistence.BasicModel.SimpleCraftingSettings { SuccessPercent = 100, MaximumSuccessPercent = 100 };
        settings.RequiredItems.Add(required);
        settings.ResultItems.Add(new Persistence.BasicModel.ItemCraftingResultItem { ItemDefinition = CreateDefinition() });

        var (result, item) = await new SimpleItemCraftingHandler(settings).DoMixAsync(player, 0).ConfigureAwait(false);

        Assert.That(result, Is.EqualTo(MUnique.OpenMU.GameLogic.Views.NPC.CraftingResult.Success));
        var created = recorder.Created.Single();
        Assert.That(created.Item, Is.SameAs(item));
        Assert.That(created.Origin.Type, Is.EqualTo(ItemOriginType.Crafting));
        Assert.That(created.Origin.SourceItems, Is.EqualTo(new[] { ingredient }));
        Assert.That(recorder.Consumed, Is.EqualTo(new[] { ((Item)ingredient, true) }));
        Assert.That(recorder.Changed, Is.Empty);
    }

    /// <summary>
    /// An upgraded item isn't a new one, so it's reported as changed.
    /// </summary>
    [Test]
    public async ValueTask UpgradedItemIsReportedAsChangedAsync()
    {
        var (player, recorder) = await CreatePlayerAsync().ConfigureAwait(false);
        var upgraded = new Persistence.BasicModel.Item { Id = Guid.NewGuid(), Definition = CreateDefinition(), Durability = 1 };
        await player.TemporaryStorage!.AddItemAsync(upgraded).ConfigureAwait(false);
        var required = new Persistence.BasicModel.ItemCraftingRequiredItem { MinimumAmount = 1, MaximumAmount = 1, MaximumItemLevel = 15, Reference = 1, SuccessResult = DataModel.Configuration.ItemCrafting.MixResult.StaysAsIs };
        required.PossibleItems.Add(upgraded.Definition);
        var settings = new Persistence.BasicModel.SimpleCraftingSettings { SuccessPercent = 100, MaximumSuccessPercent = 100 };
        settings.RequiredItems.Add(required);
        settings.ResultItems.Add(new Persistence.BasicModel.ItemCraftingResultItem { Reference = 1, AddLevel = 1 });

        var (_, item) = await new SimpleItemCraftingHandler(settings).DoMixAsync(player, 0).ConfigureAwait(false);

        Assert.That(item, Is.SameAs(upgraded));
        Assert.That(recorder.Created, Is.Empty);
        Assert.That(recorder.Changed, Is.EqualTo(new[] { ((Item)upgraded, (byte)0, true) }));
        Assert.That(upgraded.Level, Is.EqualTo(1));
    }

    /// <summary>
    /// A failed crafting reports what happened to the items: lost, downgraded, or nothing when they stay as they are.
    /// </summary>
    /// <param name="failResult">The result of the failure for the item.</param>
    /// <param name="isConsumed">If set to <c>true</c>, the item is expected to be lost.</param>
    /// <param name="isChanged">If set to <c>true</c>, the item is expected to be changed.</param>
    [TestCase(DataModel.Configuration.ItemCrafting.MixResult.Disappear, true, false)]
    [TestCase(DataModel.Configuration.ItemCrafting.MixResult.ThirdWingsDowngradedRandom, false, true)]
    [TestCase(DataModel.Configuration.ItemCrafting.MixResult.ChaosWeaponAndFirstWingsDowngradedRandom, false, true)]
    [TestCase(DataModel.Configuration.ItemCrafting.MixResult.StaysAsIs, false, false)]
    public async ValueTask FailedCraftingIsReportedAsync(DataModel.Configuration.ItemCrafting.MixResult failResult, bool isConsumed, bool isChanged)
    {
        var (player, recorder) = await CreatePlayerAsync().ConfigureAwait(false);
        var item = new Persistence.BasicModel.Item { Id = Guid.NewGuid(), Definition = CreateDefinition(), Durability = 1, Level = 9 };
        await player.TemporaryStorage!.AddItemAsync(item).ConfigureAwait(false);
        var required = new Persistence.BasicModel.ItemCraftingRequiredItem { MinimumAmount = 1, MaximumAmount = 1, MaximumItemLevel = 15, FailResult = failResult };
        required.PossibleItems.Add(item.Definition);
        var settings = new Persistence.BasicModel.SimpleCraftingSettings();
        settings.RequiredItems.Add(required);
        settings.ResultItems.Add(new Persistence.BasicModel.ItemCraftingResultItem { ItemDefinition = CreateDefinition() });

        var (result, _) = await new SimpleItemCraftingHandler(settings).DoMixAsync(player, 0).ConfigureAwait(false);

        Assert.That(result, Is.EqualTo(MUnique.OpenMU.GameLogic.Views.NPC.CraftingResult.Failed));
        Assert.That(recorder.Created, Is.Empty);
        Assert.That(recorder.Consumed, Is.EqualTo(isConsumed ? new[] { ((Item)item, false) } : []));
        Assert.That(recorder.Changed, Is.EqualTo(isChanged ? new[] { ((Item)item, (byte)9, false) } : []));
    }

    private static ItemDefinition CreateDefinition()
    {
        return new Persistence.BasicModel.ItemDefinition { Name = "Test Jewel", Width = 1, Height = 1, Durability = 1 };
    }

    private static async ValueTask<(Player Player, Recorder Recorder)> CreatePlayerAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        await player.ClientReadyAfterMapChangeAsync().ConfigureAwait(false);
        var recorder = new Recorder();
        player.GameContext.PlugInManager.RegisterPlugInAtPlugInPoint<IStaffItemCreatedPlugIn>(recorder);
        player.GameContext.PlugInManager.RegisterPlugInAtPlugInPoint<IItemCreatedPlugIn>(recorder);
        player.GameContext.PlugInManager.RegisterPlugInAtPlugInPoint<IItemUsedInCraftingPlugIn>(recorder);
        return (player, recorder);
    }

    /// <summary>
    /// Records the calls of the plugin points.
    /// </summary>
    [Guid("0EA8AF92-7218-4D8A-8710-AC0762EE2E4B")]
    private sealed class Recorder : IStaffItemCreatedPlugIn, IItemCreatedPlugIn, IItemUsedInCraftingPlugIn
    {
        /// <summary>
        /// Gets the reported items of the staff.
        /// </summary>
        public List<(Player Receiver, Item Item)> StaffCreated { get; } = [];

        /// <summary>
        /// Gets the reported new items.
        /// </summary>
        public List<(Player Player, Item Item, ItemOrigin Origin)> Created { get; } = [];

        /// <summary>
        /// Gets the items which a crafting changed.
        /// </summary>
        public List<(Item Item, byte PreviousLevel, bool Success)> Changed { get; } = [];

        /// <summary>
        /// Gets the items which a crafting consumed.
        /// </summary>
        public List<(Item Item, bool Success)> Consumed { get; } = [];

        /// <inheritdoc />
        public void ItemChanged(Player player, Item item, byte previousLevel, bool success) => this.Changed.Add((item, previousLevel, success));

        /// <inheritdoc />
        public void ItemConsumed(Player player, Item item, bool success) => this.Consumed.Add((item, success));

        /// <inheritdoc />
        public void ItemCreated(Player player, Item item, ItemOrigin origin) => this.Created.Add((player, item, origin));

        /// <inheritdoc />
        public void StaffItemCreated(Player receiver, Item item) => this.StaffCreated.Add((receiver, item));
    }
}
