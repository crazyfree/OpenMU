// <copyright file="BotPreparedGear.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Bots;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.Persistence;

/// <summary>
/// The weapon and the armor set of a character which is created by the <see cref="BotExtraAccountPreparer"/>.
/// All items have luck, an additional option and, if possible, a skill.
/// </summary>
/// <param name="Weapon">The weapon.</param>
/// <param name="ArmorSet">The number of the armor set.</param>
internal sealed record BotPreparedGear(ItemIdentifier Weapon, short ArmorSet)
{
    private const byte ItemLevel = 6;

    /// <summary>The level of the additional option, which is +12 for weapons and armors.</summary>
    private const int OptionLevel = 3;

    private const byte BowGroup = 4;

    /// <summary>
    /// The item groups of the armor set and the slots they are worn at.
    /// </summary>
    private static readonly (byte Group, byte Slot)[] ArmorPieces =
    [
        (7, InventoryConstants.HelmSlot),
        (8, InventoryConstants.ArmorSlot),
        (9, InventoryConstants.PantsSlot),
        (10, InventoryConstants.GlovesSlot),
        (11, InventoryConstants.BootsSlot),
    ];

    /// <summary>
    /// Equips the weapon and the pieces of the armor set which the class can wear.
    /// </summary>
    /// <param name="context">The persistence context.</param>
    /// <param name="configuration">The game configuration, which defines the items.</param>
    /// <param name="character">The character, whose stat points are already spent.</param>
    /// <returns><c>True</c>, if the gear was equipped; <c>false</c>, if the character is too weak for it or the game doesn't have it.</returns>
    public bool TryEquip(IContext context, GameConfiguration configuration, Character character)
    {
        var weaponSlot = this.Weapon.Group == BowGroup ? InventoryConstants.RightHandSlot : InventoryConstants.LeftHandSlot;
        var pieces = ArmorPieces
            .Select(piece => (Definition: FindDefinition(piece.Group, this.ArmorSet), piece.Slot))
            .Append((Definition: FindDefinition(this.Weapon.Group, this.Weapon.Number), Slot: weaponSlot))
            .Where(piece => piece.Definition is not null)
            .ToList();
        if (pieces.All(p => p.Slot != weaponSlot) || pieces.All(p => p.Slot != InventoryConstants.ArmorSlot))
        {
            return false;
        }

        var items = pieces.Select(piece => CreateItem(context, piece.Definition!, piece.Slot)).ToList();
        if (items.Any(item => !MeetsRequirements(item, configuration, character)))
        {
            items.ForEach(item => context.Detach(item));
            return false;
        }

        items.ForEach(character.Inventory!.Items.Add);
        return true;

        ItemDefinition? FindDefinition(byte group, short? number)
            => configuration.Items.FirstOrDefault(d => d.Group == group && d.Number == number && d.QualifiedCharacters.Contains(character.CharacterClass!));
    }

    private static Item CreateItem(IContext context, ItemDefinition definition, byte slot)
    {
        var item = context.CreateNew<Item>();
        item.Definition = definition;
        item.ItemSlot = slot;
        item.Level = Math.Min(ItemLevel, definition.MaximumItemLevel);
        item.HasSkill = definition.Skill is not null;
        AddOption(ItemOptionTypes.Luck, 0);
        AddOption(ItemOptionTypes.Option, OptionLevel);
        item.Durability = item.GetMaximumDurabilityOfOnePiece();
        return item;

        void AddOption(ItemOptionType type, int level)
        {
            if (definition.PossibleItemOptions.SelectMany(o => o.PossibleOptions).FirstOrDefault(o => o.OptionType == type) is { } option)
            {
                var link = context.CreateNew<ItemOptionLink>();
                link.ItemOption = option;
                link.Level = level;
                item.ItemOptions.Add(link);
            }
        }
    }

    private static bool MeetsRequirements(Item item, GameConfiguration configuration, Character character)
        => item.GetRequirements(configuration).All(requirement =>
            requirement.Value <= (character.Attributes.FirstOrDefault(a => a.Definition == (BotProgression.TotalToBaseStat(requirement.Attr) ?? requirement.Attr))?.Value ?? 0));
}
