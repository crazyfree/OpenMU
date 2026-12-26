// <copyright file="NewPlayerExperiencePlugInTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.ComponentModel.Design;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests for the <see cref="NewPlayerExperiencePlugIn"/>.
/// </summary>
[TestFixture]
public class NewPlayerExperiencePlugInTests
{
    private const double BaseExperience = 1000;
    private const double Multiplier = 1.5;

    /// <summary>
    /// Tests that only new players on a server without PvP get the bonus.
    /// </summary>
    /// <param name="pvpEnabled">If set to <c>true</c>, PvP is enabled on the server.</param>
    /// <param name="accountAgeInDays">The age of the account in days.</param>
    /// <param name="expectedExperience">The expected experience.</param>
    [TestCase(false, 0, BaseExperience * Multiplier)]
    [TestCase(false, 29.9, BaseExperience * Multiplier)]
    [TestCase(false, 30.1, BaseExperience)]
    [TestCase(true, 0, BaseExperience)]
    [TestCase(true, 30.1, BaseExperience)]
    public async ValueTask BonusDependsOnServerAndAccountAgeAsync(bool pvpEnabled, double accountAgeInDays, double expectedExperience)
    {
        var player = await CreatePlayerAsync(pvpEnabled, accountAgeInDays).ConfigureAwait(false);
        var plugIn = new NewPlayerExperiencePlugIn { Configuration = new() { ExperienceMultiplier = Multiplier } };

        Assert.That(await CalculateAsync(plugIn, player).ConfigureAwait(false), Is.EqualTo(expectedExperience));
    }

    /// <summary>
    /// Tests that the default configuration doesn't change the experience.
    /// </summary>
    [Test]
    public async ValueTask DefaultConfigurationGivesNoBonusAsync()
    {
        var player = await CreatePlayerAsync(false, 0).ConfigureAwait(false);
        var plugIn = new NewPlayerExperiencePlugIn();
        plugIn.Configuration = (NewPlayerExperiencePlugInConfiguration)plugIn.CreateDefaultConfig();

        Assert.That(plugIn, Is.InstanceOf<IDisabledByDefault>());
        Assert.That(await CalculateAsync(plugIn, player).ConfigureAwait(false), Is.EqualTo(BaseExperience));
    }

    /// <summary>
    /// Tests that accounts which registered before the configured date get no bonus.
    /// </summary>
    /// <param name="registeredSinceDaysAgo">The number of days since the configured date.</param>
    /// <param name="expectedExperience">The expected experience.</param>
    [TestCase(6, BaseExperience * Multiplier)]
    [TestCase(4, BaseExperience)]
    public async ValueTask AccountMustBeRegisteredSinceConfiguredDateAsync(int registeredSinceDaysAgo, double expectedExperience)
    {
        var player = await CreatePlayerAsync(false, 5).ConfigureAwait(false);
        var plugIn = new NewPlayerExperiencePlugIn
        {
            Configuration = new() { ExperienceMultiplier = Multiplier, RegisteredSinceUtc = DateTime.UtcNow.AddDays(-registeredSinceDaysAgo) },
        };

        Assert.That(await CalculateAsync(plugIn, player).ConfigureAwait(false), Is.EqualTo(expectedExperience));
    }

    /// <summary>
    /// Tests that bots get no bonus.
    /// </summary>
    [Test]
    public async ValueTask BotGetsNoBonusAsync()
    {
        var player = await CreatePlayerAsync(false, 0).ConfigureAwait(false);
        player.Account!.IsBot = true;
        var plugIn = new NewPlayerExperiencePlugIn { Configuration = new() { ExperienceMultiplier = Multiplier } };

        Assert.That(await CalculateAsync(plugIn, player).ConfigureAwait(false), Is.EqualTo(BaseExperience));
    }

    /// <summary>
    /// Tests that activating the plugin and changing its settings take effect at runtime, the way the
    /// admin panel applies them, without restarting the server.
    /// </summary>
    [Test]
    public async ValueTask ChangedSettingsApplyAtRuntimeAsync()
    {
        var player = await CreatePlayerAsync(false, 0).ConfigureAwait(false);
        var configuration = CreateConfiguration(1.0, false);
        var manager = new PlugInManager([configuration], new NullLoggerFactory(), new ServiceContainer(), null);
        var plugInPoint = manager.GetPlugInPoint<IExperienceCalculationPlugIn>()!;

        // Settings which are changed while the plugin is inactive must be there after the activation.
        ApplyChange(CreateConfiguration(Multiplier, false));
        Assert.That(await CalculateAsync(plugInPoint, player).ConfigureAwait(false), Is.EqualTo(BaseExperience));

        ApplyChange(CreateConfiguration(Multiplier, true));
        Assert.That(await CalculateAsync(plugInPoint, player).ConfigureAwait(false), Is.EqualTo(BaseExperience * Multiplier));

        ApplyChange(CreateConfiguration(2.0, true));
        Assert.That(await CalculateAsync(plugInPoint, player).ConfigureAwait(false), Is.EqualTo(BaseExperience * 2));

        ApplyChange(CreateConfiguration(2.0, false));
        Assert.That(await CalculateAsync(plugInPoint, player).ConfigureAwait(false), Is.EqualTo(BaseExperience));

        void ApplyChange(PlugInConfiguration changed) => manager.ApplyChangedConfiguration(typeof(PlugInConfiguration), changed.TypeId, changed);
    }

    private static PlugInConfiguration CreateConfiguration(double multiplier, bool isActive)
    {
        var configuration = new PlugInConfiguration { TypeId = typeof(NewPlayerExperiencePlugIn).GUID, IsActive = isActive };
        configuration.SetConfiguration(new NewPlayerExperiencePlugInConfiguration { ExperienceMultiplier = multiplier }, null);
        return configuration;
    }

    private static async ValueTask<double> CalculateAsync(IExperienceCalculationPlugIn plugIn, Player player)
    {
        var args = new ExperienceCalculationArgs(Mock.Of<IAttackable>(), false, BaseExperience);
        await plugIn.CalculateExperienceAsync(player, args).ConfigureAwait(false);
        return args.Experience;
    }

    private static async ValueTask<Player> CreatePlayerAsync(bool pvpEnabled, double accountAgeInDays)
    {
        var gameConfiguration = PlayerTestHelper.CreateGameConfiguration();
        var mapInitializer = new MapInitializer(gameConfiguration, new NullLogger<MapInitializer>(), NullDropGenerator.Instance, null);
        var gameContext = new TestGameContext(gameConfiguration, mapInitializer, pvpEnabled);
        mapInitializer.PlugInManager = gameContext.PlugInManager;
        mapInitializer.PathFinderPool = gameContext.PathFinderPool;

        var player = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        player.Account!.RegistrationDate = DateTime.UtcNow.AddDays(-accountAgeInDays);
        return player;
    }

    private sealed class TestGameContext : GameContext
    {
        public TestGameContext(GameConfiguration gameConfiguration, IMapInitializer mapInitializer, bool pvpEnabled)
            : base(
                gameConfiguration,
                new InMemoryPersistenceContextProvider(),
                mapInitializer,
                new NullLoggerFactory(),
                new PlugInManager(null, new NullLoggerFactory(), null, null),
                NullDropGenerator.Instance,
                new ConfigurationChangeMediator())
        {
            this.PvpEnabled = pvpEnabled;
        }

        public override bool PvpEnabled { get; }
    }
}
