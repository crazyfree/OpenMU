// <copyright file="CombatHandlerTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests.Offline;

using System.Runtime.InteropServices;
using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameServer.RemoteView.MuHelper;
using MUnique.OpenMU.Pathfinding;
using MonsterDefinition = MUnique.OpenMU.Persistence.BasicModel.MonsterDefinition;
using MonsterAttribute = MUnique.OpenMU.Persistence.BasicModel.MonsterAttribute;

/// <summary>
/// Tests for <see cref="CombatHandler"/>.
/// </summary>
[TestFixture]
public class CombatHandlerTests
{
    private IGameContext _gameContext = null!;
    private readonly Point _origin = new(100, 100);

    /// <summary>
    /// Sets up a fresh game context before each test.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this._gameContext = GameContextTestHelper.CreateGameContext();
    }

    /// <summary>
    /// Tests that <see cref="CombatHandler.PerformAttackAsync"/> moves closer to the target if out of range.
    /// </summary>
    [Test]
    public async ValueTask PerformAttackAsync_MovesCloserToTargetAsync()
    {
        // Arrange
        var player = await this.CreateOfflinePlayerAsync().ConfigureAwait(false);
        player.Position = this._origin;

        var monster = await this.CreateMonsterAsync(new Point(105, 105)).ConfigureAwait(false);
        await player.CurrentMap!.AddAsync(monster).ConfigureAwait(false);

        var config = new MuHelperSettings { HuntingRange = 10, FallbackBasicAttack = true };
        player.HuntingOrigin = this._origin;
        var movementHandler = new MovementHandler(player, config);

        var handler = new CombatHandler(player, config, movementHandler);

        // Act
        // The first call only acquires the target and turns towards it: a fresh target gets a small
        // randomized human-like reaction delay (up to 900 ms) before the bot engages, so we call
        // again after the delay has certainly elapsed.
        await handler.PerformAttackAsync().ConfigureAwait(false);
        await Task.Delay(1000).ConfigureAwait(false);
        await handler.PerformAttackAsync().ConfigureAwait(false);

        // Assert
        // Should have initiated a walk closer to the monster
        Assert.That(player.IsWalking, Is.True);
    }

    /// <summary>
    /// Tests that <see cref="CombatHandler.PerformAttackAsync"/> doesn't walk to a monster when the settings
    /// allow no attack at all, e.g. those of an elf which only buffs its party.
    /// </summary>
    [Test]
    public async ValueTask PerformAttackAsync_DoesNotFollowMonstersWithoutAnyAttackAsync()
    {
        // Arrange
        var player = await this.CreateOfflinePlayerAsync().ConfigureAwait(false);
        player.Position = this._origin;

        var monster = await this.CreateMonsterAsync(new Point(105, 105)).ConfigureAwait(false);
        await player.CurrentMap!.AddAsync(monster).ConfigureAwait(false);

        var config = new MuHelperSettings { HuntingRange = 10, BuffSkill0Id = 27, BuffSkill1Id = 28 };
        player.HuntingOrigin = this._origin;
        var handler = new CombatHandler(player, config, new MovementHandler(player, config));

        // Act
        // Same timing as in PerformAttackAsync_MovesCloserToTargetAsync, which walks towards the monster.
        await handler.PerformAttackAsync().ConfigureAwait(false);
        await Task.Delay(1000).ConfigureAwait(false);
        await handler.PerformAttackAsync().ConfigureAwait(false);

        // Assert
        Assert.That(player.IsWalking, Is.False);
        Assert.That(player.Position, Is.EqualTo(this._origin));
    }

    /// <summary>
    /// Tests that the dark side skill of the rage fighter hits several monsters like in the regular game,
    /// although its skill type is the one of a skill with a single target. It costs no mana, unlike the
    /// other skills of the class, and spares the summoned monsters of other players.
    /// </summary>
    /// <param name="skillNumber">The number of the skill.</param>
    /// <param name="expectedTargets">The expected number of hit monsters.</param>
    /// <param name="expectedHits">The expected number of hits on all monsters.</param>
    /// <param name="expectedMana">The expected mana after the attack.</param>
    [TestCase(263, 5, 10, 100)]
    [TestCase(559, 5, 10, 100)]
    [TestCase(260, 1, 1, 30)]
    public async ValueTask PerformAttackAsync_DarkSideHitsSeveralMonstersAsync(short skillNumber, int expectedTargets, int expectedHits, int expectedMana)
    {
        // Arrange
        var player = await this.CreateOfflinePlayerAsync().ConfigureAwait(false);
        player.Position = this._origin;
        player.HuntingOrigin = this._origin;
        player.IsAlive = true;
        player.Attributes![Stats.CurrentHealth] = 100;
        player.Attributes[Stats.CurrentMana] = 100;
        var skill = new Persistence.BasicModel.Skill { Number = skillNumber, SkillType = SkillType.DirectHit, Range = 4, Target = SkillTarget.Explicit, DamageType = DamageType.Physical, AttackDamage = 20 };
        skill.ConsumeRequirements.Add(new Persistence.BasicModel.AttributeRequirement { Attribute = Stats.CurrentMana, MinimumValue = 70 });
        await player.SkillList!.AddLearnedSkillAsync(skill).ConfigureAwait(false);

        var hits = new HitRecorder();
        this._gameContext.PlugInManager.RegisterPlugInAtPlugInPoint<IAttackableGotHitPlugIn>(hits);
        for (var i = 0; i < 6; i++)
        {
            var monster = await this.CreateMonsterAsync(new Point((byte)(this._origin.X + 1 + (i % 3)), (byte)(this._origin.Y + (i / 3)))).ConfigureAwait(false);
            await player.CurrentMap!.AddAsync(monster).ConfigureAwait(false);
        }

        var owner = await PlayerTestHelper.CreatePlayerAsync(this._gameContext).ConfigureAwait(false);
        var summon = await this.CreateMonsterAsync(new Point((byte)(this._origin.X + 1), this._origin.Y), new SummonedMonsterIntelligence(owner)).ConfigureAwait(false);
        await player.CurrentMap!.AddAsync(summon).ConfigureAwait(false);

        var config = new MuHelperSettings { HuntingRange = 10, BasicSkillId = skillNumber };
        var handler = new CombatHandler(player, config, new MovementHandler(player, config));

        // Act
        await handler.PerformAttackAsync().ConfigureAwait(false);
        await Task.Delay(1000).ConfigureAwait(false);

        // Assert
        Assert.That(hits.Targets.Distinct().Count(), Is.EqualTo(expectedTargets));
        Assert.That(hits.Targets, Has.Count.EqualTo(expectedHits));
        Assert.That(hits.Targets, Has.No.Member(summon));
        Assert.That(player.Attributes[Stats.CurrentMana], Is.EqualTo(expectedMana));
    }

    /// <summary>
    /// Tests that fire burst and its master skills cost no mana in an offline session, also when less mana is
    /// left than they cost, while another single target skill of the dark lord (force) isn't performed then.
    /// </summary>
    /// <param name="skillNumber">The number of the skill.</param>
    /// <param name="mana">The mana before the attack.</param>
    /// <param name="expectedHits">The expected number of hits.</param>
    /// <param name="expectedMana">The expected mana after the attack.</param>
    [TestCase(61, 100, 1, 100)]
    [TestCase(508, 100, 1, 100)]
    [TestCase(514, 100, 1, 100)]
    [TestCase(61, 10, 1, 10)]
    [TestCase(60, 100, 1, 75)]
    [TestCase(60, 10, 0, 10)]
    public async ValueTask PerformAttackAsync_FireBurstCostsNoManaAsync(short skillNumber, int mana, int expectedHits, int expectedMana)
    {
        // Arrange
        var player = await this.CreateOfflinePlayerAsync().ConfigureAwait(false);
        player.Position = this._origin;
        player.HuntingOrigin = this._origin;
        player.IsAlive = true;
        player.Attributes![Stats.CurrentHealth] = 100;
        player.Attributes[Stats.CurrentMana] = mana;
        await player.SkillList!.AddLearnedSkillAsync(CreateManaSkill(skillNumber)).ConfigureAwait(false);

        var hits = new HitRecorder();
        this._gameContext.PlugInManager.RegisterPlugInAtPlugInPoint<IAttackableGotHitPlugIn>(hits);
        var monster = await this.CreateMonsterAsync(new Point((byte)(this._origin.X + 1), this._origin.Y)).ConfigureAwait(false);
        await player.CurrentMap!.AddAsync(monster).ConfigureAwait(false);

        var config = new MuHelperSettings { HuntingRange = 10, BasicSkillId = skillNumber };
        var handler = new CombatHandler(player, config, new MovementHandler(player, config));

        // Act
        await handler.PerformAttackAsync().ConfigureAwait(false);

        // Assert
        Assert.That(hits.Targets, Has.Count.EqualTo(expectedHits));
        Assert.That(player.Attributes[Stats.CurrentMana], Is.EqualTo(expectedMana));
    }

    /// <summary>
    /// Tests that fire burst and its master skills cost a player mana who is online, and that they can't be
    /// used without enough of it. The same applies to bots.
    /// </summary>
    /// <param name="skillNumber">The number of the skill.</param>
    /// <param name="isBot">Whether the player is a bot instead of an online player.</param>
    [Test]
    public async ValueTask FireBurstCostsManaOutsideOfAnOfflineSessionAsync([Values(61, 508, 514)] short skillNumber, [Values] bool isBot)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync(this._gameContext).ConfigureAwait(false);
        await player.SkillList!.AddLearnedSkillAsync(CreateManaSkill(skillNumber)).ConfigureAwait(false);
        var entry = player.SkillList.GetSkill((ushort)skillNumber)!;
        if (isBot)
        {
            await using var bot = new MUnique.OpenMU.GameLogic.Bots.BotPlayer(this._gameContext);
            Assert.That(bot.IsFreeOfMana(entry.Skill!), Is.False);
            return;
        }

        player.Attributes![Stats.CurrentMana] = 30;

        Assert.That(await player.TryConsumeForSkillAsync(entry).ConfigureAwait(false), Is.True);
        Assert.That(player.Attributes[Stats.CurrentMana], Is.EqualTo(5));
        Assert.That(await player.TryConsumeForSkillAsync(entry).ConfigureAwait(false), Is.False);
        Assert.That(player.Attributes[Stats.CurrentMana], Is.EqualTo(5));
    }

    private static Persistence.BasicModel.Skill CreateManaSkill(short skillNumber)
    {
        var skill = new Persistence.BasicModel.Skill { Number = skillNumber, SkillType = SkillType.DirectHit, Range = 6, Target = SkillTarget.Explicit, DamageType = DamageType.Physical, AttackDamage = 20 };
        skill.ConsumeRequirements.Add(new Persistence.BasicModel.AttributeRequirement { Attribute = Stats.CurrentMana, MinimumValue = 25 });
        return skill;
    }

    /// <summary>
    /// Tests that <see cref="CombatHandler.PerformAttackAsync"/> does not pick a monster summoned by a
    /// player as its target: it belongs to its owner, and hitting it grants the owner self-defense
    /// against the attacker.
    /// </summary>
    [Test]
    public async ValueTask PerformAttackAsync_IgnoresSummonedMonsterAsync()
    {
        // Arrange
        var player = await this.CreateOfflinePlayerAsync().ConfigureAwait(false);
        player.Position = this._origin;

        var owner = await PlayerTestHelper.CreatePlayerAsync(this._gameContext).ConfigureAwait(false);
        var summon = await this.CreateMonsterAsync(new Point(105, 105), new SummonedMonsterIntelligence(owner)).ConfigureAwait(false);
        await player.CurrentMap!.AddAsync(summon).ConfigureAwait(false);

        var config = new MuHelperSettings { HuntingRange = 10, FallbackBasicAttack = true };
        player.HuntingOrigin = this._origin;
        var movementHandler = new MovementHandler(player, config);

        var handler = new CombatHandler(player, config, movementHandler);

        // Act
        // Same timing as in PerformAttackAsync_MovesCloserToTargetAsync, which walks towards a regular
        // monster at the same spot.
        await handler.PerformAttackAsync().ConfigureAwait(false);
        await Task.Delay(1000).ConfigureAwait(false);
        await handler.PerformAttackAsync().ConfigureAwait(false);

        // Assert
        Assert.That(summon.SummonedBy, Is.SameAs(owner));
        Assert.That(player.IsWalking, Is.False);
        Assert.That(summon.Attributes[Stats.CurrentHealth], Is.EqualTo(100));
    }

    /// <summary>
    /// Tests that <see cref="CombatHandler.PerformDrainLifeRecoveryAsync"/> uses Drain Life when HP is low.
    /// </summary>
    [Test]
    public async ValueTask PerformDrainLifeRecoveryAsync_UsesDrainLifeWhenLowHpAsync()
    {
        // Arrange
        var player = await this.CreateOfflinePlayerAsync().ConfigureAwait(false);
        player.Position = this._origin;
        player.Attributes![Stats.CurrentHealth] = 10; // Low HP
        player.Attributes[Stats.MaximumHealth] = 100;

        // Place monster slightly away from player so GetDirectionTo doesn't return Undefined
        var monsterPosition = new Point((byte)(this._origin.X + 1), this._origin.Y);
        var monster = await this.CreateMonsterAsync(monsterPosition).ConfigureAwait(false);
        await player.CurrentMap!.AddAsync(monster).ConfigureAwait(false);

        var config = new MuHelperSettings
        {
            UseDrainLife = true,
            HealThresholdPercent = 50,
            HuntingRange = 10
        };

        // Add Drain Life skill to player
        var drainSkill = new TestSkill
        {
            Number = 214,
        };
        await player.SkillList!.AddLearnedSkillAsync(drainSkill).ConfigureAwait(false);

        player.HuntingOrigin = this._origin;
        var movementHandler = new MovementHandler(player, config);

        var handler = new CombatHandler(player, config, movementHandler);

        // Act
        await handler.PerformDrainLifeRecoveryAsync().ConfigureAwait(false);

        // Assert
        // We verify that rotation was updated, which happens during ExecuteAttackAsync
        Assert.That(player.Rotation, Is.Not.EqualTo(default(Direction)));
    }

    /// <summary>
    /// Tests that <see cref="CombatHandler.IsSafeTarget"/> lets a fresh level-1 character engage a
    /// monster a few levels above it: without the level headroom every monster is above the fresh
    /// bot's effective level, so it could never acquire a target and just wandered.
    /// </summary>
    [Test]
    public async ValueTask IsSafeTarget_LevelOnePlayer_MayEngageLevelSixMonster()
    {
        var player = await this.CreateOfflinePlayerAsync().ConfigureAwait(false);
        player.Attributes![Stats.Level] = 1;
        await player.SkillList!.AddLearnedSkillAsync(new TestSkill { AttackDamage = 20 }).ConfigureAwait(false);

        var monster = await this.CreateMonsterAsync(default, 6, 2, 2, 5, 300, 28).ConfigureAwait(false);

        Assert.That(CombatHandler.IsSafeTarget(player, monster.Definition), Is.True);
    }

    /// <summary>
    /// Tests that the level headroom of <see cref="CombatHandler.IsSafeTarget"/> does not open the
    /// floodgates: a level-1 character still rejects a monster far above its tier.
    /// </summary>
    [Test]
    public async ValueTask IsSafeTarget_LevelOnePlayer_RejectsLevelThirtyMonster()
    {
        var player = await this.CreateOfflinePlayerAsync().ConfigureAwait(false);
        player.Attributes![Stats.Level] = 1;

        var monster = await this.CreateMonsterAsync(default, 30, 2, 2, 5, 300, 28).ConfigureAwait(false);

        Assert.That(CombatHandler.IsSafeTarget(player, monster.Definition), Is.False);
    }

    private async ValueTask<OfflinePlayer> CreateOfflinePlayerAsync()
    {
        return await PlayerTestHelper.CreateOfflineLevelingPlayerAsync(this._gameContext).ConfigureAwait(false);
    }

    private async ValueTask<Monster> CreateMonsterAsync(Point position, INpcIntelligence? intelligence = null)
    {
        return await this.CreateMonsterAsync(position, 6, minDamage: 2, maxDamage: 2, defense: 5, health: 300, attackRate: 28, intelligence).ConfigureAwait(false);
    }

    private async ValueTask<Monster> CreateMonsterAsync(Point position, int level, float minDamage, float maxDamage, float defense, float health, float attackRate, INpcIntelligence? intelligence = null)
    {
        var monsterDefinition = new MonsterDefinition
        {
            ObjectKind = NpcObjectKind.Monster,
        };
        monsterDefinition.Attributes.Add(new MonsterAttribute { AttributeDefinition = Stats.Level, Value = level });
        monsterDefinition.Attributes.Add(new MonsterAttribute { AttributeDefinition = Stats.MinimumPhysBaseDmg, Value = minDamage });
        monsterDefinition.Attributes.Add(new MonsterAttribute { AttributeDefinition = Stats.MaximumPhysBaseDmg, Value = maxDamage });
        monsterDefinition.Attributes.Add(new MonsterAttribute { AttributeDefinition = Stats.DefenseBase, Value = defense });
        monsterDefinition.Attributes.Add(new MonsterAttribute { AttributeDefinition = Stats.MaximumHealth, Value = health });
        monsterDefinition.Attributes.Add(new MonsterAttribute { AttributeDefinition = Stats.AttackRatePvm, Value = attackRate });

        var map = await this._gameContext.GetMapAsync(0).ConfigureAwait(false)!;
        var spawnArea = new MonsterSpawnArea
        {
            MonsterDefinition = monsterDefinition,
            GameMap = map!.Definition,
            X1 = position.X,
            Y1 = position.Y,
            X2 = position.X,
            Y2 = position.Y,
            Quantity = 1,
        };

        var monster = new Monster(
            spawnArea,
            monsterDefinition,
            map,
            NullDropGenerator.Instance,
            intelligence ?? new Mock<INpcIntelligence>().Object,
            this._gameContext.PlugInManager,
            this._gameContext.PathFinderPool);

        monster.Initialize();
        monster.Attributes[Stats.CurrentHealth] = 100;

        return monster;
    }

    [Guid("0B0C2E0B-6E35-4C0B-9C52-6B0E3D0E6A21")]
    private class HitRecorder : IAttackableGotHitPlugIn
    {
        public List<IAttackable> Targets { get; } = new();

        public void AttackableGotHit(IAttackable attackable, IAttacker attacker, HitInfo hitInfo) => this.Targets.Add(attackable);
    }

    private class TestSkill : Skill
    {
        public TestSkill()
        {
            this.Requirements = new List<AttributeRequirement>();
            this.ConsumeRequirements = new List<AttributeRequirement>();
            this.Range = 1;
            this.SkillType = SkillType.DirectHit;
            this.DamageType = DamageType.Curse;
        }
    }
}
