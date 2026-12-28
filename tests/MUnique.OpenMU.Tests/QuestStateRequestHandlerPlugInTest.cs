// <copyright file="QuestStateRequestHandlerPlugInTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.GameLogic.Views.Quest;
using MUnique.OpenMU.GameServer.MessageHandler.Quests;
using MUnique.OpenMU.Network.Packets.ClientToServer;

/// <summary>
/// Tests for the <see cref="QuestStateRequestHandlerPlugIn"/>.
/// </summary>
[TestFixture]
public class QuestStateRequestHandlerPlugInTest
{
    /// <summary>
    /// A request for a quest which isn't active is answered with the list of active quests.
    /// </summary>
    [Test]
    public async ValueTask InactiveQuestRefreshesActiveQuestsAsync()
    {
        await using var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        Mock.Get(player.SelectedCharacter!).Setup(c => c.QuestStates).Returns(new List<DataModel.Entities.CharacterQuestState>());
        var activeQuests = Mock.Get(player.ViewPlugIns.GetPlugIn<ICurrentlyActiveQuestsPlugIn>()!);
        activeQuests.Invocations.Clear();
        var packet = new byte[QuestStateRequest.Length];
        _ = new QuestStateRequest(packet) { QuestGroup = 15, QuestNumber = 35 };

        await new QuestStateRequestHandlerPlugIn().HandlePacketAsync(player, packet).ConfigureAwait(false);

        activeQuests.Verify(v => v.ShowActiveQuestsAsync(), Times.Once);
    }
}
