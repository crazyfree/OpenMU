// <copyright file="AddStatChatCommandPlugInTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.Interfaces;

/// <summary>
/// Tests for the <see cref="AddStatChatCommandPlugIn"/>.
/// </summary>
[TestFixture]
public class AddStatChatCommandPlugInTest
{
    /// <summary>
    /// Adding zero points tells the player why it doesn't work.
    /// </summary>
    [Test]
    public async ValueTask ZeroPointsShowMessageAsync()
    {
        await using var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);

        await new AddStatChatCommandPlugIn().HandleCommandAsync(player, "/add str 0").ConfigureAwait(false);

        Mock.Get(player.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!)
            .Verify(v => v.ShowMessageAsync("Invalid amount of points - must be bigger than 0.", MessageType.BlueNormal), Times.Once);
    }
}
