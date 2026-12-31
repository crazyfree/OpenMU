// <copyright file="BotTeamBuilderTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests.Offline;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.Bots;

/// <summary>
/// Tests for the <see cref="BotTeamBuilder"/>.
/// </summary>
[TestFixture]
public class BotTeamBuilderTests
{
    private const int Wizard = 0;
    private const int Knight = 1;
    private const int Elf = 2;
    private const int Gladiator = 3;
    private const int Lord = 4;

    /// <summary>
    /// The teams are as few as possible, and nobody is left alone when it can be avoided.
    /// </summary>
    /// <param name="count">The number of bots.</param>
    /// <param name="expectedSizes">The expected team sizes.</param>
    [TestCase(0, new int[0])]
    [TestCase(1, new[] { 1 })]
    [TestCase(5, new[] { 5 })]
    [TestCase(6, new[] { 3, 3 })]
    [TestCase(10, new[] { 5, 5 })]
    [TestCase(11, new[] { 4, 4, 3 })]
    [TestCase(21, new[] { 5, 4, 4, 4, 4 })]
    public void SplitsEvenly(int count, int[] expectedSizes)
    {
        var teams = BotTeamBuilder.Build(Enumerable.Range(0, count).Select(i => Create($"{i}", Knight, 100 + i)).ToList(), 5);

        Assert.That(teams.Select(t => t.Count), Is.EqualTo(expectedSizes));
        Assert.That(teams.SelectMany(t => t).Distinct().Count(), Is.EqualTo(count));
    }

    /// <summary>
    /// Two times the same five classes result in two equal teams, although the levels would suggest something else.
    /// </summary>
    [Test]
    public void SpreadsBuffersAndClasses()
    {
        int[] classes = [Elf, Knight, Wizard, Gladiator, Lord];
        var candidates = classes
            .SelectMany(c => new[] { Create($"{c}", c, 180 + c, c == Elf), Create($"{c}", c, 181 + c, c == Elf) })
            .ToList();

        var teams = BotTeamBuilder.Build(candidates, 5);

        Assert.That(teams, Has.Count.EqualTo(2));
        Assert.That(teams[0], Is.EquivalentTo(classes.Select(c => $"{c}")));
        Assert.That(teams[1], Is.EquivalentTo(teams[0]));
    }

    /// <summary>
    /// An elf which fights is no replacement for a buffer.
    /// </summary>
    [Test]
    public void SpreadsBuffersIndependentOfFightingElves()
    {
        var teams = BotTeamBuilder.Build([Create("buffer", Elf, 180, true), Create("buffer", Elf, 180, true), Create("archer", Elf, 180), Create("archer", Elf, 180)], 2);

        Assert.That(teams.Select(t => t.Order()), Is.All.EqualTo(new[] { "archer", "buffer" }));
    }

    /// <summary>
    /// When the classes don't matter, the bots of a similar level get together.
    /// </summary>
    [Test]
    public void KeepsLevelsTogether()
    {
        var teams = BotTeamBuilder.Build(
            [Create("low", Elf, 180, true), Create("high", Elf, 300, true), Create("high", Knight, 305), Create("low", Wizard, 182), Create("low", Gladiator, 185), Create("high", Lord, 302)],
            5);

        Assert.That(teams.Select(t => t.Distinct().Count()), Is.All.EqualTo(1));
    }

    /// <summary>
    /// The leader is the one which can enter the fewest maps, but a buffer only when the others are far ahead.
    /// </summary>
    /// <param name="elfLevel">The level of the buffer.</param>
    /// <param name="knightLevel">The level of the knight.</param>
    /// <param name="lordWarpLevel">The warp level of the lord.</param>
    /// <param name="expectedLeader">The expected leader.</param>
    [TestCase(180, 180, 268, "knight")]
    [TestCase(175, 180, 268, "knight")]
    [TestCase(180, 300, 200, "elf")]
    [TestCase(180, 190, 185, "lord")]
    public void PicksLeader(int elfLevel, int knightLevel, int lordWarpLevel, string expectedLeader)
    {
        var lord = new BotTeamBuilder.Candidate<string>("lord", false, Lord, 180, lordWarpLevel);

        var teams = BotTeamBuilder.Build([Create("elf", Elf, elfLevel, true), lord, Create("knight", Knight, knightLevel)], 5);

        Assert.That(teams.Single()[0], Is.EqualTo(expectedLeader));
    }

    /// <summary>
    /// An elf is a buffer when energy is her highest stat, and the warp level considers the lower requirements of a class.
    /// </summary>
    /// <param name="classNumber">The class number.</param>
    /// <param name="energy">The energy.</param>
    /// <param name="isBuffer">Whether a buffer is expected.</param>
    [TestCase(8, 2000, true)]
    [TestCase(10, 2000, true)]
    [TestCase(8, 10, false)]
    [TestCase(0, 2000, false)]
    public async ValueTask RecognizesBufferAsync(byte classNumber, int energy, bool isBuffer)
    {
        var gameContext = GameContextTestHelper.CreateGameContext();
        var donor = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        var bot = new BotPlayer(gameContext) { Account = donor.Account, ExtraAccountLoginName = "extra" };
        await bot.PlayerState.TryAdvanceToAsync(PlayerState.LoginScreen).ConfigureAwait(false);
        await bot.PlayerState.TryAdvanceToAsync(PlayerState.Authenticated).ConfigureAwait(false);
        await bot.PlayerState.TryAdvanceToAsync(PlayerState.CharacterSelection).ConfigureAwait(false);
        await bot.SetSelectedCharacterAsync(donor.SelectedCharacter!).ConfigureAwait(false);
        CharacterClass characterClass = bot.SelectedCharacter!.CharacterClass!;
        characterClass.Number = classNumber;
        characterClass.LevelWarpRequirementReductionPercent = 50;
        bot.Attributes![Stats.Level] = 100;
        bot.Attributes[Stats.BaseAgility] = 500;
        bot.Attributes[Stats.BaseEnergy] = energy;

        var candidate = BotTeamBuilder.CreateCandidate(bot);

        Assert.That(candidate.IsBuffer, Is.EqualTo(isBuffer));
        Assert.That(candidate.ClassLine, Is.EqualTo(classNumber / 4));
        Assert.That(candidate.WarpLevel, Is.EqualTo(200));
    }

    private static BotTeamBuilder.Candidate<string> Create(string name, int classLine, int level, bool isBuffer = false)
        => new(name, isBuffer, classLine, level, level);
}
