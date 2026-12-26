// <copyright file="NewPlayerExperiencePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System.ComponentModel.DataAnnotations;
using System.Runtime.InteropServices;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Multiplies the experience of new players on the game servers without PvP.
/// </summary>
/// <remarks>
/// An attribute grant of the account can't do that, because it's valid on every game server.
/// </remarks>
[PlugIn]
[Display(Name = nameof(PlugInResources.NewPlayerExperiencePlugIn_Name), Description = nameof(PlugInResources.NewPlayerExperiencePlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("6442C435-A58F-4D7F-A98A-515FBD91A25E")]
public class NewPlayerExperiencePlugIn : IExperienceCalculationPlugIn, ISupportCustomConfiguration<NewPlayerExperiencePlugInConfiguration>, ISupportDefaultCustomConfiguration, IDisabledByDefault
{
    /// <inheritdoc />
    public NewPlayerExperiencePlugInConfiguration? Configuration { get; set; }

    /// <inheritdoc />
    public ValueTask CalculateExperienceAsync(Player player, ExperienceCalculationArgs args)
    {
        if (!player.GameContext.PvpEnabled
            && this.Configuration is { ExperienceMultiplier: > 1.0 } configuration
            && player.Account is { IsBot: false, IsTemplate: false } account
            && IsNew(account, configuration))
        {
            args.Experience *= configuration.ExperienceMultiplier;
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public object CreateDefaultConfig() => new NewPlayerExperiencePlugInConfiguration();

    private static bool IsNew(Account account, NewPlayerExperiencePlugInConfiguration configuration)
    {
        // Depending on how the account was loaded, the timestamp may have been converted to the local time.
        var registrationDate = account.RegistrationDate.Kind == DateTimeKind.Local
            ? account.RegistrationDate.ToUniversalTime()
            : account.RegistrationDate;

        return registrationDate >= configuration.RegisteredSinceUtc
            && (DateTime.UtcNow - registrationDate).TotalDays < configuration.DurationInDays;
    }
}
