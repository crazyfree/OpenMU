// <copyright file="ThirdWingsCraftingTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.ItemCrafting;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlayerActions.Craftings;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix;
using MUnique.OpenMU.Persistence.InMemory;

/// <summary>
/// Tests for the <see cref="ThirdWingsCrafting"/>.
/// </summary>
[TestFixture]
public class ThirdWingsCraftingTests
{
    /// <summary>
    /// Tests that all item options of third level wings can be created. They are in one common option definition,
    /// and choosing another one than the first threw an exception, after the ingredients were already destroyed.
    /// </summary>
    [Test]
    public async Task AllItemOptionsCanBeCreatedAsync()
    {
        var contextProvider = new InMemoryPersistenceContextProvider();
        await new DataInitialization(contextProvider, new NullLoggerFactory()).CreateInitialDataAsync(0, false).ConfigureAwait(false);
        var configuration = (await contextProvider.CreateNewConfigurationContext().GetAsync<GameConfiguration>().ConfigureAwait(false)).First();
        var settings = configuration.Monsters.SelectMany(m => m.ItemCraftings).First(c => c.Number == 39).SimpleCraftingSettings!;
        var wing = settings.ResultItems.First().ItemDefinition!;
        var expectedOptions = wing.PossibleItemOptions.SelectMany(o => o.PossibleOptions).Where(o => o.OptionType == ItemOptionTypes.Option).ToList();
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        await using var disposePlayer = player.ConfigureAwait(false);
        var crafting = new TestCrafting(settings);

        var createdOptions = new HashSet<IncreasableItemOption>();
        for (var i = 0; i < 20_000; i++)
        {
            var item = new MUnique.OpenMU.Persistence.BasicModel.Item { Definition = wing };
            crafting.AddOption(item, player);
            createdOptions.UnionWith(item.ItemOptions.Select(o => o.ItemOption!));
        }

        Assert.That(expectedOptions, Has.Count.EqualTo(3));
        Assert.That(createdOptions, Is.EquivalentTo(expectedOptions));
    }

    private sealed class TestCrafting(SimpleCraftingSettings settings) : ThirdWingsCrafting(settings)
    {
        public void AddOption(Item item, Player player) => this.AddRandomItemOption(item, player, 100);
    }
}
