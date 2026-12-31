// <copyright file="PartyPasswordChatCommandPlugInTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.ComponentModel;
using System.Runtime.InteropServices;
using Moq;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;
using MUnique.OpenMU.GameLogic.Properties;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.Interfaces;

/// <summary>
/// Tests for the <see cref="PartyPasswordChatCommandPlugIn"/>.
/// </summary>
[TestFixture]
public class PartyPasswordChatCommandPlugInTest
{
    private readonly PartyPasswordChatCommandPlugIn _plugIn = new();

    private IGameContext _gameContext = null!;

    /// <summary>
    /// Sets up a new game context.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this._gameContext = GameContextTestHelper.CreateGameContext();
    }

    /// <summary>
    /// Tests that a player joins a leader who has no party yet, and that the leader becomes the party master.
    /// The name of the leader isn't case sensitive.
    /// </summary>
    /// <param name="command">The command.</param>
    [TestCase("/setpt Leader abc1")]
    [TestCase("/setpt leader abc1")]
    [TestCase("/setpt  Leader  abc1 ")]
    public async ValueTask JoinCreatesPartyAsync(string command)
    {
        var leader = await this.CreatePlayerAsync("Leader").ConfigureAwait(false);
        var player = await this.CreatePlayerAsync("Joiner").ConfigureAwait(false);

        await this._plugIn.HandleCommandAsync(leader, "/setpt abc1").ConfigureAwait(false);
        await this._plugIn.HandleCommandAsync(player, command).ConfigureAwait(false);

        AssertMessage(leader, nameof(PlayerMessage.PartyPasswordSet), "Leader", "abc1");
        AssertMessage(player, nameof(PlayerMessage.PartyPasswordJoined), "Leader");
        Assert.That(player.Party, Is.Not.Null);
        Assert.That(player.Party, Is.SameAs(leader.Party));
        Assert.That(player.Party!.PartyMaster, Is.SameAs(leader));
    }

    /// <summary>
    /// Tests that a wrong password, also one with other casing, is refused with its own message.
    /// </summary>
    /// <param name="password">The password.</param>
    [TestCase("wrong")]
    [TestCase("ABC1")]
    [TestCase("a/b")]
    [TestCase("off")]
    public async ValueTask WrongPasswordAsync(string password)
    {
        var leader = await this.CreatePlayerAsync("Leader").ConfigureAwait(false);
        var player = await this.CreatePlayerAsync("Joiner").ConfigureAwait(false);
        await this._plugIn.HandleCommandAsync(leader, "/setpt abc1").ConfigureAwait(false);

        await this._plugIn.HandleCommandAsync(player, $"/setpt Leader {password}").ConfigureAwait(false);

        AssertMessage(player, nameof(PlayerMessage.PartyPasswordWrong), "Leader");
        Assert.That(player.Party, Is.Null);
        Assert.That(leader.Party, Is.Null);
        Assert.That(this._gameContext.PartyManager.GetPartyPassword("Joiner"), Is.Null);
    }

    /// <summary>
    /// Tests that an unknown leader name is refused with its own message.
    /// </summary>
    [Test]
    public async ValueTask WrongLeaderNameAsync()
    {
        var player = await this.CreatePlayerAsync("Joiner").ConfigureAwait(false);

        await this._plugIn.HandleCommandAsync(player, "/setpt Nobody abc1").ConfigureAwait(false);

        AssertMessage(player, nameof(PlayerMessage.PartyPasswordLeaderNotFound), "Nobody");
        Assert.That(player.Party, Is.Null);
    }

    /// <summary>
    /// Tests that nobody can join a leader who never opened the party, or closed it again.
    /// </summary>
    /// <param name="wasOpen">If set to <c>true</c>, the party was opened before.</param>
    [TestCase(true)]
    [TestCase(false)]
    public async ValueTask ClosedPartyAsync(bool wasOpen)
    {
        var leader = await this.CreatePlayerAsync("Leader").ConfigureAwait(false);
        var player = await this.CreatePlayerAsync("Joiner").ConfigureAwait(false);
        if (wasOpen)
        {
            await this._plugIn.HandleCommandAsync(leader, "/setpt abc1").ConfigureAwait(false);
        }

        await this._plugIn.HandleCommandAsync(leader, "/setpt OFF").ConfigureAwait(false);
        await this._plugIn.HandleCommandAsync(player, "/setpt Leader abc1").ConfigureAwait(false);

        AssertMessage(leader, wasOpen ? nameof(PlayerMessage.PartyPasswordRemoved) : nameof(PlayerMessage.PartyPasswordNotSet));
        AssertMessage(player, nameof(PlayerMessage.PartyPasswordNotOpen), "Leader");
        Assert.That(player.Party, Is.Null);
    }

    /// <summary>
    /// Tests that two leaders can use the same password, and the name decides which party is joined.
    /// </summary>
    [Test]
    public async ValueTask SamePasswordOfTwoLeadersAsync()
    {
        var leader1 = await this.CreatePlayerAsync("Leader1").ConfigureAwait(false);
        var leader2 = await this.CreatePlayerAsync("Leader2").ConfigureAwait(false);
        var player = await this.CreatePlayerAsync("Joiner").ConfigureAwait(false);
        await this._plugIn.HandleCommandAsync(leader1, "/setpt 1234").ConfigureAwait(false);
        await this._plugIn.HandleCommandAsync(leader2, "/setpt 1234").ConfigureAwait(false);

        await this._plugIn.HandleCommandAsync(player, "/setpt Leader2 1234").ConfigureAwait(false);

        Assert.That(leader1.Party, Is.Null);
        Assert.That(player.Party, Is.Not.Null);
        Assert.That(player.Party, Is.SameAs(leader2.Party));
    }

    /// <summary>
    /// Tests that invalid passwords don't open a party.
    /// </summary>
    /// <param name="password">The password.</param>
    [TestCase("12345678901")]
    [TestCase("ab-c")]
    [TestCase("mậtkhẩu")]
    [TestCase("a=b")]
    public async ValueTask InvalidPasswordAsync(string password)
    {
        var leader = await this.CreatePlayerAsync("Leader").ConfigureAwait(false);

        await this._plugIn.HandleCommandAsync(leader, $"/setpt {password}").ConfigureAwait(false);

        AssertMessage(leader, nameof(PlayerMessage.PartyPasswordInvalid), 10);
        Assert.That(this._gameContext.PartyManager.GetPartyPassword("Leader"), Is.Null);
    }

    /// <summary>
    /// Tests that the usage is shown for a wrong number of arguments.
    /// </summary>
    /// <param name="command">The command.</param>
    [TestCase("/setpt")]
    [TestCase("/setpt Leader abc 1")]
    public async ValueTask UsageAsync(string command)
    {
        var player = await this.CreatePlayerAsync("Joiner").ConfigureAwait(false);

        await this._plugIn.HandleCommandAsync(player, command).ConfigureAwait(false);

        AssertMessage(player, nameof(PlayerMessage.PartyPasswordUsage));
    }

    /// <summary>
    /// Tests that a player can neither join its own party nor a second one.
    /// </summary>
    [Test]
    public async ValueTask OwnAndSecondPartyAsync()
    {
        var leader = await this.CreatePlayerAsync("Leader").ConfigureAwait(false);
        var otherLeader = await this.CreatePlayerAsync("Other").ConfigureAwait(false);
        var player = await this.CreatePlayerAsync("Joiner").ConfigureAwait(false);
        await this._plugIn.HandleCommandAsync(leader, "/setpt 1").ConfigureAwait(false);
        await this._plugIn.HandleCommandAsync(otherLeader, "/setpt 1").ConfigureAwait(false);

        await this._plugIn.HandleCommandAsync(leader, "/setpt Leader 1").ConfigureAwait(false);
        await this._plugIn.HandleCommandAsync(player, "/setpt Leader 1").ConfigureAwait(false);
        var party = player.Party;
        await this._plugIn.HandleCommandAsync(player, "/setpt Other 1").ConfigureAwait(false);

        AssertMessage(leader, nameof(PlayerMessage.PartyPasswordOwnParty));
        AssertMessage(player, nameof(PlayerMessage.PartyPasswordAlreadyInParty));
        Assert.That(party, Is.Not.Null);
        Assert.That(player.Party, Is.SameAs(party));
        Assert.That(otherLeader.Party, Is.Null);
    }

    /// <summary>
    /// Tests that players who join at the same time end up in the same party, and the surplus one is told that it's full.
    /// </summary>
    [Test]
    public async ValueTask ConcurrentJoinsAndFullPartyAsync()
    {
        var leader = await this.CreatePlayerAsync("Leader").ConfigureAwait(false);
        await this._plugIn.HandleCommandAsync(leader, "/setpt 1").ConfigureAwait(false);
        var players = new List<Player>();
        for (var i = 0; i < 5; i++)
        {
            players.Add(await this.CreatePlayerAsync($"Joiner{i}").ConfigureAwait(false));
        }

        await Task.WhenAll(players.Select(p => Task.Run(async () => await this._plugIn.HandleCommandAsync(p, "/setpt Leader 1").ConfigureAwait(false)))).ConfigureAwait(false);

        Assert.That(leader.Party!.PartyList, Has.Count.EqualTo(5));
        Assert.That(players.Count(p => p.Party == leader.Party), Is.EqualTo(4));
        AssertMessage(players.Single(p => p.Party is null), nameof(PlayerMessage.PartyPasswordPartyFull), "Leader");
    }

    /// <summary>
    /// Tests that a member can't open the party of its leader, and that its own password is removed when it joins.
    /// </summary>
    [Test]
    public async ValueTask MemberHasNoPasswordAsync()
    {
        var leader = await this.CreatePlayerAsync("Leader").ConfigureAwait(false);
        var player = await this.CreatePlayerAsync("Joiner").ConfigureAwait(false);
        await this._plugIn.HandleCommandAsync(leader, "/setpt 1").ConfigureAwait(false);
        await this._plugIn.HandleCommandAsync(player, "/setpt 2").ConfigureAwait(false);

        await this._plugIn.HandleCommandAsync(player, "/setpt Leader 1").ConfigureAwait(false);
        await this._plugIn.HandleCommandAsync(player, "/setpt 3").ConfigureAwait(false);

        AssertMessage(player, nameof(PlayerMessage.YouAreNotPartyMaster));
        Assert.That(this._gameContext.PartyManager.GetPartyPassword("Joiner"), Is.Null);
        Assert.That(this._gameContext.PartyManager.GetPartyPassword("Leader"), Is.EqualTo("1"));
    }

    /// <summary>
    /// Tests that the party stays open when the leader continues as offline player.
    /// </summary>
    /// <param name="withMember">If set to <c>true</c>, the leader already has a party member.</param>
    [TestCase(true)]
    [TestCase(false)]
    public async ValueTask OfflineLeaderAsync(bool withMember)
    {
        var leader = await this.CreatePlayerAsync("Leader").ConfigureAwait(false);
        var member = await this.CreatePlayerAsync("Member").ConfigureAwait(false);
        var player = await this.CreatePlayerAsync("Joiner").ConfigureAwait(false);
        await this._plugIn.HandleCommandAsync(leader, "/setpt 1").ConfigureAwait(false);
        if (withMember)
        {
            await this._plugIn.HandleCommandAsync(member, "/setpt Leader 1").ConfigureAwait(false);
        }

        await leader.RemoveFromGameAsync().ConfigureAwait(false);
        await this._plugIn.HandleCommandAsync(player, "/setpt Leader 1").ConfigureAwait(false);
        AssertMessage(player, nameof(PlayerMessage.PartyPasswordLeaderNotFound), "Leader");

        var offlineLeader = await PlayerTestHelper.CreateOfflineLevelingPlayerAsync(this._gameContext).ConfigureAwait(false);
        await this.RegisterAsync(offlineLeader, "Leader").ConfigureAwait(false);
        await this._gameContext.PartyManager.OnMemberReconnectedAsync(offlineLeader).ConfigureAwait(false);
        await this._plugIn.HandleCommandAsync(player, "/setpt Leader 1").ConfigureAwait(false);

        Assert.That(player.Party, Is.Not.Null);
        Assert.That(player.Party, Is.SameAs(offlineLeader.Party));
        Assert.That(player.Party!.PartyMaster, Is.SameAs(offlineLeader));
        Assert.That(player.Party.PartyList, Has.Count.EqualTo(withMember ? 3 : 2));
    }

    /// <summary>
    /// Tests that the plugins which deny parties, e.g. between different gens, also apply to joining by password.
    /// </summary>
    [Test]
    public async ValueTask DeniedByPlugInAsync()
    {
        var leader = await this.CreatePlayerAsync("Leader").ConfigureAwait(false);
        var player = await this.CreatePlayerAsync("Joiner").ConfigureAwait(false);
        this._gameContext.PlugInManager.RegisterPlugIn<IPartyRequestingPlugIn, DenyPartyPlugIn>();
        await this._plugIn.HandleCommandAsync(leader, "/setpt 1").ConfigureAwait(false);

        await this._plugIn.HandleCommandAsync(player, "/setpt Leader 1").ConfigureAwait(false);

        Assert.That(player.Party, Is.Null);
        Assert.That(leader.Party, Is.Null);
    }

    private static void AssertMessage(Player player, string key, params object[] args)
    {
        var expected = string.Format(player.Culture, PlayerMessage.ResourceManager.GetString(key, player.Culture)!, args);
        Mock.Get(player.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!)
            .Verify(p => p.ShowMessageAsync(expected, MessageType.BlueNormal), Times.AtLeastOnce);
    }

    private async ValueTask<Player> CreatePlayerAsync(string name)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync(this._gameContext).ConfigureAwait(false);
        await this.RegisterAsync(player, name).ConfigureAwait(false);
        return player;
    }

    /// <summary>
    /// Adds the player to the game context, so that its name is found until it leaves the game.
    /// </summary>
    private async ValueTask RegisterAsync(Player player, string name)
    {
        await this._gameContext.AddPlayerAsync(player).ConfigureAwait(false);
        player.SelectedCharacter!.Name = name;
        ((GameContext)this._gameContext).PlayersByCharacterName[name] = player;
    }

    /// <summary>
    /// A plugin which denies every party.
    /// </summary>
    [Guid("3C0B5C0E-6A0B-4B8C-9A53-0F2B7F4B1D66")]
    private sealed class DenyPartyPlugIn : IPartyRequestingPlugIn
    {
        /// <inheritdoc />
        public ValueTask PartyRequestingAsync(Player requester, Player target, CancelEventArgs eventArgs)
        {
            eventArgs.Cancel = true;
            return ValueTask.CompletedTask;
        }
    }
}
