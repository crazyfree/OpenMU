// <copyright file="ItemOrigin.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic;

/// <summary>
/// Describes where a new item came from.
/// </summary>
/// <param name="Type">The way in which the item came into the game.</param>
/// <param name="Detail">The name of the quest, event or box, if there is one.</param>
/// <param name="SourceItems">The items it was made of or taken from. They may not exist anymore.</param>
public sealed record ItemOrigin(ItemOriginType Type, string? Detail = null, IReadOnlyCollection<Item>? SourceItems = null);
