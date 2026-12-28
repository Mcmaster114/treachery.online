using System.Reflection;
using Bunit;
using Treachery.Client.GameEventComponents;
using Treachery.Client.OtherComponents;
using Treachery.Shared;

namespace Treachery.Test;

[TestClass]
[DoNotParallelize]
public sealed class BattleTieTests
{
    #region Ties

    [TestMethod]
    public void BothSidesLoseATieWithTheHouseRule()
    {
        var game = CreateGameAtBattle(Rule.BattleTiesAreLostByBoth);
        var (aggressorPlan, defenderPlan) = MakeTiedPlans(game);
        Player[] sides = [aggressorPlan.Player, defenderPlan.Player];
        var territory = game.CurrentBattle!.Territory!;
        var spice = sides.Select(p => p.Resources).ToArray();
        var forces = sides.Select(p => p.AnyForcesIn(territory)).ToArray();
        var killed = sides.Select(p => p.ForcesKilled + p.SpecialForcesKilled).ToArray();
        var costs = new[] { aggressorPlan, defenderPlan }.Select(plan => plan.Cost(game)).ToArray();

        Fight(game, aggressorPlan, defenderPlan);

        Assert.IsTrue(game.BattleIsLostByBoth);
        Assert.AreEqual(Faction.None, game.BattleWinner);
        Assert.AreEqual(Phase.BattleReport, game.CurrentPhase);
        for (var i = 0; i < 2; i++)
        {
            Assert.AreEqual(0, sides[i].AnyForcesIn(territory));
            Assert.AreEqual(killed[i] + forces[i], sides[i].ForcesKilled + sides[i].SpecialForcesKilled);
            Assert.AreEqual(spice[i] - costs[i], sides[i].Resources);
        }

        Assert.IsTrue(game.IsAlive(aggressorPlan.Hero!));
        Assert.IsTrue(game.IsAlive(defenderPlan.Hero!));
        Assert.IsTrue(game.CurrentReport.Messages.Any(m => m.ToString(DefaultSkin.Default).Contains("BATTLE IS A TIE")));
        Assert.HasCount(2, GameStatus.DetermineStatus(game, sides[0], true).FlashInfo);

        AssertReplaysTheSame(game);
    }

    [TestMethod]
    public void TheAggressorWinsATieWithoutTheHouseRule()
    {
        var game = CreateGameAtBattle();
        var (aggressorPlan, defenderPlan) = MakeTiedPlans(game);

        Fight(game, aggressorPlan, defenderPlan);

        Assert.IsFalse(game.BattleIsLostByBoth);
        Assert.AreEqual(aggressorPlan.Initiator, game.BattleWinner);
        Assert.AreEqual(defenderPlan.Initiator, game.BattleLoser);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheHabbanyaStrongholdCardStillWinsTies(bool houseRule)
    {
        var game = houseRule ? CreateGameAtBattle(Rule.BattleTiesAreLostByBoth) : CreateGameAtBattle();
        var battle = game.CurrentBattle!;
        var habbanya = game.Map.HabbanyaSietch;

        Assert.AreEqual(houseRule ? Faction.None : battle.Aggressor, Battle.WinnerOfTies(game, battle.Aggressor, battle.Defender, habbanya.Territory));

        foreach (var owner in new[] { battle.Aggressor, battle.Defender })
        {
            game.StrongholdOwnership[habbanya] = owner;
            Assert.AreEqual(owner, Battle.WinnerOfTies(game, battle.Aggressor, battle.Defender, habbanya.Territory));
        }
    }

    [TestMethod]
    public void NobodyIsPaidForLeadersKilledInATie()
    {
        var game = CreateGameAtBattle(Rule.BattleTiesAreLostByBoth);
        var sides = new[] { game.CurrentBattle!.AggressivePlayer, game.CurrentBattle.DefendingPlayer };
        foreach (var player in sides)
        {
            player.TreacheryCards.Clear();
            player.TreacheryCards.Add(TreacheryCardManager.Items.Where(c => c.Type == TreacheryCardType.Projectile).ElementAt(Array.IndexOf(sides, player)));
        }

        var (aggressorPlan, defenderPlan) = MakeTiedPlans(game, true);
        var spice = sides.Select(p => p.Resources).ToArray();
        var costs = new[] { aggressorPlan, defenderPlan }.Select(plan => plan.Cost(game)).ToArray();

        Fight(game, aggressorPlan, defenderPlan);

        Assert.IsTrue(game.BattleIsLostByBoth);
        for (var i = 0; i < 2; i++)
        {
            Assert.AreEqual(spice[i] - costs[i], sides[i].Resources);
            Assert.IsEmpty(sides[i].TreacheryCards);
        }

        Assert.IsFalse(game.IsAlive(aggressorPlan.Hero!));
        Assert.IsFalse(game.IsAlive(defenderPlan.Hero!));
    }

    [TestMethod]
    public void BothLosersMayKeepACardIfTheyWereAllowedToAfterADefeat()
    {
        var game = CreateGameAtBattle(Rule.BattleTiesAreLostByBoth);
        var sides = new[] { game.CurrentBattle!.AggressivePlayer, game.CurrentBattle.DefendingPlayer };
        Set(game, nameof(Game.CyanAllowsKeepingCards), true);
        foreach (var player in sides)
        {
            Set(player, nameof(Player.Ally), Faction.Cyan);
            player.TreacheryCards.Clear();
            player.TreacheryCards.Add(TreacheryCardManager.Items.Where(c => c.Type == TreacheryCardType.Projectile).ElementAt(Array.IndexOf(sides, player)));
        }

        var (aggressorPlan, defenderPlan) = MakeTiedPlans(game, true);
        Fight(game, aggressorPlan, defenderPlan);

        var deciding = new List<Faction>();
        while (game.CurrentPhase == Phase.BattleConclusion)
        {
            var loser = game.GetPlayer(game.BattleLoser)!;
            var other = sides.Single(p => p != loser);
            CollectionAssert.AreEqual(loser.TreacheryCards, LoserConcluded.CardsLoserMayKeep(game).ToList());
            CollectionAssert.Contains(game.GetApplicableEvents(loser, false), typeof(LoserConcluded));
            CollectionAssert.DoesNotContain(game.GetApplicableEvents(other, false), typeof(LoserConcluded));
            CollectionAssert.DoesNotContain(game.GetApplicableEvents(other, false), typeof(BattleConcluded));

            using (var test = new ComponentTestContext(game, loser.Faction))
            {
                var panel = test.RenderContext.Render<LoserConcludedComponent>();
                Assert.Contains("You may select one card to keep", panel.Markup);
                Assert.Contains("both sides lose", GameStatus.DetermineStatus(game, loser, true).GetMessage(loser, true).ToString(DefaultSkin.Default));
            }

            // The first keeps its card, the second doesn't.
            Assert.IsNull(new LoserConcluded(game, loser.Faction) { KeptCard = deciding.Count == 0 ? loser.TreacheryCards.Single() : null }.Execute(true, true)?.ToString(DefaultSkin.Default));
            deciding.Add(loser.Faction);
        }

        CollectionAssert.AreEquivalent(sides.Select(p => p.Faction).ToList(), deciding);
        Assert.AreEqual(Phase.BattleReport, game.CurrentPhase);
        Assert.HasCount(1, game.GetPlayer(deciding[0])!.TreacheryCards);
        Assert.IsEmpty(game.GetPlayer(deciding[1])!.TreacheryCards);
        Assert.IsEmpty(game.CardsToBeDiscardedByLoserAfterBattle);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ADiplomatMayRetreatFromATie(bool isAggressor)
    {
        var game = CreateGameAtBattle(Rule.BattleTiesAreLostByBoth);
        var (aggressorPlan, defenderPlan) = MakeTiedPlans(game, false, plans => (isAggressor ? plans.Aggressor : plans.Defender) is var plan &&
            plan.Player.AnyForcesIn(game.CurrentBattle!.Territory) > plan.TotalForces);
        var plan = isAggressor ? aggressorPlan : defenderPlan;
        var other = isAggressor ? defenderPlan : aggressorPlan;
        var territory = game.CurrentBattle!.Territory!;
        game.LeaderState[plan.Hero!].Skill = LeaderSkill.Diplomat;

        Fight(game, aggressorPlan, defenderPlan);

        Assert.AreEqual(Phase.Retreating, game.CurrentPhase);
        CollectionAssert.Contains(game.GetApplicableEvents(plan.Player, false), typeof(Retreat));
        CollectionAssert.DoesNotContain(game.GetApplicableEvents(other.Player, false), typeof(Retreat));

        var target = Retreat.ValidTargets(game, plan.Player).First();
        var special = Retreat.MaxForces(game, plan.Player) == 0;
        Assert.IsNull(new Retreat(game, plan.Initiator) { Location = target, Forces = special ? 0 : 1, SpecialForces = special ? 1 : 0 }.Execute(true, true)?.ToString(DefaultSkin.Default));

        Assert.AreEqual(1, plan.Player.AnyForcesIn(target.Territory));
        Assert.AreEqual(0, plan.Player.AnyForcesIn(territory));
        Assert.AreEqual(0, other.Player.AnyForcesIn(territory));
        Assert.AreEqual(Phase.BattleReport, game.CurrentPhase);
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void BotsFinishGamesWithTheHouseRule()
    {
        var game = CreateGame(Ruleset.AllExpansionsAdvancedGame, 4, Rule.BattleTiesAreLostByBoth);
        PlayUntil(game, g => g.CurrentPhase == Phase.GameEnded);

        Assert.IsTrue(game.History.OfType<Battle>().Any());
        AssertReplaysTheSame(game);
    }

    #endregion Ties

    #region Planetologist

    [TestMethod]
    [DataRow(0, false)]
    [DataRow(2, false)]
    [DataRow(3, true)]
    public void APlanetologistNeedsThreeForcesInReserveForReinforcements(int forcesInReserve, bool isAllowed)
    {
        var game = CreateGameAtBattle();
        var player = game.CurrentBattle!.AggressivePlayer;
        var territory = game.CurrentBattle.Territory;
        var hero = Battle.ValidBattleHeroes(game, player).OfType<Leader>().First();
        var reinforcements = TreacheryCardManager.Items.First(c => c.Type == TreacheryCardType.Reinforcements);
        var otherSpecialCard = TreacheryCardManager.Items.First(c => c.Type == TreacheryCardType.Harvester);
        player.TreacheryCards.Clear();
        player.TreacheryCards.AddRange([reinforcements, otherSpecialCard]);
        player.AddForcesToReserves(forcesInReserve - player.ForcesInReserve);
        if (player.SpecialForcesInReserve > 0) player.AddSpecialForcesToReserves(-player.SpecialForcesInReserve);

        game.LeaderState[hero].Skill = LeaderSkill.Planetologist;
        var weapons = Battle.ValidWeapons(game, player, null, hero, territory).ToList();

        Assert.AreEqual(isAllowed, weapons.Contains(reinforcements));
        Assert.Contains(otherSpecialCard, weapons);

        game.LeaderState[hero].Skill = LeaderSkill.None;
        weapons = Battle.ValidWeapons(game, player, null, hero, territory).ToList();

        Assert.AreEqual(isAllowed, weapons.Contains(reinforcements));
        Assert.DoesNotContain(otherSpecialCard, weapons);
    }

    #endregion Planetologist

    #region Support

    private static Game CreateGame(Ruleset ruleset, int turns, params Rule[] houseRules)
    {
        Message.DefaultDescriber = DefaultSkin.Default;
        var game = new Game(Game.LatestVersion, new Participation());
        List<Rule> rules = [.. Game.RulesetDefinition[ruleset], Rule.FillWithBots, .. houseRules];

        var establishPlayers = new EstablishPlayers(game, Faction.None)
        {
            Seed = 1729,
            Settings = new GameSettings
            {
                InitialRules = rules,
                AllowedFactionsInPlay = EstablishPlayers.AvailableFactions(rules).ToList(),
                MaximumTurns = turns,
                NumberOfPlayers = 6
            }
        };

        Assert.IsNull(establishPlayers.Execute(true, true)?.ToString(DefaultSkin.Default));
        return game;
    }

    /// <summary>A game in which two factions with a choice of leaders are about to make their battle plans.</summary>
    private static Game CreateGameAtBattle(params Rule[] houseRules)
    {
        var game = CreateGame(Ruleset.AdvancedGame, 4, houseRules);
        PlayUntil(game, g => g is { CurrentPhase: Phase.BattlePhase, CurrentBattle: not null, AggressorPlan: null, DefenderPlan: null, CurrentVoice: null, CurrentPrescience: null } &&
                             TiedPlans(g, false).Any());
        return game;
    }

    private static (Battle Aggressor, Battle Defender) MakeTiedPlans(Game game, bool withWeapons = false, Func<(Battle Aggressor, Battle Defender), bool>? isSuitable = null) =>
        TiedPlans(game, withWeapons).First(plans => isSuitable == null || isSuitable(plans));

    private static IEnumerable<(Battle Aggressor, Battle Defender)> TiedPlans(Game game, bool withWeapons)
    {
        var battle = game.CurrentBattle!;
        var defenderPlans = Plans(battle.DefendingPlayer, battle.AggressivePlayer).ToList();
        foreach (var aggressorPlan in Plans(battle.AggressivePlayer, battle.DefendingPlayer))
            foreach (var defenderPlan in defenderPlans)
            {
                var outcome = Battle.DetermineBattleOutcome(aggressorPlan, defenderPlan, battle.Territory!, game);
                if (outcome.AggTotal == outcome.DefTotal) yield return (aggressorPlan, defenderPlan);
            }

        IEnumerable<Battle> Plans(Player player, Player opponent) =>
            from hero in Battle.ValidBattleHeroes(game, player).OfType<Leader>()
            where !opponent.Traitors.Contains(hero) && !opponent.FaceDancers.Contains(hero)
            from forces in Enumerable.Range(0, Battle.MaxForces(game, player, false) + 1)
            let plan = new Battle(game, player.Faction)
            {
                Hero = hero,
                Forces = forces,
                Weapon = withWeapons ? player.TreacheryCards.First(c => c.IsWeapon) : null,
                Defense = null
            }
            where plan.Validate() == null
            select plan;
    }

    private static void Fight(Game game, Battle aggressorPlan, Battle defenderPlan)
    {
        Assert.IsNull(aggressorPlan.Execute(true, true)?.ToString(DefaultSkin.Default));
        Assert.IsNull(defenderPlan.Execute(true, true)?.ToString(DefaultSkin.Default));

        while (game.CurrentPhase is Phase.CallTraitorOrPass or Phase.CancellingTraitor)
        {
            var caller = game.Players.First(p => game.GetApplicableEvents(p, false).Contains(typeof(TreacheryCalled)));
            Assert.IsNull(new TreacheryCalled(game, caller.Faction) { TraitorCalled = false }.Execute(true, true)?.ToString(DefaultSkin.Default));
        }
    }

    private static void PlayUntil(Game game, Func<Game, bool> reached)
    {
        var bots = game.Players.ToDictionary(p => p, p => new BasicBot(game, p, BotParameters.GetDefaultParameters(p.Faction)));

        for (var eventNumber = 0; !reached(game); eventNumber++)
        {
            Assert.IsLessThan(3_000, eventNumber);
            var gameEvent = DetermineBotEvent(game, bots);
            Assert.IsNotNull(gameEvent, $"No bot could act in phase {game.CurrentPhase}.");
            gameEvent.Time = DateTimeOffset.UnixEpoch.AddSeconds(eventNumber);
            Assert.IsNull(gameEvent.Execute(true, true)?.ToString(DefaultSkin.Default), $"Invalid {gameEvent.GetType().Name} in phase {game.CurrentPhase}.");
        }
    }

    private static GameEvent? DetermineBotEvent(Game game, Dictionary<Player, BasicBot> bots)
    {
        foreach (var priority in new Func<BasicBot, List<Type>, GameEvent?>[]
                 {
                     (bot, actions) => bot.DetermineHighestPriorityInPhaseAction(actions),
                     (bot, actions) => bot.DetermineHighPriorityInPhaseAction(actions),
                     (bot, actions) => bot.DetermineMiddlePriorityInPhaseAction(actions),
                     (bot, actions) => bot.DetermineLowPriorityInPhaseAction(actions),
                     (bot, actions) => bot.DetermineEndPhaseAction(actions)
                 })
            foreach (var (player, bot) in bots)
                if (priority(bot, game.GetApplicableEvents(player, true)) is { } gameEvent)
                    return gameEvent;

        return null;
    }

    private static void AssertReplaysTheSame(Game game)
    {
        var state = GameState.Load(GameState.GetStateAsString(game));
        Assert.IsNull(Game.TryLoad(state, new Participation(), true, true, out var loaded)?.ToString(DefaultSkin.Default));

        Assert.AreEqual(game.CurrentPhase, loaded!.CurrentPhase);
        Assert.AreEqual(game.BattleIsLostByBoth, loaded.BattleIsLostByBoth);
        CollectionAssert.AreEqual(game.Players.Select(Describe).ToList(), loaded.Players.Select(Describe).ToList());

        static string Describe(Player p) => $"{p.Faction} {p.Resources} {p.ForcesKilled} {p.ForcesInReserve} {string.Join(',', p.TreacheryCards.Select(c => c.Id))}";
    }

    private static void Set<T>(T target, string name, object value) =>
        typeof(T).GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.SetValue(target, value);

    #endregion Support
}
