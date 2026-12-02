// <copyright file="BotFeatureResetWaitTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.GameLogic.Bots;

/// <summary>
/// Tests the wait of a game server which doesn't generate the bots for the reset of another game server.
/// </summary>
[TestFixture]
public class BotFeatureResetWaitTest
{
    private static readonly DateTime Start = new(2026, 12, 2, 13, 10, 30, DateTimeKind.Utc);

    /// <summary>
    /// Tests that the server waits right after the reset was requested, so it doesn't spawn the bots
    /// which the generating server is about to delete.
    /// </summary>
    [Test]
    public void WaitsWhileTheResetIsPending()
    {
        Assert.That(BotFeaturePlugIn.IsWaitingForReset(Start, Start), Is.True);
        Assert.That(BotFeaturePlugIn.IsWaitingForReset(Start, Start.AddMinutes(4)), Is.True);
    }

    /// <summary>
    /// Tests that the server stops waiting after the timeout, when it never sees the reset finish.
    /// </summary>
    [Test]
    public void StopsWaitingAfterTheTimeout()
    {
        Assert.That(BotFeaturePlugIn.IsWaitingForReset(Start, Start.AddMinutes(5)), Is.False);
    }
}
