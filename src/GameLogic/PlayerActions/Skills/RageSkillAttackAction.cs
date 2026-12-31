// <copyright file="RageSkillAttackAction.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions.Skills;

using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.GameLogic.Views.World;
using MUnique.OpenMU.Pathfinding;

/// <summary>
/// Action for rage attacks.
/// </summary>
public class RageSkillAttackAction
{
    /// <summary>
    /// The maximum number of targets per attack.
    /// </summary>
    public const int MaximumTargetsPerAttack = 5;

    private const int HitsPerTarget = 2;

    private const short DarkSideSkillId = 263;
    private const short DarkSideStrengthenerSkillId = 559;

    /// <summary>
    /// Determines whether the skill is performed by this action. Such a skill hits several targets,
    /// although its <see cref="Skill.SkillType"/> is the one of a skill with a single target.
    /// </summary>
    /// <param name="skill">The skill.</param>
    /// <returns><c>true</c>, if the skill is performed by this action; otherwise, <c>false</c>.</returns>
    public static bool IsRageAreaSkill(Skill skill) => skill.Number is DarkSideSkillId or DarkSideStrengthenerSkillId;

    /// <summary>
    /// Selects the targets of a rage attack: the explicit target first, then the
    /// nearest other monsters around the <paramref name="searchCenter"/>.
    /// </summary>
    /// <param name="player">The attacking player.</param>
    /// <param name="explicitTarget">The explicit target, if any.</param>
    /// <param name="searchCenter">The point around which the additional targets are searched.</param>
    /// <param name="candidates">The attackables in range of the <paramref name="searchCenter"/>.</param>
    /// <returns>The selected targets, at most <see cref="MaximumTargetsPerAttack"/>.</returns>
    public static List<IAttackable> SelectTargets(IAttackable player, IAttackable? explicitTarget, Point searchCenter, IEnumerable<IAttackable> candidates)
    {
        var targets = new List<IAttackable>(MaximumTargetsPerAttack);
        if (explicitTarget is not null)
        {
            targets.Add(explicitTarget);
        }

        targets.AddRange(
            candidates
                .Where(t => t != explicitTarget && t != player)
                .Where(t => t is not Player)
                .OrderBy(t => t.GetDistanceTo(searchCenter))
                .Take(MaximumTargetsPerAttack - targets.Count));
        return targets;
    }

    /// <summary>
    /// Attacks the target with a rage skill.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="explicitTargetId">The explicit target identifier.</param>
    /// <param name="skillId">The skill identifier.</param>
    public async ValueTask AttackAsync(Player player, ushort explicitTargetId, ushort skillId)
    {
        var explicitTarget = player.GetObject(explicitTargetId) as IAttackable;
        if (player.SkillList is null || player.SkillList.GetSkill(skillId) is not { Skill: { } usedSkill } skill
                                     || (explicitTarget is not null && !explicitTarget.IsInRange(player.Position, usedSkill.Range)))
        {
            return;
        }

        await this.AttackAsync(player, explicitTarget, skill).ConfigureAwait(false);
    }

    /// <summary>
    /// Attacks the target with a rage skill, without checking the distance to it.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="explicitTarget">The explicit target, if any.</param>
    /// <param name="skill">The skill entry of the rage skill.</param>
    /// <param name="additionalTargetFilter">Restricts the additional targets, if it's not <c>null</c>.</param>
    /// <param name="consumesResources">
    /// If set to <c>true</c>, the player pays the costs of the skill (mana, ability), and the attack isn't performed without them.
    /// </param>
    public async ValueTask AttackAsync(Player player, IAttackable? explicitTarget, SkillEntry skill, Func<IAttackable, bool>? additionalTargetFilter = null, bool consumesResources = true)
    {
        if (player.CurrentMap is not { } map
            || skill.Skill is not { } usedSkill)
        {
            // Without a map, the player is changing it, e.g. by a warp.
            return;
        }

        var skillId = (ushort)usedSkill.Number;

        // The additional targets are searched around the explicit target, so the skill also hits
        // a group of monsters when the fighter attacks it from the maximum distance.
        var searchCenter = explicitTarget?.Position ?? player.Position;
        var targets = SelectTargets(
            player,
            explicitTarget,
            searchCenter,
            map.GetAttackablesInRange(searchCenter, usedSkill.Range)
                .Where(t => additionalTargetFilter is null || additionalTargetFilter(t)));

        await player.InvokeViewPlugInAsync<IShowRageAttackRangePlugIn>(p => p.ShowRageAttackRangeAsync(skillId, targets)).ConfigureAwait(false);

        if (!targets.Any())
        {
            return;
        }

        if (!await AttackActionValidator.CanAttackAsync(player, usedSkill).ConfigureAwait(false))
        {
            return;
        }

        // Validated last, so a rejected attack doesn't consume resources.
        if (consumesResources && !await player.TryConsumeForSkillAsync(skill).ConfigureAwait(false))
        {
            return;
        }

        if (explicitTarget is null)
        {
            await player.ForEachWorldObserverAsync<IShowRageAttackPlugIn>(p => p.ShowAttackAsync(player, targets.First(), skillId), true).ConfigureAwait(false);
        }

        bool isCombo = false;
        if (player.ComboState is { } comboState)
        {
            isCombo = await comboState.RegisterSkillAsync(usedSkill).ConfigureAwait(false);
            if (isCombo)
            {
                await player.ForEachWorldObserverAsync<IShowSkillAnimationPlugIn>(p => p.ShowComboAnimationAsync(player, explicitTarget), true).ConfigureAwait(false);
            }
        }

        _ = this.RunAttacksAsync(player, skill, targets, isCombo);
    }

    private async ValueTask RunAttacksAsync(Player player, SkillEntry skill, List<IAttackable> targets, bool isCombo)
    {
        try
        {
            for (int i = 0; i < HitsPerTarget; i++)
            {
                await Task.Delay(200).ConfigureAwait(false);
                foreach (var target in targets)
                {
                    await target.AttackByAsync(player, skill, isCombo).ConfigureAwait(false);
                }
            }
        }
        catch (Exception ex)
        {
            player.Logger.LogError(ex, "Error running rage attack.");
        }
    }
}