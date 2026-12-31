// <copyright file="MiniGameOpeningStateRequestHandlerPlugInTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameServer.MessageHandler.MiniGames;

/// <summary>
/// Tests for the <see cref="MiniGameOpeningStateRequestHandlerPlugIn"/>.
/// </summary>
[TestFixture]
public class MiniGameOpeningStateRequestHandlerPlugInTest
{
    /// <summary>
    /// Both numbers which game clients use for the illusion temple are understood.
    /// </summary>
    /// <param name="requestedType">The requested type.</param>
    [TestCase(Network.Packets.MiniGameType.CursedTemple)]
    [TestCase(Network.Packets.MiniGameType.IllusionTemple)]
    public void IllusionTempleIsUnderstood(Network.Packets.MiniGameType requestedType)
    {
        Assert.That(MiniGameOpeningStateRequestHandlerPlugIn.Convert(requestedType), Is.EqualTo(MiniGameType.IllusionTemple));
    }
}
