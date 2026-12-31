// <copyright file="TradeOutdatedCopyPostgreSqlTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Tests;

using System.Threading;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence.EntityFramework;
using MUnique.OpenMU.Persistence.EntityFramework.Json;
using MUnique.OpenMU.PlugIns;
using ItemEntity = EntityFramework.Model.Item;

/// <summary>
/// Tests with a PostgreSQL database that a player who receives an item by a trade can still be saved, when their
/// context tracks an outdated copy of the same item.
/// Set <c>OPENMU_TEST_POSTGRES</c> to the connection string of a disposable PostgreSQL server, with a user which
/// may create databases, to run it. It creates a database with a unique name and drops it afterwards.
/// </summary>
[TestFixture]
[NonParallelizable]
internal class TradeOutdatedCopyPostgreSqlTest
{
    private const string GiverName = "giver";
    private const string ReceiverName = "receiver";

    private readonly string _databaseName = "openmu_trade_copy_" + Guid.NewGuid().ToString("N");
    private IDisposable? _connectionSettings;
    private PersistenceContextProvider _contextProvider = null!;
    private GameConfiguration _gameConfiguration = null!;

    /// <summary>
    /// Creates the database with all migrations and the data of version Season 6.
    /// </summary>
    [OneTimeSetUp]
    public async Task CreateDatabaseAsync()
    {
        var connectionString = Environment.GetEnvironmentVariable("OPENMU_TEST_POSTGRES");
        if (string.IsNullOrEmpty(connectionString))
        {
            Assert.Ignore("Set OPENMU_TEST_POSTGRES to run the PostgreSQL tests of the trade.");
        }

        // The migrations read the role names from 'User Id=...;' and their passwords from 'Password=...;'.
        var server = new NpgsqlConnectionStringBuilder(connectionString);
        var databaseConnection = $"Server={server.Host};Port={server.Port};User Id={server.Username};Password={server.Password};Database={this._databaseName};Command Timeout=120;";
        this._connectionSettings = ConnectionConfigurator.UseTemporarily(new OneDatabaseSettingProvider(databaseConnection));

        // The host registers them as well; the account loader needs them.
        if (!JsonConverterRegistry.Converters.OfType<LocalizedStringJsonConverter>().Any())
        {
            JsonConverterRegistry.RegisterConverter(new LocalizedStringJsonConverter());
        }

        if (!JsonConverterRegistry.Converters.OfType<BinaryAsHexJsonConverter>().Any())
        {
            JsonConverterRegistry.RegisterConverter(new BinaryAsHexJsonConverter());
        }

        this._contextProvider = new PersistenceContextProvider(new NullLoggerFactory(), null);
        await this._contextProvider.ApplyAllPendingUpdatesAsync().ConfigureAwait(false);
        await new VersionSeasonSix.DataInitialization(this._contextProvider, new NullLoggerFactory())
            .CreateInitialDataAsync(1, false).ConfigureAwait(false);

        using var context = this._contextProvider.CreateNewConfigurationContext();
        this._gameConfiguration = (await context.GetAsync<GameConfiguration>().ConfigureAwait(false)).Single();
    }

    /// <summary>
    /// Drops the database and brings back the previous connection settings.
    /// </summary>
    [OneTimeTearDown]
    public async Task DropDatabaseAsync()
    {
        if (this._connectionSettings is null)
        {
            return;
        }

        try
        {
            await using var context = new EntityDataContext();
            await context.Database.EnsureDeletedAsync().ConfigureAwait(false);
        }
        finally
        {
            this._connectionSettings.Dispose();
        }
    }

    /// <summary>
    /// The receiver logged in while the database still listed the item in their inventory, although another player
    /// had it already. After the trade gives it back, the receiver must be saved, now and at the next changes.
    /// </summary>
    [Test]
    public async Task ReceiverWithOutdatedCopyIsSavedAfterTradeAsync()
    {
        using var firstSession = this._contextProvider.CreateNewPlayerContext(this._gameConfiguration);
        var receiverBefore = this.CreateAccount(firstSession, ReceiverName);
        var item = (ItemEntity)firstSession.CreateNew<Item>();
        item.Definition = this._gameConfiguration.Items.First(i => i.PossibleItemOptions.Any(o => o.PossibleOptions.Any()));
        item.Durability = 10;
        var optionLink = firstSession.CreateNew<ItemOptionLink>();
        optionLink.ItemOption = item.Definition.PossibleItemOptions.First(o => o.PossibleOptions.Any()).PossibleOptions.First();
        item.ItemOptions.Add(optionLink);
        receiverBefore.Inventory!.Items.Add(item);
        Assert.That(await firstSession.SaveChangesAsync().ConfigureAwait(false), Is.True);

        using var giverContext = this._contextProvider.CreateNewPlayerContext(this._gameConfiguration);
        var giver = this.CreateAccount(giverContext, GiverName);
        Assert.That(await giverContext.SaveChangesAsync().ConfigureAwait(false), Is.True);

        // The giver has the item, but the database doesn't know it yet.
        receiverBefore.Inventory.Items.Remove(item);
        giverContext.TakeOver(item, firstSession);
        giver.Inventory!.Items.Add(item);

        using var receiverContext = this._contextProvider.CreateNewPlayerContext(this._gameConfiguration);
        var receiver = (await receiverContext.GetAccountByLoginNameAsync(ReceiverName).ConfigureAwait(false))!.Characters.Single();
        Assert.That(receiver.Inventory!.Items.Single(), Is.Not.SameAs(item), "The outdated copy should have been loaded.");

        using (var tradeContext = this._contextProvider.CreateNewTradeContext())
        {
            giver.Inventory.Items.Remove(item);
            tradeContext.TakeOver(item, giverContext);
            receiver.Inventory.Items.Add(item);
            Assert.That(await tradeContext.SaveChangesAsync().ConfigureAwait(false), Is.True);
            receiverContext.AttachWithoutParent(item);
        }

        receiver.Inventory.Money = 1234;
        item.Durability = 5;
        Assert.That(await receiverContext.SaveChangesAsync().ConfigureAwait(false), Is.True);
        Assert.That(await giverContext.SaveChangesAsync().ConfigureAwait(false), Is.True);
        Assert.That(receiver.Inventory.Items.Single(), Is.SameAs(item));

        using var nextSession = this._contextProvider.CreateNewPlayerContext(this._gameConfiguration);
        var receiverAfter = (await nextSession.GetAccountByLoginNameAsync(ReceiverName).ConfigureAwait(false))!.Characters.Single();
        var giverAfter = (await nextSession.GetAccountByLoginNameAsync(GiverName).ConfigureAwait(false))!.Characters.Single();
        Assert.Multiple(() =>
        {
            Assert.That(receiverAfter.Inventory!.Money, Is.EqualTo(1234));
            Assert.That(receiverAfter.Inventory.Items.Select(i => ((ItemEntity)i).Id), Is.EqualTo(new[] { item.Id }));
            Assert.That(receiverAfter.Inventory.Items.Single().Durability, Is.EqualTo(5));
            Assert.That(receiverAfter.Inventory.Items.Single().ItemOptions, Has.Count.EqualTo(1));
            Assert.That(giverAfter.Inventory!.Items, Is.Empty);
        });
    }

    private Character CreateAccount(IContext context, string name)
    {
        var account = context.CreateNew<Account>();
        account.LoginName = name;
        account.PasswordHash = "hash";
        var characterClass = this._gameConfiguration.CharacterClasses.First(c => c is { CanGetCreated: true, HomeMap: not null });
        var character = context.CreateNew<Character>();
        character.Name = name;
        character.CharacterClass = characterClass;
        character.CurrentMap = characterClass.HomeMap;
        character.CreateDate = DateTime.UtcNow;
        character.KeyConfiguration = new byte[30];
        character.Inventory = context.CreateNew<ItemStorage>();
        account.Characters.Add(character);
        return character;
    }

    /// <summary>
    /// Gives every context the connection to the test database.
    /// </summary>
    private sealed class OneDatabaseSettingProvider : IDatabaseConnectionSettingProvider
    {
        private readonly string _connectionString;

        public OneDatabaseSettingProvider(string connectionString)
        {
            this._connectionString = connectionString;
        }

        public Task? Initialization => null;

        public Task InitializeAsync(CancellationToken cancellationToken)
            => cancellationToken.IsCancellationRequested ? Task.FromCanceled(cancellationToken) : Task.CompletedTask;

        public ConnectionSetting GetConnectionSetting<TContextType>()
            where TContextType : DbContext
            => this.GetConnectionSetting(typeof(TContextType));

        public ConnectionSetting GetConnectionSetting(Type contextType)
            => new() { ContextTypeName = contextType.FullName, ConnectionString = this._connectionString, DatabaseEngine = DatabaseEngine.Npgsql };
    }
}
