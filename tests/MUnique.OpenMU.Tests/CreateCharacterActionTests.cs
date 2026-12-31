// <copyright file="CreateCharacterActionTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Threading;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlayerActions.Character;
using MUnique.OpenMU.GameLogic.Properties;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.GameLogic.Views.Character;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.PlugIns;
using Character = MUnique.OpenMU.Persistence.BasicModel.Character;
using CharacterClass = MUnique.OpenMU.Persistence.BasicModel.CharacterClass;
using ItemStorage = MUnique.OpenMU.Persistence.BasicModel.ItemStorage;

/// <summary>
/// Tests for the <see cref="CreateCharacterAction"/>.
/// </summary>
[TestFixture]
public class CreateCharacterActionTests
{
    /// <summary>
    /// Tests that a name which is already taken is logged without an exception, and that the player gets a message about it.
    /// </summary>
    [Test]
    public async ValueTask TakenNameIsNoErrorAsync()
    {
        // The same nesting as in the entity framework context: the database error is the innermost exception.
        var databaseError = new InvalidOperationException("23505: duplicate key value violates unique constraint \"IX_Character_Name\"");
        var saveError = new PersistenceConflictException(new InvalidOperationException("An error occurred while saving the entity changes.", databaseError));

        var (player, log) = await CreateCharacterWithFailingSaveAsync(saveError).ConfigureAwait(false);

        var entry = log.Entries.Single(e => e.Message.Contains("Tester") && e.Level >= LogLevel.Information);
        Assert.That(entry.Level, Is.EqualTo(LogLevel.Information));
        Assert.That(entry.Exception, Is.Null);
        Mock.Get(player.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!)
            .Verify(p => p.ShowMessageAsync(PlayerMessage.CharacterWithNameAlreadyExists, MessageType.BlueNormal), Times.Once);
        AssertCreationFailed(player);
    }

    /// <summary>
    /// Tests that any other failure is still logged as an error with its exception, also when it's another duplicate key.
    /// </summary>
    [Test]
    public async ValueTask OtherFailureIsLoggedAsErrorAsync()
    {
        var databaseError = new InvalidOperationException("23505: duplicate key value violates unique constraint \"PK_ItemStorage\"");
        var saveError = new PersistenceConflictException(databaseError);

        var (player, log) = await CreateCharacterWithFailingSaveAsync(saveError).ConfigureAwait(false);

        var entry = log.Entries.Single(e => e.Message.Contains("Tester") && e.Level >= LogLevel.Information);
        Assert.That(entry.Level, Is.EqualTo(LogLevel.Error));
        Assert.That(entry.Exception, Is.SameAs(saveError));
        Mock.Get(player.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!)
            .Verify(p => p.ShowMessageAsync(It.IsAny<string>(), It.IsAny<MessageType>()), Times.Never);
        AssertCreationFailed(player);
    }

    private static void AssertCreationFailed(Player player)
    {
        Assert.That(player.Account!.Characters, Is.Empty);
        Mock.Get(player.PersistenceContext).Verify(c => c.Detach(It.IsAny<Character>()), Times.Once);
        Mock.Get(player.ViewPlugIns.GetPlugIn<IShowCharacterCreationFailedPlugIn>()!)
            .Verify(p => p.ShowCharacterCreationFailedAsync(), Times.Once);
    }

    private static async ValueTask<(Player Player, LogCollector Log)> CreateCharacterWithFailingSaveAsync(Exception saveError)
    {
        var persistenceContext = new Mock<IPlayerContext>();
        persistenceContext.Setup(c => c.CreateNew<DataModel.Entities.Character>(It.IsAny<object?[]>())).Returns(() => new Character());
        persistenceContext.Setup(c => c.CreateNew<DataModel.Entities.ItemStorage>(It.IsAny<object?[]>())).Returns(() => new ItemStorage());
        var contextProvider = new Mock<IPersistenceContextProvider>();
        contextProvider.Setup(p => p.CreateNewPlayerContext(It.IsAny<GameConfiguration>())).Returns(persistenceContext.Object);

        var log = new LogCollector();
        var configuration = PlayerTestHelper.CreateGameConfiguration();
        var mapInitializer = new MapInitializer(configuration, new NullLogger<MapInitializer>(), NullDropGenerator.Instance, null);
        var gameContext = new GameContext(configuration, contextProvider.Object, mapInitializer, log, new PlugInManager(null, new NullLoggerFactory(), null, null), NullDropGenerator.Instance, new ConfigurationChangeMediator());
        mapInitializer.PlugInManager = gameContext.PlugInManager;
        mapInitializer.PathFinderPool = gameContext.PathFinderPool;

        var player = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        await player.SetSelectedCharacterAsync(null).ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.CharacterSelection).ConfigureAwait(false);
        Mock.Get(player.Account!).Setup(a => a.Characters).Returns(new List<DataModel.Entities.Character>());
        var characterClass = new CharacterClass { Number = 1, CanGetCreated = true, IsActive = true, HomeMap = configuration.Maps.Single() };
        configuration.CharacterClasses.Add(characterClass);
        configuration.MaximumCharactersPerAccount = 5;
        persistenceContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).Throws(saveError);

        await new CreateCharacterAction().CreateCharacterAsync(player, "Tester", characterClass.Number).ConfigureAwait(false);

        return (player, log);
    }

    /// <summary>
    /// Collects the entries which are logged.
    /// </summary>
    private sealed class LogCollector : ILoggerFactory, ILogger
    {
        /// <summary>
        /// Gets the collected entries.
        /// </summary>
        public System.Collections.Concurrent.ConcurrentQueue<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public void AddProvider(ILoggerProvider provider)
        {
            // There is nothing to forward the messages to.
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => this.Entries.Enqueue((logLevel, formatter(state, exception), exception));

        public void Dispose()
        {
            // There is nothing to dispose.
        }
    }
}
