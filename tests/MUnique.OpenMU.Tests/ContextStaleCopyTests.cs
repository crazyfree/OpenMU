// <copyright file="ContextStaleCopyTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.DataModel.Composition;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.EntityFramework;

/// <summary>
/// Tests that a context can receive an item, although it still tracks an outdated copy of the same item.
/// </summary>
/// <remarks>
/// Before, the attachment failed after a trade was committed already. The received item was then found again by
/// the change detection of every following save, so the player couldn't be saved anymore until the next login.
/// </remarks>
[TestFixture]
public class ContextStaleCopyTests
{
    /// <summary>
    /// The ways how a context receives an item.
    /// </summary>
    public enum ReceiveMethod
    {
        /// <summary>
        /// Received by a trade.
        /// </summary>
        AttachWithoutParent,

        /// <summary>
        /// Received by a pickup or a personal store.
        /// </summary>
        Attach,

        /// <summary>
        /// Received with its unsaved changes.
        /// </summary>
        TakeOver,
    }

    /// <summary>
    /// The received item replaces the outdated copy, which lies in the same storage, and the changes can be detected afterwards.
    /// </summary>
    /// <param name="method">The way how the item is received.</param>
    [Test]
    public void ReceivedItemReplacesCopyInSameStorage([Values] ReceiveMethod method)
    {
        using var dbContext = new StaleCopyDbContext();
        using var context = new TestContext(dbContext);
        var (storage, copy, other) = TrackStorageWithCopy(dbContext);
        var received = CreateItem(copy.Id, copy.Options.Single().Id);
        AddTo(storage, received);

        Receive(context, received, method);

        Assert.DoesNotThrow(dbContext.ChangeTracker.DetectChanges);
        AssertOnlyReceivedIsTracked(dbContext, received, copy);
        Assert.That(storage.Items, Has.Count.EqualTo(2));
        Assert.That(storage.Items.Any(i => ReferenceEquals(i, received)), Is.True);
        Assert.That(storage.Items.Any(i => ReferenceEquals(i, other)), Is.True);
        Assert.That(dbContext.Entry(other).State, Is.EqualTo(EntityState.Unchanged));
        Assert.That(dbContext.ChangeTracker.Entries().Any(e => e.State == EntityState.Deleted), Is.False);
    }

    /// <summary>
    /// The outdated copy may lie in another storage of the player, e.g. in the vault.
    /// </summary>
    /// <param name="method">The way how the item is received.</param>
    [Test]
    public void ReceivedItemReplacesCopyInOtherStorage([Values] ReceiveMethod method)
    {
        using var dbContext = new StaleCopyDbContext();
        using var context = new TestContext(dbContext);
        var (vault, copy, other) = TrackStorageWithCopy(dbContext);
        var inventory = new TrackedStorage { Id = Guid.NewGuid() };
        dbContext.Attach(inventory);
        var received = CreateItem(copy.Id, copy.Options.Single().Id);
        AddTo(inventory, received);

        Receive(context, received, method);

        Assert.DoesNotThrow(dbContext.ChangeTracker.DetectChanges);
        AssertOnlyReceivedIsTracked(dbContext, received, copy);
        Assert.That(vault.Items.Single(), Is.SameAs(other));
        Assert.That(inventory.Items.Single(), Is.SameAs(received));
        Assert.That(received.StorageId, Is.EqualTo(inventory.Id));
    }

    /// <summary>
    /// Receiving an item which the context tracks already keeps its unsaved changes when it's attached by a pickup.
    /// </summary>
    [Test]
    public void AttachingTrackedItemKeepsItsChanges()
    {
        using var dbContext = new StaleCopyDbContext();
        using var context = new TestContext(dbContext);
        var (storage, item, _) = TrackStorageWithCopy(dbContext);
        item.Level = 7;

        context.Attach(item);

        dbContext.ChangeTracker.DetectChanges();
        Assert.That(dbContext.Entry(item).Property(i => i.Level).IsModified, Is.True);
        Assert.That(storage.Items, Has.Count.EqualTo(2));
    }

    private static void Receive(TestContext context, TrackedItem item, ReceiveMethod method)
    {
        switch (method)
        {
            case ReceiveMethod.AttachWithoutParent:
                context.AttachWithoutParent(item);
                break;
            case ReceiveMethod.Attach:
                context.Attach(item);
                break;
            default:
                using (var previousDbContext = new StaleCopyDbContext())
                using (var previous = new TestContext(previousDbContext))
                {
                    previous.AttachWithoutParent(item);
                    context.TakeOver(item, previous);
                }

                break;
        }
    }

    private static void AssertOnlyReceivedIsTracked(StaleCopyDbContext dbContext, TrackedItem received, TrackedItem copy)
    {
        Assert.That(dbContext.ChangeTracker.Entries<TrackedItem>().Single(e => e.Entity.Id == received.Id).Entity, Is.SameAs(received));
        Assert.That(dbContext.ChangeTracker.Entries<TrackedOption>().Single().Entity, Is.SameAs(received.Options.Single()));
        Assert.That(dbContext.Entry(copy).State, Is.EqualTo(EntityState.Detached));
    }

    private static (TrackedStorage Storage, TrackedItem Copy, TrackedItem Other) TrackStorageWithCopy(StaleCopyDbContext dbContext)
    {
        var storage = new TrackedStorage { Id = Guid.NewGuid() };
        var copy = CreateItem(Guid.NewGuid(), Guid.NewGuid());
        var other = new TrackedItem { Id = Guid.NewGuid() };
        AddTo(storage, copy);
        AddTo(storage, other);
        dbContext.Attach(storage);
        return (storage, copy, other);
    }

    private static TrackedItem CreateItem(Guid id, Guid optionId)
    {
        var item = new TrackedItem { Id = id };
        item.Options.Add(new TrackedOption { Id = optionId, Item = item });
        return item;
    }

    private static void AddTo(TrackedStorage storage, TrackedItem item)
    {
        storage.Items.Add(item);
        item.StorageId = storage.Id;
    }

    private sealed class TestContext : EntityFrameworkContextBase
    {
        public TestContext(DbContext context)
            : base(context, null!, false, null, NullLogger.Instance)
        {
        }
    }

    private sealed class StaleCopyDbContext : DbContext
    {
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            // No database calls are made. The deliberately unreachable port prevents
            // the test from connecting to a real PostgreSQL server.
            optionsBuilder.UseNpgsql("Host=127.0.0.1;Port=1;Database=stale_copy_no_connection;Username=none;Password=none");
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<TrackedItem>().HasKey(i => i.Id);
            modelBuilder.Entity<TrackedStorage>().HasKey(s => s.Id);
            modelBuilder.Entity<TrackedOption>().HasKey(o => o.Id);

            // Like in the context of a player, the item has no navigation to its storage.
            modelBuilder.Entity<TrackedStorage>().HasMany(s => s.Items).WithOne().HasForeignKey(i => i.StorageId);
            modelBuilder.Entity<TrackedOption>().HasOne(o => o.Item).WithMany(i => i.Options);
        }
    }

    private sealed class TrackedStorage
    {
        public Guid Id { get; set; }

        public ICollection<TrackedItem> Items { get; } = new List<TrackedItem>();
    }

    private sealed class TrackedItem : IIdentifiable
    {
        public Guid Id { get; set; }

        public byte Level { get; set; }

        public Guid? StorageId { get; set; }

        [MemberOfAggregate]
        public ICollection<TrackedOption> Options { get; } = new List<TrackedOption>();

        // Like the persistent items, which are equal when they have the same id.
        public override bool Equals(object? obj) => obj is TrackedItem other && other.Id == this.Id;

        public override int GetHashCode() => this.Id.GetHashCode();
    }

    private sealed class TrackedOption
    {
        public Guid Id { get; set; }

        public TrackedItem? Item { get; set; }
    }
}
