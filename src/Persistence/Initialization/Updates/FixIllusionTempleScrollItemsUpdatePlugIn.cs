// <copyright file="FixIllusionTempleScrollItemsUpdatePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence.Initialization.Properties;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Gives the two Illusion Temple scroll items the sizes and names which the game client knows:
/// group 13, number 50 is the 1x2 "Illusion Sorcerer Covenant", number 51 (the event ticket) the 2x2 "Scroll of Blood".
/// </summary>
/// <remarks>
/// <see cref="IllusionTempleDataUpdatePlugIn"/> moved the ticket to number 51 by swapping the numbers of the two
/// item definitions, but their names and sizes moved along: the server had 50 as a 2x2 item and 51 as a 1x2 item,
/// while the client places them the other way round. An item which the client thinks is smaller than the server's
/// isn't shown in the inventory and can't be sold. This update keeps the numbers, which owned items, the merchant,
/// the chaos machine and the event already agree on, and corrects the sizes and names of the definitions in place.
/// The monster drops stay on the ticket, as they were.
/// </remarks>
[PlugIn]
[Display(Name = nameof(PlugInResources.FixIllusionTempleScrollItemsUpdatePlugIn_Name), Description = nameof(PlugInResources.FixIllusionTempleScrollItemsUpdatePlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("855C6CA3-E8A0-48C5-8B57-E9EEC46B1177")]
public class FixIllusionTempleScrollItemsUpdatePlugIn : UpdatePlugInBase
{
    /// <summary>
    /// The plug in name.
    /// </summary>
    internal const string PlugInName = "Fix Illusion Temple Scroll Items";

    /// <summary>
    /// The plug in description.
    /// </summary>
    internal const string PlugInDescription = "Gives the Illusion Temple scroll items the sizes and names the game client knows: item 13/50 becomes the 1x2 Illusion Sorcerer Covenant, item 13/51 (the ticket) the 2x2 Scroll of Blood. Before, the server had them the other way round, so the client showed the items in the wrong place and couldn't sell them. The item numbers stay, so owned items keep working.";

    /// <inheritdoc />
    public override string Name => PlugInName;

    /// <inheritdoc />
    public override string Description => PlugInDescription;

    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override bool IsMandatory => true;

    /// <inheritdoc />
    public override IEnumerable<UpdateDependency> DependsOn => [typeof(IllusionTempleDataUpdatePlugIn).GUID];

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    protected override async ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        var covenant = gameConfiguration.Items.FirstOrDefault(item => item is { Group: 13, Number: 50 });
        var scrollOfBlood = gameConfiguration.Items.FirstOrDefault(item => item is { Group: 13, Number: 51 });
        if (scrollOfBlood is not null && (scrollOfBlood.Width != 2 || scrollOfBlood.Height != 2))
        {
            await new IllusionTempleScrollStorageUpdate().RepositionTicketsAsync(context, gameConfiguration).ConfigureAwait(false);
        }

        if (covenant is not null)
        {
            covenant.Name = LocalizedString.FromResource(() => ItemNames.IllusionSorcererCovenant);
            covenant.Width = 1;
            covenant.Height = 2;
        }

        if (scrollOfBlood is not null)
        {
            scrollOfBlood.Name = LocalizedString.FromResource(() => ItemNames.ScrollOfBlood);
            scrollOfBlood.Width = 2;
            scrollOfBlood.Height = 2;

            // The drop groups of the ticket are described with its name, as the initialization does.
            foreach (var dropGroup in gameConfiguration.DropItemGroups.Where(group => group.PossibleItems.Contains(scrollOfBlood)))
            {
                dropGroup.Description = scrollOfBlood.Name + "+" + dropGroup.ItemLevel;
            }
        }
    }
}
