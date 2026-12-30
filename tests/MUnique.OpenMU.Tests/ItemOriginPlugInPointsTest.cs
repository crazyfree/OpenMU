// <copyright file="ItemOriginPlugInPointsTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Administration;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests for the plugin points which tell how an item came to a player:
/// <see cref="IItemPickedUpPlugIn"/> and <see cref="IStaffItemCreatedPlugIn"/>.
/// </summary>
[TestFixture]
public class ItemOriginPlugInPointsTest
{
    /// <summary>
    /// A picked up temporary item is reported with the new, persistent item of the inventory.
    /// </summary>
    /// <param name="isStaffCreated">If set to <c>true</c>, the item was created by the staff.</param>
    [TestCase(true)]
    [TestCase(false)]
    public async ValueTask PickedUpItemIsReportedOnceAsync(bool isStaffCreated)
    {
        var (player, recorder) = await CreatePlayerAsync().ConfigureAwait(false);
        var content = new TemporaryItem { Definition = CreateDefinition(), Durability = 1 };
        var drop = new DroppedItem(content, player.Position, player.CurrentMap!, null, null) { IsStaffCreated = isStaffCreated };
        await player.CurrentMap!.AddAsync(drop).ConfigureAwait(false);

        var (success, _) = await drop.TryPickUpByAsync(player).ConfigureAwait(false);
        await drop.TryPickUpByAsync(player).ConfigureAwait(false);

        Assert.That(success, Is.True);
        var (reportedPlayer, reportedItem, reportedDrop) = recorder.PickedUp.Single();
        Assert.That(reportedPlayer, Is.SameAs(player));
        Assert.That(reportedItem, Is.SameAs(player.Inventory!.Items.Single()));
        Assert.That(reportedItem, Is.Not.InstanceOf<TemporaryItem>());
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
        Assert.That(recorder.PickedUp, Is.Empty);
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
        player.GameContext.PlugInManager.RegisterPlugInAtPlugInPoint<IItemPickedUpPlugIn>(recorder);
        player.GameContext.PlugInManager.RegisterPlugInAtPlugInPoint<IStaffItemCreatedPlugIn>(recorder);
        return (player, recorder);
    }

    /// <summary>
    /// Records the calls of the plugin points.
    /// </summary>
    [Guid("0EA8AF92-7218-4D8A-8710-AC0762EE2E4B")]
    private sealed class Recorder : IItemPickedUpPlugIn, IStaffItemCreatedPlugIn
    {
        /// <summary>
        /// Gets the reported pick ups.
        /// </summary>
        public List<(Player Player, Item Item, DroppedItem Drop)> PickedUp { get; } = [];

        /// <summary>
        /// Gets the reported items of the staff.
        /// </summary>
        public List<(Player Receiver, Item Item)> StaffCreated { get; } = [];

        /// <inheritdoc />
        public void ItemPickedUp(Player player, Item item, DroppedItem droppedItem) => this.PickedUp.Add((player, item, droppedItem));

        /// <inheritdoc />
        public void StaffItemCreated(Player receiver, Item item) => this.StaffCreated.Add((receiver, item));
    }
}
