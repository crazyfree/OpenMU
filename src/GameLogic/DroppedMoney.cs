// <copyright file="DroppedMoney.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic;

using System.Diagnostics;
using System.Threading;
using MUnique.OpenMU.Pathfinding;
using Nito.AsyncEx;

/// <summary>
/// Money which got dropped on the ground of a map.
/// </summary>
public sealed class DroppedMoney : AsyncDisposable, ILocateable
{
    /// <summary>
    /// Gets the pickup lock. Used to synchronize pick up requests from the players.
    /// </summary>
    private readonly AsyncLock _pickupLock;

    private readonly IReadOnlyList<MoneyShare> _shares;

    private readonly DateTime _dropTimestamp = DateTime.UtcNow;

    private Player? _owner;

    private Timer? _removeTimer;

    private bool _availableToPick = true;

    /// <summary>
    /// Initializes a new instance of the <see cref="DroppedMoney" /> class.
    /// </summary>
    /// <param name="amount">The amount.</param>
    /// <param name="position">The position where the item was dropped on the map.</param>
    /// <param name="map">The map.</param>
    /// <param name="shares">
    /// The part of the money which is reserved for each player, matching the experience they gained from the kill.
    /// When it's empty - for example for money from an item box - the money is split equally instead.
    /// </param>
    /// <param name="owner">
    /// The player for which the money is reserved for a short time, e.g. the player who opened an item box.
    /// When it's <c>null</c>, everyone can pick it up right away.
    /// </param>
    public DroppedMoney(uint amount, Point position, GameMap map, IReadOnlyList<MoneyShare>? shares = null, Player? owner = null)
    {
        this._owner = owner;
        this.Amount = amount;
        this._shares = shares ?? [];
        this._pickupLock = new();
        this.Position = position;
        this.CurrentMap = map;
        this._removeTimer = new Timer(this.OnTimerTimeout, null, (int)map.ItemDropDuration.TotalMilliseconds, Timeout.Infinite);
    }

    /// <summary>
    /// Gets the money item.
    /// </summary>
    public uint Amount { get; }

    /// <inheritdoc />
    public Point Position { get; set; }

    /// <summary>
    /// Gets or sets the identifier.
    /// </summary>
    public ushort Id { get; set; }

    /// <inheritdoc/>
    public GameMap CurrentMap { get; }

    /// <summary>
    /// Gets the time for which the money is reserved for its owner. It's the same as for items.
    /// </summary>
    internal TimeSpan OwnerPickupPriority { get; init; } = DroppedItem.TimeUntilDropIsFree;

    /// <summary>
    /// Determines whether the money is still reserved for another player.
    /// </summary>
    /// <param name="player">The player who wants to pick it up.</param>
    /// <returns><c>true</c>, if the player can't pick it up yet; otherwise, <c>false</c>.</returns>
    public bool IsReservedForAnotherPlayer(Player player)
    {
        return this._owner is { } owner
            && owner != player
            && DateTime.UtcNow < this._dropTimestamp.Add(this.OwnerPickupPriority);
    }

    /// <summary>
    /// Tries to pick the money by the specified player.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns>
    /// The success.
    /// </returns>
    /// <remarks>
    /// Can be overwritten, for example for quest items which dropped only for a specific player.
    /// </remarks>
    public async ValueTask<bool> TryPickUpByAsync(Player player)
    {
        player.Logger.LogDebug("Player {0} tries to pick up {1}", player, this);
        if (this.IsReservedForAnotherPlayer(player))
        {
            return false;
        }

        var owner = this._owner;
        using (await this._pickupLock.LockAsync().ConfigureAwait(false))
        {
            if (!this._availableToPick)
            {
                player.Logger.LogDebug("Picked up by another player in the mean time, Player {0}, Money {1}", player, this);
                return false;
            }

            this._availableToPick = false;
        }

        if (!this.TryGiveMoneyTo(player))
        {
            // Nobody got the money, so the drop is released again. Keeping it claimed would leave it
            // lying on the map, unpickable for everyone until it expires - and then lost.
            using (await this._pickupLock.LockAsync().ConfigureAwait(false))
            {
                this._availableToPick = true;
            }

            return false;
        }

        await this.DisposeAsync().ConfigureAwait(false);
        if (owner is not null)
        {
            player.Logger.LogInformation("Money picked up: {Player} picked up '{DroppedMoney}', dropped by {Owner}.", player, this, owner);
        }

        return true;
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return $"Money: {this.Amount} at {this.CurrentMap.Definition.Name} ({this.Position})";
    }

    /// <inheritdoc />
    protected override async ValueTask DisposeAsyncCore()
    {
        if (this._removeTimer is { } timer)
        {
            try
            {
                this._removeTimer = null;
                await timer.DisposeAsync().ConfigureAwait(false);
                await this.CurrentMap.RemoveAsync(this).ConfigureAwait(false);
                this._owner = null;
            }
            catch (Exception e)
            {
                Debug.Fail(e.Message, e.StackTrace);
            }
        }

        await base.DisposeAsyncCore().ConfigureAwait(false);
    }

    /// <summary>
    /// Tries to hand the money over to the player, or to its party. Returns <c>false</c> if it could not be
    /// given to anyone, e.g. because the receiver is already at the maximum inventory money.
    /// </summary>
    /// <param name="player">The player which picks the money up.</param>
    /// <returns><c>True</c>, if at least one player received money; Otherwise, <c>false</c>.</returns>
    private bool TryGiveMoneyTo(Player player)
    {
        if (player.Party is not { } party)
        {
            if (!MoneyDistribution.TryPay(player, this.Amount))
            {
                player.Logger.LogDebug("Money could not be added to the inventory, Player {0}, Money {1}", player, this);
                return false;
            }

            return true;
        }

        // Money of monsters has no owner - it can always be picked up, by strangers too. The recorded shares
        // only apply when the party which picks it up is the one which earned it; then the money
        // follows the experience. For anyone else there is no experience to follow, so it is split
        // equally between the picking party, just like money without any shares (e.g. an item box).
        // The picking player is always eligible, even when standing in a safezone: the safezone rule
        // keeps members who idle in town out of the split, but whoever picks the money up is right
        // there. Otherwise a party member picking up money in a safezone, with nobody else eligible,
        // could never take it.
        bool IsEligible(Player member) => member == player || party.IsEligibleForMoney(member, player);

        var earnedByThisParty = this._shares.Any(share => IsEligible(share.Player));
        var shares = earnedByThisParty
            ? this._shares
            : MoneyDistribution.CreateEqualShares(this.Amount, party.PartyList.OfType<Player>().ToList());

        var received = MoneyDistribution.TryPayShares(shares, IsEligible);
        if (!received)
        {
            player.Logger.LogDebug("No party member could take the money, Player {0}, Money {1}", player, this);
        }

        return received;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100:Avoid async void methods", Justification = "Catching all Exceptions.")]
    private async void OnTimerTimeout(object? state)
    {
        try
        {
            await this.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Debug.Fail(ex.Message, ex.StackTrace);
        }
    }
}