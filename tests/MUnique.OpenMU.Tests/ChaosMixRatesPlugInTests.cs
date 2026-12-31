// <copyright file="ChaosMixRatesPlugInTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Globalization;
using System.Reflection;
using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.ItemCrafting;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlayerActions.Craftings;
using MUnique.OpenMU.GameLogic.PlayerActions.Items;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.Properties;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests for the <see cref="ChaosMixRatesPlugIn"/>.
/// </summary>
[TestFixture]
public class ChaosMixRatesPlugInTests
{
    private const int ChaosWeaponMix = 1;
    private const int DinorantMix = 5;
    private const int SecondWingsMix = 7;
    private const int FirstWingsMix = 11;
    private const int CapeMix = 24;
    private const int ThirdWingsMix = 39;

    private GameConfiguration _gameConfiguration = null!;

    /// <summary>
    /// Initializes the season 6 configuration data, so that the tests run with the real mixes and items.
    /// </summary>
    [OneTimeSetUp]
    public async ValueTask SetupAsync()
    {
        var contextProvider = new InMemoryPersistenceContextProvider();
        await new DataInitialization(contextProvider, new NullLoggerFactory()).CreateInitialDataAsync(0, false).ConfigureAwait(false);
        this._gameConfiguration = (await contextProvider.CreateNewConfigurationContext().GetAsync<GameConfiguration>().ConfigureAwait(false)).First();
    }

    /// <summary>
    /// Tests that the plugin has to be activated by the server owner.
    /// </summary>
    [Test]
    public void IsDisabledByDefault()
    {
        Assert.That(new ChaosMixRatesPlugIn(), Is.InstanceOf<IDisabledByDefault>());
    }

    /// <summary>
    /// Tests that the default configuration has the same rates as the built-in formulas,
    /// so that activating the plugin alone doesn't change the game balance.
    /// <see cref="Rand.NextRandomBool(int)"/> succeeds for one percent more than its parameter.
    /// </summary>
    /// <param name="successRate">The success rate of the mix.</param>
    [TestCase(0)]
    [TestCase(50)]
    [TestCase(100)]
    public void DefaultsMatchBuiltInRates(byte successRate)
    {
        var configuration = new ChaosMixRatesPlugInConfiguration();
        var bonus = successRate / 5;

        foreach (var chances in new[] { configuration.GetChaosWeaponChances(successRate), configuration.GetFirstWingsChances(successRate) })
        {
            Assert.That(chances.Luck, Is.EqualTo(bonus + 4 + 1).Within(0.01));
            Assert.That(chances.Option4, Is.EqualTo((bonus + 12 + 1) / 3.0).Within(0.01));
            Assert.That(chances.Option8, Is.EqualTo((bonus + 8 + 1) / 3.0).Within(0.01));
            Assert.That(chances.Option12, Is.EqualTo((bonus + 4 + 1) / 3.0).Within(0.01));
        }

        Assert.That(configuration.GetChaosWeaponChances(successRate).Skill, Is.EqualTo(bonus + 6 + 1).Within(0.01));

        var secondWings = configuration.GetSecondWingsChances();
        Assert.That(secondWings.Option4, Is.EqualTo(21 / 3.0).Within(0.01));
        Assert.That(secondWings.Option8, Is.EqualTo(11 / 3.0).Within(0.01));
        Assert.That(secondWings.Option12, Is.EqualTo(5 / 3.0).Within(0.01));

        var thirdWings = configuration.GetThirdWingsChances();
        Assert.That(thirdWings.Option4, Is.EqualTo(13 / 4.0).Within(0.01));
        Assert.That(thirdWings.Option8, Is.EqualTo(7 / 4.0).Within(0.01));
        Assert.That(thirdWings.Option12, Is.EqualTo(4 / 4.0).Within(0.01));
    }

    /// <summary>
    /// Tests that each option level gets exactly its share of the possible random values.
    /// </summary>
    /// <param name="roll">The random value.</param>
    /// <param name="expectedLevel">The expected option level.</param>
    [TestCase(0, 3)]
    [TestCase(4.99, 3)]
    [TestCase(5, 2)]
    [TestCase(14.99, 2)]
    [TestCase(15, 1)]
    [TestCase(34.99, 1)]
    [TestCase(35, 0)]
    [TestCase(99.99, 0)]
    public void OptionLevelFollowsTheChances(double roll, int expectedLevel)
    {
        Assert.That(new ChaosMixChances(0, 0, 20, 10, 5).GetOptionLevel(roll), Is.EqualTo(expectedLevel));
    }

    /// <summary>
    /// Tests that chances of 100 percent always add the line, for each mix which uses the rates.
    /// </summary>
    /// <param name="mixNumber">The number of the mix.</param>
    /// <param name="optionLevel">The option level which gets the chance of 100 percent.</param>
    [TestCase(ChaosWeaponMix, 1)]
    [TestCase(ChaosWeaponMix, 2)]
    [TestCase(ChaosWeaponMix, 3)]
    [TestCase(FirstWingsMix, 1)]
    [TestCase(FirstWingsMix, 2)]
    [TestCase(FirstWingsMix, 3)]
    [TestCase(SecondWingsMix, 1)]
    [TestCase(SecondWingsMix, 2)]
    [TestCase(SecondWingsMix, 3)]
    [TestCase(CapeMix, 1)]
    [TestCase(CapeMix, 2)]
    [TestCase(CapeMix, 3)]
    [TestCase(ThirdWingsMix, 1)]
    [TestCase(ThirdWingsMix, 2)]
    [TestCase(ThirdWingsMix, 3)]
    public async Task FullChanceAlwaysAddsTheLineAsync(int mixNumber, int optionLevel)
    {
        var configuration = CreateConfiguration(0);
        var suffix = $"Option{optionLevel * 4}Chance";
        foreach (var property in GetRateProperties().Where(p => p.Name.EndsWith(suffix) || p.Name.EndsWith("LuckChance") || p.Name.EndsWith("SkillChance")))
        {
            property.SetValue(configuration, 100.0);
        }

        var items = await this.CreateItemsAsync(mixNumber, 0, 40, configuration).ConfigureAwait(false);

        Assert.That(items.Select(GetOptionLevel), Is.All.EqualTo(optionLevel));
        if (mixNumber is ChaosWeaponMix or FirstWingsMix)
        {
            Assert.That(items.All(HasLuck), Is.True);
        }

        if (mixNumber == ChaosWeaponMix)
        {
            // The staff has no skill.
            Assert.That(items.All(i => i.HasSkill == (i.Definition!.Skill is not null)), Is.True);
        }
    }

    /// <summary>
    /// Tests that chances of 0 percent never add the line, for each mix which uses the rates.
    /// </summary>
    /// <param name="mixNumber">The number of the mix.</param>
    [TestCase(ChaosWeaponMix)]
    [TestCase(FirstWingsMix)]
    [TestCase(SecondWingsMix)]
    [TestCase(CapeMix)]
    [TestCase(ThirdWingsMix)]
    [TestCase(DinorantMix)]
    public async Task ZeroChanceNeverAddsTheLineAsync(int mixNumber)
    {
        var items = await this.CreateItemsAsync(mixNumber, 100, 300, CreateConfiguration(0)).ConfigureAwait(false);

        Assert.That(items.Select(GetOptionLevel), Is.All.EqualTo(0));
        Assert.That(items.Any(i => i.ItemOptions.Any(o => o.ItemOption!.OptionType == ItemOptionTypes.Option)), Is.False);
        if (mixNumber is ChaosWeaponMix or FirstWingsMix)
        {
            Assert.That(items.Any(HasLuck), Is.False);
            Assert.That(items.Any(i => i.HasSkill), Is.False);
        }
    }

    /// <summary>
    /// Tests that chaos weapons and first level wings have independent settings, although they share the same handler.
    /// </summary>
    [Test]
    public async Task ChaosWeaponsAndFirstWingsAreIndependentAsync()
    {
        var configuration = CreateConfiguration(0);
        configuration.ChaosWeaponLuckChance = 100;

        var weapons = await this.CreateItemsAsync(ChaosWeaponMix, 100, 40, configuration).ConfigureAwait(false);
        var wings = await this.CreateItemsAsync(FirstWingsMix, 100, 40, configuration).ConfigureAwait(false);

        Assert.That(weapons.All(HasLuck), Is.True);
        Assert.That(wings.Any(HasLuck), Is.False);
    }

    /// <summary>
    /// Tests that the bonus depends on the success rate of the mix.
    /// </summary>
    /// <param name="successRate">The success rate.</param>
    /// <param name="expected">If set to <c>true</c>, all weapons should have the lines, otherwise none.</param>
    [TestCase(0, false)]
    [TestCase(100, true)]
    public async Task BonusDependsOnTheSuccessRateAsync(byte successRate, bool expected)
    {
        var configuration = CreateConfiguration(0);
        configuration.ChaosWeaponSuccessRateBonus = 100;

        var items = await this.CreateItemsAsync(ChaosWeaponMix, successRate, 40, configuration).ConfigureAwait(false);

        Assert.That(items.Select(HasLuck), Is.All.EqualTo(expected));
        Assert.That(items.Where(i => i.Definition!.Skill is not null).Select(i => i.HasSkill), Is.All.EqualTo(expected));
        Assert.That(items.Select(i => GetOptionLevel(i) > 0), Is.All.EqualTo(expected));
    }

    /// <summary>
    /// Tests that the options of a Dinorant follow the configured chances.
    /// </summary>
    /// <param name="secondOptionChance">The chance of the second option.</param>
    /// <param name="expectedMaximum">The expected highest number of options.</param>
    [TestCase(0, 1)]
    [TestCase(100, 2)]
    public async Task DinorantOptionsFollowTheChancesAsync(double secondOptionChance, int expectedMaximum)
    {
        var configuration = CreateConfiguration(0);
        configuration.DinorantOptionChance = 100;
        configuration.DinorantSecondOptionChance = secondOptionChance;

        var items = await this.CreateItemsAsync(DinorantMix, 100, 100, configuration).ConfigureAwait(false);

        Assert.That(items.Min(i => i.ItemOptions.Count), Is.EqualTo(1));
        Assert.That(items.Max(i => i.ItemOptions.Count), Is.EqualTo(expectedMaximum));
    }

    /// <summary>
    /// Tests that the built-in rates still apply when the plugin isn't active, and that the default configuration results in the same rates.
    /// The tolerance is more than six times the standard deviation, so that the test is reliable.
    /// </summary>
    /// <param name="isActive">If set to <c>true</c>, the plugin is active with its default configuration.</param>
    [TestCase(false)]
    [TestCase(true)]
    public async Task ChaosWeaponRatesAreUnchangedByDefaultAsync(bool isActive)
    {
        const int count = 5000;
        const double tolerance = 4.5;
        var items = await this.CreateItemsAsync(ChaosWeaponMix, 100, count, isActive ? new ChaosMixRatesPlugInConfiguration() : null).ConfigureAwait(false);

        double Percent(Func<Item, bool> predicate) => 100.0 * items.Count(predicate) / count;
        Assert.That(Percent(HasLuck), Is.EqualTo(25).Within(tolerance));
        Assert.That(100.0 * items.Count(i => i.HasSkill) / items.Count(i => i.Definition!.Skill is not null), Is.EqualTo(27).Within(tolerance));
        Assert.That(Percent(i => GetOptionLevel(i) == 1), Is.EqualTo(11).Within(tolerance));
        Assert.That(Percent(i => GetOptionLevel(i) == 2), Is.EqualTo(9.67).Within(tolerance));
        Assert.That(Percent(i => GetOptionLevel(i) == 3), Is.EqualTo(8.33).Within(tolerance));
    }

    /// <summary>
    /// Tests that every setting has a caption and a description in each language.
    /// </summary>
    /// <param name="culture">The culture.</param>
    [TestCase("")]
    [TestCase("de")]
    [TestCase("zh-CN")]
    public void SettingsHaveCaptions(string culture)
    {
        var resourceSet = PlugInResources.ResourceManager.GetResourceSet(CultureInfo.GetCultureInfo(culture), true, false);
        Assert.That(resourceSet, Is.Not.Null);
        foreach (var property in GetRateProperties())
        {
            var prefix = $"{nameof(ChaosMixRatesPlugInConfiguration)}_{property.Name}";
            Assert.That(resourceSet!.GetString($"{prefix}_Name"), Is.Not.Null.And.Not.Empty);
            Assert.That(resourceSet.GetString($"{prefix}_Description"), Is.Not.Null.And.Not.Empty);
        }
    }

    private static IEnumerable<PropertyInfo> GetRateProperties()
        => typeof(ChaosMixRatesPlugInConfiguration).GetProperties().Where(p => p.PropertyType == typeof(double));

    private static ChaosMixRatesPlugInConfiguration CreateConfiguration(double value)
    {
        var configuration = new ChaosMixRatesPlugInConfiguration();
        foreach (var property in GetRateProperties())
        {
            property.SetValue(configuration, value);
        }

        return configuration;
    }

    private static bool HasLuck(Item item) => item.ItemOptions.Any(o => o.ItemOption!.OptionType == ItemOptionTypes.Luck);

    private static int GetOptionLevel(Item item)
        => item.ItemOptions.SingleOrDefault(o => o.ItemOption!.OptionType == ItemOptionTypes.Option)?.Level ?? 0;

    private async Task<List<Item>> CreateItemsAsync(int mixNumber, byte successRate, int count, ChaosMixRatesPlugInConfiguration? configuration)
    {
        var gameContext = GameContextTestHelper.CreateGameContext(
        [
            new PlugInConfiguration { TypeId = typeof(ChaosMixRatesPlugIn).GUID, IsActive = configuration is not null },
        ]);
        if (gameContext.FeaturePlugIns.GetPlugIn<ChaosMixRatesPlugIn>() is { } plugIn)
        {
            plugIn.Configuration = configuration;
        }

        Assert.That(ChaosMixRatesPlugIn.GetActiveRates(gameContext), Is.SameAs(configuration));

        var player = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        await using var disposePlayer = player.ConfigureAwait(false);
        var settings = this._gameConfiguration.Monsters.SelectMany(m => m.ItemCraftings).First(c => c.Number == mixNumber).SimpleCraftingSettings!;
        ICreateItems handler = mixNumber switch
        {
            ChaosWeaponMix or FirstWingsMix => new TestFirstWingsCrafting(settings),
            SecondWingsMix or CapeMix => new TestSecondWingsCrafting(settings),
            ThirdWingsMix => new TestThirdWingsCrafting(settings),
            DinorantMix => new TestDinorantCrafting(settings),
            _ => throw new ArgumentOutOfRangeException(nameof(mixNumber)),
        };

        var result = new List<Item>(count);
        while (result.Count < count)
        {
            var items = await handler.CreateItemsAsync(player, successRate).ConfigureAwait(false);
            Assert.That(items, Is.Not.Empty);
            result.AddRange(items);
            foreach (var item in items)
            {
                await player.TemporaryStorage!.RemoveItemAsync(item).ConfigureAwait(false);
            }
        }

        return result;
    }

    private interface ICreateItems
    {
        ValueTask<List<Item>> CreateItemsAsync(Player player, byte successRate);
    }

    private sealed class TestFirstWingsCrafting(SimpleCraftingSettings settings) : ChaosWeaponAndFirstWingsCrafting(settings), ICreateItems
    {
        public ValueTask<List<Item>> CreateItemsAsync(Player player, byte successRate) => this.CreateOrModifyResultItemsAsync([], player, 0, successRate);
    }

    private sealed class TestSecondWingsCrafting(SimpleCraftingSettings settings) : SecondWingsCrafting(settings), ICreateItems
    {
        public ValueTask<List<Item>> CreateItemsAsync(Player player, byte successRate) => this.CreateOrModifyResultItemsAsync([], player, 0, successRate);
    }

    private sealed class TestThirdWingsCrafting(SimpleCraftingSettings settings) : ThirdWingsCrafting(settings), ICreateItems
    {
        public ValueTask<List<Item>> CreateItemsAsync(Player player, byte successRate) => this.CreateOrModifyResultItemsAsync([], player, 0, successRate);
    }

    private sealed class TestDinorantCrafting(SimpleCraftingSettings settings) : DinorantCrafting(settings), ICreateItems
    {
        public ValueTask<List<Item>> CreateItemsAsync(Player player, byte successRate) => this.CreateOrModifyResultItemsAsync([], player, 0, successRate);
    }
}
