// <copyright file="BotTeamBuilder.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Bots;

using MUnique.OpenMU.GameLogic.Attributes;

/// <summary>
/// Builds balanced parties out of the bots of the extra accounts. Unlike the generated bots
/// (see <see cref="BotPartyComposer"/>), all of them get a party, whatever their classes and levels are.
/// </summary>
internal static class BotTeamBuilder
{
    /// <summary>
    /// Splits the candidates into as few teams as possible, whose sizes differ by one at most. In this order, the
    /// buffers and the classes are spread over the teams, and candidates of a similar level get together.
    /// The first member of each team is its leader.
    /// </summary>
    /// <typeparam name="T">The type of the bots.</typeparam>
    /// <param name="candidates">The candidates.</param>
    /// <param name="maximumSize">The maximum size of a team.</param>
    /// <returns>The teams.</returns>
    internal static IReadOnlyList<IReadOnlyList<T>> Build<T>(IReadOnlyCollection<Candidate<T>> candidates, int maximumSize)
    {
        var size = Math.Max(1, maximumSize);
        var teamCount = (candidates.Count + size - 1) / size;
        var teams = Enumerable.Range(0, teamCount)
            .Select(i => (Capacity: (candidates.Count / teamCount) + (i < candidates.Count % teamCount ? 1 : 0), Members: new List<Candidate<T>>()))
            .ToList();

        // The most frequent class goes first, as long as every team has room for it.
        var roles = candidates
            .GroupBy(c => (c.IsBuffer, c.ClassLine))
            .OrderByDescending(g => g.Key.IsBuffer)
            .ThenByDescending(g => g.Count())
            .ThenBy(g => g.Key.ClassLine);
        foreach (var role in roles)
        {
            foreach (var candidate in role.OrderBy(c => c.Level))
            {
                teams.Where(t => t.Members.Count < t.Capacity)
                    .OrderBy(t => t.Members.Count(m => m.IsBuffer == candidate.IsBuffer && m.ClassLine == candidate.ClassLine))
                    .ThenBy(t => GetLevelGap(t.Members, candidate))
                    .ThenBy(t => t.Members.Count)
                    .First()
                    .Members.Add(candidate);
            }
        }

        return teams.Select(t => OrderByLeadership(t.Members)).ToList();
    }

    /// <summary>
    /// Creates the candidate for a bot.
    /// </summary>
    /// <param name="bot">The bot, which entered the game.</param>
    /// <returns>The candidate.</returns>
    internal static Candidate<BotPlayer> CreateCandidate(BotPlayer bot)
    {
        var characterClass = bot.SelectedCharacter!.CharacterClass!;
        var attributes = bot.Attributes!;

        // The owner decides about the stats, so the build can't be derived from the name like for the generated bots.
        var isBuffer = BotBuild.IsElf(characterClass)
                       && attributes[Stats.TotalEnergy] > Math.Max(attributes[Stats.TotalAgility], attributes[Stats.TotalStrength]);
        var warpLevel = (int)attributes[Stats.Level] * 100 / Math.Max(1, 100 - characterClass.LevelWarpRequirementReductionPercent);
        return new Candidate<BotPlayer>(bot, isBuffer, BotBuild.GetClassLine(characterClass), BotResetHandler.GetEffectiveLevel(bot), warpLevel);
    }

    /// <summary>
    /// Determines whether the bots should be split into teams again: a bot has no party, there are more parties than
    /// needed after some bots left, or a party has no buffer while another one has more than one.
    /// </summary>
    /// <param name="candidates">The candidates.</param>
    /// <param name="teams">The teams which <see cref="Build{T}"/> suggests.</param>
    /// <returns><c>True</c>, if new parties should be formed.</returns>
    internal static bool NeedsRegroup(IReadOnlyCollection<Candidate<BotPlayer>> candidates, IReadOnlyList<IReadOnlyList<BotPlayer>> teams)
    {
        var parties = candidates.Where(c => c.Bot.Party is not null).GroupBy(c => c.Bot.Party).ToList();
        return candidates.Count(c => c.Bot.Party is null) > teams.Count(t => t.Count < BotPartyPolicy.MinPartySize)
               || parties.Count > teams.Count(t => t.Count >= BotPartyPolicy.MinPartySize)
               || (parties.Any(p => !p.Any(c => c.IsBuffer)) && parties.Any(p => p.Count(c => c.IsBuffer) > 1));
    }

    /// <summary>
    /// An empty team is preferred to one whose level differs by more than the usual gap inside a party.
    /// </summary>
    private static double GetLevelGap<T>(List<Candidate<T>> members, Candidate<T> candidate)
        => members.Count == 0 ? BotPartyPolicy.MaxLevelGap : Math.Abs(members.Average(m => m.Level) - candidate.Level);

    /// <summary>
    /// Puts the leader first. It picks the map, so it should be the one which can enter the fewest maps, because
    /// the others couldn't follow it otherwise. A buffer only leads when everyone else is far ahead: it picks
    /// the map by its own attack power, which is too low for the maps the others can hunt on.
    /// </summary>
    private static List<T> OrderByLeadership<T>(List<Candidate<T>> members)
    {
        var ordered = members.OrderBy(m => m.WarpLevel).ThenBy(m => m.Level).ToList();
        var leader = ordered.FirstOrDefault(m => !m.IsBuffer && m.WarpLevel - ordered[0].WarpLevel <= BotPartyPolicy.MaxLevelGap)
                     ?? ordered[0];
        ordered.Remove(leader);
        ordered.Insert(0, leader);
        return ordered.Select(m => m.Bot).ToList();
    }

    /// <summary>
    /// A bot which needs a team.
    /// </summary>
    /// <typeparam name="T">The type of the bot.</typeparam>
    /// <param name="Bot">The bot.</param>
    /// <param name="IsBuffer">Whether it's an elf which supports the party.</param>
    /// <param name="ClassLine">The class, regardless of its evolution.</param>
    /// <param name="Level">The effective level.</param>
    /// <param name="WarpLevel">The level which another class would need to enter the same maps.</param>
    internal sealed record Candidate<T>(T Bot, bool IsBuffer, int ClassLine, int Level, int WarpLevel);
}
