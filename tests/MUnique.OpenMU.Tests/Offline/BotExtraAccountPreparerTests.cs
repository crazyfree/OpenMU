// <copyright file="BotExtraAccountPreparerTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests.Offline;

using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.Bots;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;
using Moq;

/// <summary>
/// Tests for the <see cref="BotExtraAccountPreparer"/>, with the data of season 6.
/// </summary>
[TestFixture]
public class BotExtraAccountPreparerTests
{
    private const int StatPoints = 3000;

    private static readonly string[] LoginNames = Enumerable.Range(1, 10).Select(i => $"extra{i}").ToArray();

    private IPersistenceContextProvider _contextProvider = null!;
    private GameContext _gameContext = null!;
    private BotConfiguration _configuration = null!;

    /// <summary>
    /// Sets up a game context with the bot feature and ten accounts without characters.
    /// </summary>
    [SetUp]
    public async ValueTask SetUpAsync()
    {
        this._contextProvider = new InMemoryPersistenceContextProvider();
        await new DataInitialization(this._contextProvider, new NullLoggerFactory()).CreateInitialDataAsync(0, false).ConfigureAwait(false);
        var gameConfiguration = (await this._contextProvider.CreateNewConfigurationContext().GetAsync<GameConfiguration>().ConfigureAwait(false)).First();
        var plugInManager = new PlugInManager([], new NullLoggerFactory(), null, null);
        var mapInitializer = new MapInitializer(gameConfiguration, new NullLogger<MapInitializer>(), NullDropGenerator.Instance, null);
        this._gameContext = new GameContext(gameConfiguration, this._contextProvider, mapInitializer, new NullLoggerFactory(), plugInManager, NullDropGenerator.Instance, new ConfigurationChangeMediator());
        mapInitializer.PlugInManager = this._gameContext.PlugInManager;
        mapInitializer.PathFinderPool = this._gameContext.PathFinderPool;

        this._configuration = new BotConfiguration { PrepareExtraAccounts = true, ProofOfConceptAccounts = string.Join(", ", LoginNames) };
        if (this._gameContext.FeaturePlugIns.GetPlugIn<BotFeaturePlugIn>() is null)
        {
            this._gameContext.FeaturePlugIns.AddPlugIn(new BotFeaturePlugIn(), true);
        }

        this._gameContext.FeaturePlugIns.GetPlugIn<BotFeaturePlugIn>()!.Configuration = this._configuration;

        using var context = this._contextProvider.CreateNewContext();
        foreach (var loginName in LoginNames)
        {
            context.CreateNew<Account>().LoginName = loginName;
        }

        await context.SaveChangesAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Disposes the game context.
    /// </summary>
    [TearDown]
    public async ValueTask TearDownAsync()
    {
        await this._gameContext.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Ten accounts without characters start to play as two parties, with one character of each class.
    /// </summary>
    [Test]
    public async ValueTask TenEmptyAccountsFormTwoBalancedPartiesAsync()
    {
        var manager = new BotManager();
        try
        {
            foreach (var loginName in LoginNames)
            {
                Assert.That(await manager.SpawnExtraAccountAsync(this._gameContext, loginName).ConfigureAwait(false), Is.True);
            }

            await manager.FormExtraAccountPartiesAsync(this._gameContext).ConfigureAwait(false);

            var parties = manager.Bots.GroupBy(b => b.Party).ToList();
            Assert.That(parties, Has.Count.EqualTo(2));
            Assert.That(parties, Has.None.Matches<IGrouping<Party?, BotPlayer>>(p => p.Key is null));
            Assert.That(
                parties.Select(p => p.Select(b => (int)b.SelectedCharacter!.CharacterClass!.Number).Order()),
                Is.All.EqualTo(new[] { 2, 6, 10, 16, 24 }));
            Assert.That(
                manager.Bots.Select(b => b.Name),
                Is.EquivalentTo(new[] { "NgocLan", "ThuyLinh", "ThienLong", "HungDung", "LongVuong", "HacVuong", "BachVan", "MinhTri", "ThietQuyen", "ManhHo" }));
        }
        finally
        {
            await manager.StopAllAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The characters get the configured level and stat points, the buffs of their role, and basic gear.
    /// </summary>
    /// <param name="index">The index of the account, which determines the class.</param>
    /// <param name="mainPoints">The expected points of the main stat.</param>
    /// <param name="buffs">The numbers of the expected buffs.</param>
    [TestCase(0, 1800, new short[] { 26, 27, 28 }, TestName = "PreparedElf")]
    [TestCase(2, 1400, new short[] { 48 }, TestName = "PreparedKnight")]
    [TestCase(3, 1500, new short[] { 64 }, TestName = "PreparedLord")]
    [TestCase(4, 1700, new short[] { 16 }, TestName = "PreparedWizard")]
    [TestCase(5, 1200, new short[] { 266, 267, 268 }, TestName = "PreparedFighter")]
    public async ValueTask PreparesCharacterAsync(int index, int mainPoints, short[] buffs)
    {
        Character character = null!;
        for (var i = 0; i <= index; i++)
        {
            character = (await this.PrepareAsync(LoginNames[i]).ConfigureAwait(false))!;
        }

        var baseStats = new[] { Stats.BaseStrength, Stats.BaseAgility, Stats.BaseVitality, Stats.BaseEnergy, Stats.BaseLeadership };
        var spent = character.Attributes
            .Where(a => baseStats.Contains(a.Definition))
            .Select(a => (int)(a.Value - character.CharacterClass!.StatAttributes.First(s => s.Attribute == a.Definition).BaseValue))
            .ToList();
        Assert.That(spent.Sum(), Is.EqualTo(StatPoints));
        Assert.That(spent.Max(), Is.EqualTo(mainPoints));
        Assert.That(character.LevelUpPoints, Is.Zero);
        Assert.That(character.Inventory!.Money, Is.EqualTo(100_000_000));
        Assert.That(character.Attributes.Single(a => a.Definition == Stats.Level).Value, Is.EqualTo(180));
        Assert.That(character.Experience, Is.EqualTo(this._gameContext.ExperienceTable[180]));

        Assert.That(character.LearnedSkills.Select(s => s.Skill!.Number), Is.SupersetOf(buffs));
        Assert.That(character.LearnedSkills.Select(s => s.Skill!.Number), Is.Unique);
        Assert.That(character.Inventory!.Items.Select(i => (int)i.ItemSlot), Is.SupersetOf(new[] { 3, 4, 6 }));
        Assert.That(character.Inventory.Items.Any(i => i.ItemSlot == InventoryConstants.LeftHandSlot || i.ItemSlot == InventoryConstants.RightHandSlot), Is.True);
        Assert.That(character.Inventory.Items.Select(i => i.ItemSlot), Is.Unique);

        var gear = character.Inventory.Items.Where(i => i.ItemSlot < InventoryConstants.EquippableSlotsCount && !i.Definition!.IsAmmunition).ToList();
        Assert.That(gear.Select(i => i.Level), Is.All.EqualTo(6));
        foreach (var item in gear)
        {
            Assert.That(
                item.ItemOptions.Select(o => (o.ItemOption!.OptionType, o.Level)),
                Is.EquivalentTo(new[] { (ItemOptionTypes.Luck, 0), (ItemOptionTypes.Option, 3) }),
                item.Definition!.Name.ToString());
            Assert.That(item.HasSkill, Is.EqualTo(item.Definition.Skill is not null));
        }
    }

    /// <summary>
    /// A character which is too weak for the better gear gets the basic one.
    /// </summary>
    [Test]
    public async ValueTask WeakCharacterGetsBasicGearAsync()
    {
        this._configuration.ExtraAccountsStatPoints = 0;
        this._configuration.ExtraAccountsStartLevel = 1;

        var character = await this.PrepareAsync("extra1").ConfigureAwait(false);

        Assert.That(character!.CharacterClass!.Number, Is.EqualTo(8));
        Assert.That(character.Inventory!.Items.Single(i => i.ItemSlot == InventoryConstants.RightHandSlot).Definition!.Number, Is.Zero);
        Assert.That(character.Inventory.Items.SelectMany(i => i.ItemOptions), Is.Empty);
        Assert.That(character.Inventory.Items.Select(i => i.ItemSlot), Is.Unique);
    }

    /// <summary>
    /// The bots only play on the configured game server.
    /// </summary>
    /// <param name="serverId">The id of the game server.</param>
    /// <param name="configuredId">The configured id.</param>
    /// <param name="expected">Whether they're expected to play there.</param>
    [TestCase(0, 0, true)]
    [TestCase(1, 0, false)]
    [TestCase(0, 1, false)]
    [TestCase(1, 1, true)]
    public void PlaysOnConfiguredServer(byte serverId, int configuredId, bool expected)
    {
        var server = new Mock<IGameServerContext>();
        server.SetupGet(s => s.Id).Returns(serverId);
        this._configuration.ExtraAccountsServerId = configuredId;

        Assert.That(BotFeaturePlugIn.IsServerOfExtraAccounts(server.Object, this._configuration), Is.EqualTo(expected));
    }

    /// <summary>
    /// When they play on another game server from now on, their bots are stopped and can be started again at once.
    /// </summary>
    [Test]
    public async ValueTask LeavesServerAsync()
    {
        var manager = new BotManager();
        try
        {
            await manager.SpawnExtraAccountAsync(this._gameContext, "extra1").ConfigureAwait(false);

            await manager.StopExtraAccountsAsync(this._gameContext).ConfigureAwait(false);

            Assert.That(manager.BotCount, Is.Zero);
            Assert.That(this._gameContext.OfflinePlayerManager.OfflinePlayers, Is.Empty);
            Assert.That(await manager.SpawnExtraAccountAsync(this._gameContext, "extra1").ConfigureAwait(false), Is.True);
        }
        finally
        {
            await manager.StopAllAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The class of a character which exists already is considered, and the character stays as it is.
    /// </summary>
    [Test]
    public async ValueTask ExistingCharacterIsUntouchedAsync()
    {
        this._configuration.ProofOfConceptAccounts = "extra1, extra2, unknown";
        var first = await this.PrepareAsync("extra1").ConfigureAwait(false);

        Assert.That(first!.CharacterClass!.Number, Is.EqualTo(10));
        Assert.That(await this.PrepareAsync("extra1").ConfigureAwait(false), Is.Null);
        Assert.That((await this.PrepareAsync("extra2").ConfigureAwait(false))!.CharacterClass!.Number, Is.EqualTo(6));

        using var context = this._contextProvider.CreateNewPlayerContext(this._gameContext.Configuration);
        var account = await context.GetAccountByLoginNameAsync("extra1").ConfigureAwait(false);
        Assert.That(account!.Characters.Select(c => c.Name), Is.EqualTo(new[] { "NgocLan" }));
    }

    /// <summary>
    /// Without the option, an account without a character doesn't get one.
    /// </summary>
    [Test]
    public async ValueTask NothingIsCreatedWhenSwitchedOffAsync()
    {
        this._configuration.PrepareExtraAccounts = false;

        Assert.That(await new BotManager().SpawnExtraAccountAsync(this._gameContext, "extra1").ConfigureAwait(false), Is.False);

        using var context = this._contextProvider.CreateNewPlayerContext(this._gameContext.Configuration);
        Assert.That((await context.GetAccountByLoginNameAsync("extra1").ConfigureAwait(false))!.Characters, Is.Empty);
    }

    /// <summary>
    /// When the preferred names are taken by players, other valid names are used.
    /// </summary>
    [Test]
    public async ValueTask TakenNamesAreNotUsedAsync()
    {
        string[] taken = ["NgocLan", "ThuyLinh"];
        using (var context = this._contextProvider.CreateNewContext())
        {
            var account = context.CreateNew<Account>();
            account.LoginName = "player";
            foreach (var name in taken)
            {
                var character = context.CreateNew<Character>();
                character.Name = name;
                account.Characters.Add(character);
            }

            await context.SaveChangesAsync().ConfigureAwait(false);
        }

        var created = await this.PrepareAsync("extra1").ConfigureAwait(false);

        Assert.That(taken, Has.No.Member(created!.Name));
        Assert.That(this._gameContext.Configuration.IsValidCharacterName(created.Name), Is.True);
    }

    /// <summary>
    /// Every party gets one elf, and the other classes are as different as possible.
    /// </summary>
    /// <param name="accountCount">The number of accounts.</param>
    /// <param name="expected">The expected class lines, in the order of the accounts.</param>
    [TestCase(1, new[] { 1 })]
    [TestCase(6, new[] { 2, 2, 1, 4, 0, 6 })]
    [TestCase(8, new[] { 2, 2, 1, 4, 0, 6, 1, 4 })]
    [TestCase(11, new[] { 2, 2, 2, 1, 4, 0, 6, 1, 4, 0, 6 })]
    public void ChoosesBalancedClasses(int accountCount, int[] expected)
    {
        var chosen = new List<int>();
        while (chosen.Count < accountCount)
        {
            chosen.Add(BotExtraAccountPreparer.ChooseClassLine(chosen, [2, 1, 4, 0, 6], accountCount, 5));
        }

        Assert.That(chosen, Is.EqualTo(expected));
    }

    private async ValueTask<Character?> PrepareAsync(string loginName)
    {
        // Not disposed, because the test looks at the result.
        var context = this._contextProvider.CreateNewPlayerContext(this._gameContext.Configuration);
        var account = await context.GetAccountByLoginNameAsync(loginName).ConfigureAwait(false);
        return await new BotExtraAccountPreparer(this._gameContext).PrepareAsync(context, account!, this._configuration).ConfigureAwait(false);
    }
}
