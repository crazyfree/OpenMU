// <copyright file="ChaosWeaponAndFirstWingsCrafting.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions.Craftings;

using MUnique.OpenMU.DataModel.Configuration.ItemCrafting;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic.PlayerActions.Items;
using MUnique.OpenMU.GameLogic.PlugIns;

/// <summary>
/// Crafting for Chaos Weapon and First Wings.
/// </summary>
public class ChaosWeaponAndFirstWingsCrafting : SimpleItemCraftingHandler
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ChaosWeaponAndFirstWingsCrafting"/> class.
    /// </summary>
    /// <param name="settings">The settings.</param>
    public ChaosWeaponAndFirstWingsCrafting(SimpleCraftingSettings settings)
        : base(settings)
    {
    }

    /// <inheritdoc/>
    protected override void AddRandomItemOption(Item resultItem, Player player, byte successRate)
    {
        if (resultItem.Definition!.PossibleItemOptions.FirstOrDefault(o =>
                    o.PossibleOptions.Any(p => p.OptionType == ItemOptionTypes.Option))
                is { } option)
        {
            var level = GetConfiguredChances(resultItem, player, successRate) is { } chances
                ? ChaosMixRatesPlugIn.RollOptionLevel(chances)
                : RollBuiltInOptionLevel(successRate);
            if (level > 0)
            {
                var link = player.PersistenceContext.CreateNew<ItemOptionLink>();
                link.ItemOption = option.PossibleOptions.First();
                link.Level = level;
                resultItem.ItemOptions.Add(link);
            }
        }
    }

    /// <inheritdoc/>
    protected override void AddRandomLuckOption(Item resultItem, Player player, byte successRate)
    {
        var hasLuck = GetConfiguredChances(resultItem, player, successRate) is { } chances
            ? ChaosMixRatesPlugIn.Roll(chances.Luck)
            : Rand.NextRandomBool((successRate / 5) + 4);
        if (hasLuck
            && resultItem.Definition!.PossibleItemOptions.FirstOrDefault(o =>
                    o.PossibleOptions.Any(po => po.OptionType == ItemOptionTypes.Luck))
                is { } luck)
        {
            var luckOption = player.PersistenceContext.CreateNew<ItemOptionLink>();
            luckOption.ItemOption = luck.PossibleOptions.First();
            resultItem.ItemOptions.Add(luckOption);
        }
    }

    /// <inheritdoc/>
    protected override void AddRandomSkill(Item resultItem, Player player, byte successRate)
    {
        var hasSkill = GetConfiguredChances(resultItem, player, successRate) is { } chances
            ? ChaosMixRatesPlugIn.Roll(chances.Skill)
            : Rand.NextRandomBool((successRate / 5) + 6);
        if (hasSkill
            && !resultItem.HasSkill
            && resultItem.Definition!.Skill is { })
        {
            resultItem.HasSkill = true;
        }
    }

    private static ChaosMixChances? GetConfiguredChances(Item resultItem, Player player, byte successRate)
    {
        if (ChaosMixRatesPlugIn.GetActiveRates(player.GameContext) is not { } rates)
        {
            return null;
        }

        return resultItem.IsWing()
            ? rates.GetFirstWingsChances(successRate)
            : rates.GetChaosWeaponChances(successRate);
    }

    private static int RollBuiltInOptionLevel(byte successRate)
    {
        int i = Rand.NextInt(0, 3);
        return Rand.NextRandomBool((successRate / 5) + (4 * (i + 1))) ? 3 - i : 0;
    }
}