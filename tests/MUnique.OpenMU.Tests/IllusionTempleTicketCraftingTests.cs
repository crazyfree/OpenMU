// <copyright file="IllusionTempleTicketCraftingTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.PlayerActions.Craftings;
using MUnique.OpenMU.GameLogic.Views.NPC;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests Illusion Temple crafting with the 2x2 result.
/// </summary>
[TestFixture]
public class IllusionTempleTicketCraftingTests
{
    /// <summary>
    /// Checks that extra items block the mix before payment and that a clean mix delivers the ticket.
    /// </summary>
    /// <param name="cluttered">Whether other items occupy the box.</param>
    [TestCase(true)]
    [TestCase(false)]
    public async ValueTask MixRequiresAnEmptyBoxApartFromTheIngredientsAsync(bool cluttered)
    {
        await using var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var storage = player.TemporaryStorage!;
        var covenant = new BasicModel.ItemDefinition { Id = Guid.NewGuid(), Group = 13, Number = 50, Name = "Illusion Sorcerer Covenant", Width = 1, Height = 2 };
        var oldScroll = new BasicModel.ItemDefinition { Id = Guid.NewGuid(), Group = 13, Number = 49, Name = "Old Scroll", Width = 1, Height = 1 };
        var chaos = new BasicModel.ItemDefinition { Id = Guid.NewGuid(), Group = 12, Number = 15, Name = "Jewel of Chaos", Width = 1, Height = 1 };
        var ticket = new BasicModel.ItemDefinition { Id = Guid.NewGuid(), Group = 13, Number = 51, Name = "Scroll of Blood", Width = 2, Height = 2 };
        var filler = new BasicModel.ItemDefinition { Id = Guid.NewGuid(), Group = 14, Number = 13, Name = "Jewel of Bless", Width = 1, Height = 1 };
        player.GameContext.Configuration.Items.Add(ticket);
        player.Money = 10_000_000;
        player.Attributes!.AddElement(new SimpleElement(30, AggregateType.AddRaw), Stats.CraftingBonusPercentage);

        await AddAsync(0, covenant, 1).ConfigureAwait(false);
        await AddAsync(2, oldScroll, 1).ConfigureAwait(false);
        await AddAsync(4, chaos, 0).ConfigureAwait(false);
        if (cluttered)
        {
            foreach (var slot in storage.FreeSlots.ToArray())
            {
                await AddAsync(slot, filler, 0).ConfigureAwait(false);
            }
        }

        var initialItems = storage.Items.ToArray();
        var result = await new IllusionTempleTicketCrafting().DoMixAsync(player, 0).ConfigureAwait(false);

        if (cluttered)
        {
            Assert.That(result.Result, Is.EqualTo(CraftingResult.TooManyItems));
            Assert.That(player.Money, Is.EqualTo(10_000_000));
            Assert.That(storage.Items, Is.EqualTo(initialItems));
            return;
        }

        Assert.That(result.Result, Is.EqualTo(CraftingResult.Success));
        Assert.That(result.Item?.Definition, Is.SameAs(ticket));
        Assert.That(storage.Items, Does.Contain(result.Item));

        async ValueTask AddAsync(byte slot, BasicModel.ItemDefinition definition, byte level)
        {
            var item = player.PersistenceContext.CreateNew<Item>();
            item.Definition = definition;
            item.Level = level;
            Assert.That(await storage.AddItemAsync(slot, item).ConfigureAwait(false), Is.True);
        }
    }
}
