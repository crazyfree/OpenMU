// <copyright file="SummonedMonsterIntelligence.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.NPC;

/// <summary>
/// The intelligence for a summoned monster.
/// It's basically the same as for the <see cref="BasicMonsterIntelligence"/>, but chooses monsters as targets.
/// </summary>
public sealed class SummonedMonsterIntelligence : BasicMonsterIntelligence
{
    /// <summary>
    /// The maximum distance between the owner and a target.
    /// </summary>
    private const int TargetRange = 8;

    /// <summary>
    /// The distance to the owner from which on a summon without a target follows it.
    /// </summary>
    private const int FollowDistance = 2;

    /// <summary>
    /// Initializes a new instance of the <see cref="SummonedMonsterIntelligence"/> class.
    /// </summary>
    /// <param name="owner">The owner.</param>
    public SummonedMonsterIntelligence(Player owner)
    {
        this.Owner = owner;

        // Summons should be allowed to walk within safezones to follow their owner.
        this.CanWalkOnSafezone = true;
    }

    /// <summary>
    /// Gets the owner of the summoned monster.
    /// </summary>
    public Player Owner { get; }

    /// <inheritdoc />
    /// <remarks>
    /// The targets are chosen by their distance to the owner, so the view range of the summon doesn't matter.
    /// Otherwise, a summon with a short view range would wander around instead of walking to its target.
    /// </remarks>
    protected override int PursuitRange => (2 * TargetRange) + this.Monster.Definition.AttackRange;

    /// <inheritdoc />
    public override void RegisterHit(IAttacker attacker)
    {
        if (attacker == this.Owner)
        {
            // Never attack the owner.
            return;
        }

        if (this.CurrentTarget is null
            || attacker.IsInRange(this.Npc.Position, this.Npc.Definition.AttackRange))
        {
            base.RegisterHit(attacker);
        }
    }

    /// <summary>
    /// Determines whether a summon picks the object as its target by itself: a living monster which is
    /// nobody's summon. Guards are spawned as monsters too, but they can't be damaged, so a summon which
    /// picked one would hit it forever and ignore the monsters around its owner.
    /// </summary>
    /// <param name="candidate">The object in range of the owner.</param>
    /// <returns><c>true</c> if the summon may pick it as its target.</returns>
    internal static bool IsTarget(IAttackable candidate)
    {
        return candidate is Monster { SummonedBy: null, IsAlive: true, Definition.ObjectKind: NpcObjectKind.Monster };
    }

    /// <inheritdoc />
    protected override ValueTask<IAttackable?> SearchNextTargetAsync()
    {
        var currentMap = this.Owner.CurrentMap;

        // The search radius is centered on the owner, but sight is checked from the
        // summon itself: it only attacks what it can actually see, and otherwise
        // approaches the nearest target instead of idling.
        var nextTarget = NpcTargetSelection.GetNearestPreferVisible(
            currentMap?.GetAttackablesInRange(this.Owner.Position, TargetRange)
                .Where(IsTarget)
                .OfType<NonPlayerCharacter>()
            ?? [],
            this.Npc,
            candidate => candidate.GetDistanceTo(this.Owner));

        return ValueTask.FromResult((IAttackable?)nextTarget);
    }

    /// <inheritdoc />
    protected override bool IsValidTarget(IAttackable target) => this.IsNearOwner(target) && base.IsValidTarget(target);

    /// <inheritdoc />
    protected override async ValueTask<bool> CanAttackAsync()
    {
        // With a target, the summon has to be able to reach every place from which it can attack it.
        // When the owner walks away from the target, the summon follows.
        var isNearEnough = this.CurrentTarget is { IsAlive: true } currentTarget && this.IsNearOwner(currentTarget)
            ? this.Npc.IsInRange(this.Owner.Position, TargetRange + this.Monster.Definition.AttackRange)
            : this.Owner.GetDistanceTo(this.Npc) <= FollowDistance;
        if (!isNearEnough && this.Owner.IsAlive)
        {
            // follow the player
            var target = this.Monster.CurrentMap!.Terrain.GetRandomCoordinate(this.Owner.Position, 2);
            if (this.Monster.Observers.Contains(this.Owner))
            {
                await this.Monster.WalkToAsync(target).ConfigureAwait(false);
            }
            else
            {
                await this.Monster.MoveAsync(target).ConfigureAwait(false);
            }

            return false;
        }

        return true;
    }

    private bool IsNearOwner(IAttackable target) => target.IsInRange(this.Owner.Position, TargetRange);
}