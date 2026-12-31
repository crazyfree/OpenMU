// <copyright file="AppearanceSerializerCacheTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Runtime.CompilerServices;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameServer.RemoteView;

/// <summary>
/// Tests the caches of the appearance serializers.
/// </summary>
[TestFixture]
public class AppearanceSerializerCacheTest
{
    private static readonly IAppearanceSerializer[] Serializers =
    [
        new AppearanceSerializer(),
        new AppearanceSerializer075(),
        new AppearanceSerializer095(),
        new AppearanceSerializerExtended(),
    ];

    /// <summary>
    /// Tests that the cached appearance of a player doesn't keep the player alive.
    /// </summary>
    /// <param name="serializer">The serializer.</param>
    [TestCaseSource(nameof(Serializers))]
    public async ValueTask CacheDoesNotKeepPlayerAliveAsync(IAppearanceSerializer serializer)
    {
        var reference = await SerializeAndDisposePlayerAsync(serializer).ConfigureAwait(false);

        CollectibleAssert.IsCollected(reference, "disposed player");
    }

    /// <summary>
    /// Tests that the cached data is used until the appearance changes.
    /// </summary>
    /// <param name="serializer">The serializer.</param>
    [TestCaseSource(nameof(Serializers))]
    public async ValueTask CacheIsUsedUntilAppearanceChangesAsync(IAppearanceSerializer serializer)
    {
        await using var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var original = Serialize(serializer, player);
        player.SelectedCharacter!.CharacterClass = new Persistence.BasicModel.CharacterClass { Number = (byte)(player.SelectedCharacter.CharacterClass!.Number + 4) };

        var cached = Serialize(serializer, player);
        player.OnAppearanceChanged();
        var updated = Serialize(serializer, player);

        Assert.That(cached, Is.EqualTo(original));
        Assert.That(updated, Is.Not.EqualTo(original));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async ValueTask<WeakReference> SerializeAndDisposePlayerAsync(IAppearanceSerializer serializer)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        Serialize(serializer, player);
        await player.DisposeAsync().ConfigureAwait(false);
        Serialize(serializer, player); // e.g. by an observer which is just about to show the player
        return new WeakReference(player);
    }

    private static byte[] Serialize(IAppearanceSerializer serializer, Player player)
    {
        var data = new byte[serializer.NeededSpace];
        serializer.WriteAppearanceData(data, player.AppearanceData, true);
        return data;
    }
}
