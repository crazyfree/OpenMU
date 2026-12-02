// <copyright file="InitialMoneyPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.CharacterCreated;

using System.Runtime.InteropServices;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Gives every newly created character an amount of Zen in its inventory.
/// Characters which existed before don't get it.
/// </summary>
[PlugIn]
[Display(Name = "Initial Zen for new characters", Description = "Gives every newly created character the configured amount of Zen in its inventory.")]
[Guid("63258C67-9EDD-4E92-B4E3-5A7B3F6B57A3")]
public class InitialMoneyPlugIn : ICharacterCreatedPlugIn, ISupportCustomConfiguration<InitialMoneyPlugInConfiguration>, ISupportDefaultCustomConfiguration
{
    /// <inheritdoc/>
    public InitialMoneyPlugInConfiguration? Configuration { get; set; }

    /// <inheritdoc/>
    public void CharacterCreated(Account account, Character createdCharacter, IContext persistenceContext, GameConfiguration gameConfiguration, ILogger logger)
    {
        var amount = (this.Configuration ??= new InitialMoneyPlugInConfiguration()).Money;
        if (amount <= 0)
        {
            return;
        }

        createdCharacter.Inventory ??= persistenceContext.CreateNew<ItemStorage>();
        if (gameConfiguration.MaximumInventoryMoney > 0)
        {
            amount = Math.Min(amount, gameConfiguration.MaximumInventoryMoney);
        }

        createdCharacter.Inventory.Money = amount;
    }

    /// <inheritdoc/>
    public object CreateDefaultConfig() => new InitialMoneyPlugInConfiguration();
}
