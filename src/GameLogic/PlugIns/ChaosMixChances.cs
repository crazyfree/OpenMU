// <copyright file="ChaosMixChances.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

/// <summary>
/// The chances in percent that a created item gets luck, its skill or an item option.
/// </summary>
/// <param name="Luck">The chance of luck.</param>
/// <param name="Skill">The chance of the skill.</param>
/// <param name="Option4">The chance of the item option of level 1 (+4).</param>
/// <param name="Option8">The chance of the item option of level 2 (+8).</param>
/// <param name="Option12">The chance of the item option of level 3 (+12).</param>
internal readonly record struct ChaosMixChances(double Luck, double Skill, double Option4, double Option8, double Option12)
{
    /// <summary>
    /// Adds a bonus to all chances. The options share it evenly, because an item gets at most one of them.
    /// </summary>
    /// <param name="bonus">The bonus in percentage points.</param>
    /// <returns>The increased chances.</returns>
    public ChaosMixChances WithBonus(double bonus)
        => new(this.Luck + bonus, this.Skill + bonus, this.Option4 + (bonus / 3), this.Option8 + (bonus / 3), this.Option12 + (bonus / 3));

    /// <summary>
    /// Determines the level of the item option.
    /// </summary>
    /// <param name="roll">The random value between 0 (inclusive) and 100 (exclusive).</param>
    /// <returns>The level between 1 and 3, or 0 if the item doesn't get an option.</returns>
    public int GetOptionLevel(double roll)
    {
        if (roll < this.Option12)
        {
            return 3;
        }

        if (roll < this.Option12 + this.Option8)
        {
            return 2;
        }

        return roll < this.Option12 + this.Option8 + this.Option4 ? 1 : 0;
    }
}
