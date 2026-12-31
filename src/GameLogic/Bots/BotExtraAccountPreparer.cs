// <copyright file="BotExtraAccountPreparer.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Bots;

using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.Persistence;

/// <summary>
/// Creates the character of an extra account which has none, so that its owner only has to create the account.
/// The classes are chosen in a way that the <see cref="BotTeamBuilder"/> can build balanced parties out of them.
/// </summary>
internal sealed class BotExtraAccountPreparer
{
    /// <summary>The level at which players can do the quest for the second class.</summary>
    private const int SecondClassQuestLevel = 150;

    /// <summary>
    /// The builds, in the order in which they are handed out. The elf supports the party, the others deal the damage.
    /// </summary>
    private static readonly Build[] Builds =
    [
        new(BotClassNumbers.FairyElfNumber, ["NgocLan", "ThuyLinh"], new(new(5, 4), 14), [(Stats.BaseEnergy, 18), (Stats.BaseAgility, 7), (Stats.BaseVitality, 3), (Stats.BaseStrength, 2)]),
        new(BotClassNumbers.DarkKnightNumber, ["ThienLong", "HungDung"], new(new(10, 0), 1), [(Stats.BaseStrength, 14), (Stats.BaseAgility, 8), (Stats.BaseVitality, 7), (Stats.BaseEnergy, 1)]),
        new(BotClassNumbers.DarkLordNumber, ["LongVuong", "HacVuong"], new(new(10, 2), 25), [(Stats.BaseStrength, 15), (Stats.BaseAgility, 6), (Stats.BaseVitality, 4), (Stats.BaseLeadership, 3), (Stats.BaseEnergy, 2)]),
        new(BotClassNumbers.DarkWizardNumber, ["BachVan", "MinhTri"], new(new(5, 5), 3), [(Stats.BaseEnergy, 17), (Stats.BaseAgility, 7), (Stats.BaseVitality, 4), (Stats.BaseStrength, 2)]),
        new(BotClassNumbers.RageFighterNumber, ["ThietQuyen", "ManhHo"], new(new(32, 0), 59), [(Stats.BaseStrength, 12), (Stats.BaseVitality, 9), (Stats.BaseAgility, 5), (Stats.BaseEnergy, 4)]),
    ];

    private static readonly string[] FemaleNameStarts = ["Ngoc", "Thuy", "Kim", "Bich", "Hong", "Thu", "My", "Thanh", "Bao", "Tuyet"];

    private static readonly string[] FemaleNameEnds = ["Lan", "Linh", "Mai", "Huong", "Hoa", "Nga", "Yen", "Van", "Trang", "Nhi"];

    private static readonly string[] MaleNameStarts = ["Thien", "Hung", "Minh", "Quoc", "Tuan", "Duc", "Hai", "Manh", "Viet", "Gia"];

    private static readonly string[] MaleNameEnds = ["Long", "Dung", "Tri", "Ho", "Quan", "Son", "Phong", "Khoi", "Kiet", "Loc"];

    private readonly IGameContext _gameContext;

    /// <summary>
    /// Initializes a new instance of the <see cref="BotExtraAccountPreparer"/> class.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    public BotExtraAccountPreparer(IGameContext gameContext)
    {
        this._gameContext = gameContext;
    }

    /// <summary>
    /// Creates and saves the character of an account. An account which has a character already stays untouched.
    /// </summary>
    /// <param name="context">The context which loaded the account. Nobody else may use the account meanwhile.</param>
    /// <param name="account">The account.</param>
    /// <param name="configuration">The bot configuration.</param>
    /// <returns>The created character; or <c>null</c>, if none was created.</returns>
    public async ValueTask<Character?> PrepareAsync(IPlayerContext context, Account account, BotConfiguration configuration)
    {
        if (account.IsBot
            || account.Characters.Count > 0
            || await this.ChooseBuildAsync(configuration).ConfigureAwait(false) is not { } choice)
        {
            return null;
        }

        var (build, characterClass) = choice;
        var name = await this.FindFreeNameAsync(context, build).ConfigureAwait(false);
        var level = Math.Clamp(configuration.ExtraAccountsStartLevel, 1, Math.Max(1, this._gameContext.ExperienceTable.Length - 1));
        if (level >= SecondClassQuestLevel && BotProgression.GetEvolutionTarget(characterClass) is { } secondClass)
        {
            characterClass = secondClass;
        }

        var character = context.CreateNew<Character>();
        character.Name = name;
        context.InitializeNewCharacter(character, characterClass);
        character.Attributes.First(a => a.Definition == Stats.Level).Value = level;
        character.Experience = this._gameContext.ExperienceTable[level];
        character.InventoryExtensions = BotGenerator.BotInventoryExtensions;
        character.Inventory!.Money = Math.Clamp(configuration.ExtraAccountsStartZen, 0, this._gameContext.Configuration.MaximumInventoryMoney);
        DistributeStatPoints(character, build, configuration.ExtraAccountsStatPoints);
        BotGenerator.LearnClassSkills(context, this._gameContext.Configuration, character, characterClass, level);

        var gear = new BotStarterGearEquipper(context, this._gameContext.Configuration, character, BotStartupProfile.For(false).StarterItemLevel);
        if (build.Gear.TryEquip(context, this._gameContext.Configuration, character))
        {
            if (character.Inventory.Items.Any(i => i.ItemSlot == InventoryConstants.RightHandSlot))
            {
                gear.AddAmmunition();
            }
        }
        else
        {
            gear.EquipWeapon();
            gear.EquipArmorSet();
        }

        gear.AddPotions();

        account.Vault ??= context.CreateNew<ItemStorage>();
        account.Characters.Add(character);
        return await context.SaveChangesAsync().ConfigureAwait(false) ? character : null;
    }

    /// <summary>
    /// Chooses the class line which the parties need the most: one elf for each party, and as many different classes
    /// as possible for the rest.
    /// </summary>
    /// <param name="existingClassLines">The class lines of the characters which exist already, see <see cref="BotBuild.GetClassLine"/>.</param>
    /// <param name="availableClassLines">The class lines to choose from, in the preferred order.</param>
    /// <param name="accountCount">The number of all accounts, with or without a character.</param>
    /// <param name="maximumPartySize">The maximum size of a party.</param>
    /// <returns>The chosen class line.</returns>
    internal static int ChooseClassLine(IReadOnlyCollection<int> existingClassLines, IReadOnlyCollection<int> availableClassLines, int accountCount, int maximumPartySize)
    {
        const int elfLine = BotClassNumbers.FairyElfNumber / 4;
        var size = Math.Max(1, maximumPartySize);
        var neededElves = accountCount < BotPartyPolicy.MinPartySize ? 0 : (accountCount + size - 1) / size;
        if (availableClassLines.Contains(elfLine) && existingClassLines.Count(l => l == elfLine) < neededElves)
        {
            return elfLine;
        }

        return availableClassLines
            .OrderBy(line => line == elfLine)
            .ThenBy(line => existingClassLines.Count(l => l == line))
            .First();
    }

    private static void DistributeStatPoints(Character character, Build build, int points)
    {
        long GetCapacity(AttributeDefinition stat)
            => character.Attributes.FirstOrDefault(a => a.Definition == stat) is { } attribute
                ? (long)(stat.MaximumValue ?? int.MaxValue) - (long)attribute.Value
                : 0;

        foreach (var (stat, amount) in BotProgression.SplitPoints(points, build.StatWeights, GetCapacity).Where(s => s.Amount > 0))
        {
            character.Attributes.First(a => a.Definition == stat).Value += amount;
        }
    }

    private static IEnumerable<string> GetNameCandidates(Build build)
    {
        var (starts, ends) = build.ClassNumber == BotClassNumbers.FairyElfNumber
            ? (FemaleNameStarts, FemaleNameEnds)
            : (MaleNameStarts, MaleNameEnds);
        var generated = starts.SelectMany(start => ends.Select(end => start + end)).OrderBy(_ => Rand.NextInt(0, int.MaxValue)).ToList();
        return build.Names
            .Concat(generated)
            .Concat(Enumerable.Range(2, 98).SelectMany(number => generated.Select(name => $"{name}{number}")));
    }

    private async ValueTask<(Build Build, CharacterClass Class)?> ChooseBuildAsync(BotConfiguration configuration)
    {
        var available = Builds
            .Select(build => (Build: build, Class: this._gameContext.Configuration.CharacterClasses.FirstOrDefault(c =>
                c.Number == build.ClassNumber && c is { CanGetCreated: true, IsActive: true, HomeMap.IsActive: true })))
            .Where(b => b.Class is not null)
            .ToDictionary(b => BotBuild.GetClassLine(b.Class!), b => (b.Build, b.Class!));
        if (available.Count == 0)
        {
            return null;
        }

        // The other accounts are only read, so it doesn't matter if they're in use.
        using var context = this._gameContext.PersistenceContextProvider.CreateNewPlayerContext(this._gameContext.Configuration);
        var accountCount = 0;
        var existingLines = new List<int>();
        foreach (var loginName in configuration.ParseProofOfConceptAccounts())
        {
            if (await context.GetAccountByLoginNameAsync(loginName).ConfigureAwait(false) is not { IsBot: false } account)
            {
                continue;
            }

            accountCount++;
            if (account.Characters.MinBy(c => c.CharacterSlot)?.CharacterClass is { } characterClass)
            {
                existingLines.Add(BotBuild.GetClassLine(characterClass));
            }
        }

        var line = ChooseClassLine(existingLines, available.Keys, accountCount, this._gameContext.Configuration.MaximumPartySize);
        return available[line];
    }

    private async ValueTask<string> FindFreeNameAsync(IPlayerContext context, Build build)
    {
        foreach (var name in GetNameCandidates(build).Where(this._gameContext.Configuration.IsValidCharacterName))
        {
            if (await context.GetAccountByCharacterNameAsync(name).ConfigureAwait(false) is null)
            {
                return name;
            }
        }

        throw new InvalidOperationException("There is no free name for the character of an extra account.");
    }

    /// <summary>
    /// How the character of a class is created.
    /// </summary>
    /// <param name="ClassNumber">The number of the class.</param>
    /// <param name="Names">The preferred names.</param>
    /// <param name="Gear">The gear.</param>
    /// <param name="StatWeights">How the stat points are split.</param>
    private sealed record Build(byte ClassNumber, string[] Names, BotPreparedGear Gear, (AttributeDefinition Stat, int Weight)[] StatWeights);
}
