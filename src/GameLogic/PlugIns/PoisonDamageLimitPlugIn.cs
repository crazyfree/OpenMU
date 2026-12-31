// <copyright file="PoisonDamageLimitPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Limits the damage which poison of a player deals to monsters.
/// </summary>
/// <remarks>
/// Poison takes a percentage of the current health and ignores the defense. Without a limit, the health of a boss
/// hardly matters, and weak characters can kill it with poison alone.
/// </remarks>
[PlugIn]
[Display(Name = nameof(PlugInResources.PoisonDamageLimitPlugIn_Name), Description = nameof(PlugInResources.PoisonDamageLimitPlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("A740DDFA-F777-40D1-9BA4-33C7C1CBB582")]
public class PoisonDamageLimitPlugIn : IFeaturePlugIn, ISupportCustomConfiguration<PoisonDamageLimitPlugInConfiguration>, ISupportDefaultCustomConfiguration, IDisabledByDefault
{
    /// <inheritdoc />
    public PoisonDamageLimitPlugInConfiguration? Configuration { get; set; }

    /// <inheritdoc />
    public object CreateDefaultConfig() => new PoisonDamageLimitPlugInConfiguration();

    /// <summary>
    /// Limits the damage of one poison tick, if the plugin is active and a player poisoned a monster.
    /// </summary>
    /// <param name="attacker">The attacker which applied the poison.</param>
    /// <param name="target">The poisoned target.</param>
    /// <param name="damage">The calculated damage of the tick.</param>
    /// <returns>The damage to apply.</returns>
    internal static float LimitDamage(IAttacker attacker, IAttackable target, float damage)
    {
        if (target is not AttackableNpcBase)
        {
            return damage;
        }

        var player = attacker as Player ?? (attacker as IPlayerSurrogate)?.Owner ?? (attacker as Monster)?.SummonedBy;
        return player?.GameContext.FeaturePlugIns.GetPlugIn<PoisonDamageLimitPlugIn>()?.Configuration is { } configuration
            ? Math.Min(damage, configuration.MaximumDamagePerTick)
            : damage;
    }
}
