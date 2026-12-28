using System.Reflection;

namespace Treachery.Test;

[TestClass]
[DoNotParallelize]
public sealed class LandsraadTests
{
    #region Setup

    [TestMethod]
    [DataRow(Ruleset.AllExpansionsAdvancedGame)]
    [DataRow(Ruleset.SecondEdition)]
    public void SetupFollowsTheFactionSheet(Ruleset ruleset)
    {
        var game = CreateBotGame(ruleset, true);
        PlayUntil(game, g => g.CurrentPhase == Phase.CrimsonSettingUp);
        var landsraad = game.GetPlayer(Faction.Crimson)!;

        Assert.IsTrue(game.LandsraadIsPlaying);
        Assert.IsNull(game.Speaker);
        CollectionAssert.AreEquivalent(game.Players.Select(p => p.Faction).Where(f => f != Faction.Crimson).ToList(), game.InfluenceHeld);
        Assert.AreEqual(5, SpeakerNamed.ValidSpeakers(game, landsraad).Count());

        PlayUntil(game, g => g.CurrentTurn == 1 && g.CurrentMainPhase >= MainPhase.Storm);

        Assert.IsNotNull(game.Speaker);
        Assert.AreEqual(8, landsraad.Resources);
        Assert.AreEqual(6, landsraad.AnyForcesIn(game.Map.PolarSink));
        Assert.AreEqual(14, landsraad.ForcesInReserve);
        Assert.IsTrue(game.Map.FiefRulerStronghold!.IsStronghold);
    }

    [TestMethod]
    public void MapAndCardsAreUnchangedWithoutTheLandsraad()
    {
        var game = CreateBotGame(Ruleset.AllExpansionsAdvancedGame, false);
        PlayUntil(game, g => g.CurrentTurn == 1);

        Assert.IsFalse(game.LandsraadIsPlaying);
        Assert.IsNull(game.Map.FiefRulerStronghold);
        Assert.IsEmpty(game.InfluenceHeld);
        Assert.IsFalse(game.Map.Territories(true).Any(t => t.Id == Map.FiefRulerStrongholdTerritoryId));
    }

    #endregion Setup

    #region Influence

    [TestMethod]
    public void LandsraadUseTwoInfluenceCardsPerTurnAndPassThemOn()
    {
        var game = CreateGame(Faction.Crimson, Faction.Green, Faction.Red, Faction.Black);
        var landsraad = game.GetPlayer(Faction.Crimson)!;

        Assert.IsTrue(game.MayUseInfluenceOfLandsraad(landsraad, Faction.Green));
        Assert.IsFalse(game.MayUseInfluenceOfRival(game.GetPlayer(Faction.Green)!, Faction.Green));

        Invoke(game, "UseInfluenceOfLandsraad", landsraad, Faction.Green);

        Assert.IsTrue(game.MayUseInfluenceOfRival(game.GetPlayer(Faction.Green)!, Faction.Green));
        Assert.IsFalse(game.MayUseInfluenceOfRival(game.GetPlayer(Faction.Red)!, Faction.Green));
        Assert.AreEqual(1, game.InfluenceUsesLeft);

        Invoke(game, "UseInfluenceOfLandsraad", landsraad, Faction.Red);

        Assert.AreEqual(0, game.InfluenceUsesLeft);
        Assert.IsFalse(game.MayUseInfluenceOfLandsraad(landsraad, Faction.Black));
    }

    [TestMethod]
    public void ReturnedInfluenceCardsPayOnlyForThoseThatRivalsDidNotUse()
    {
        var game = CreateGame(Faction.Crimson, Faction.Green, Faction.Red, Faction.Black);
        var landsraad = game.GetPlayer(Faction.Crimson)!;
        landsraad.Resources = 5;
        Invoke(game, "UseInfluenceOfLandsraad", landsraad, Faction.Green);
        Invoke(game, "UseInfluenceOfLandsraad", landsraad, Faction.Red);
        Invoke(game, "UseInfluenceOfRival", Faction.Red);

        Invoke(game, "ReturnInfluenceCards");

        Assert.AreEqual(5 + Game.ResourcesPerUnusedInfluenceCard, landsraad.Resources);
        Assert.HasCount(3, game.InfluenceHeld);
        Assert.IsEmpty(game.InfluencePassed);
        Assert.AreEqual(Game.InfluenceCardsPerTurn, game.InfluenceUsesLeft);
    }

    [TestMethod]
    public void EmergencySessionAllowsFourCardsThatStayWithTheLandsraadAndPayNothing()
    {
        var game = CreateGame(Faction.Crimson, Faction.Green, Faction.Red, Faction.Black, Faction.Orange);
        var landsraad = game.GetPlayer(Faction.Crimson)!;
        landsraad.Resources = 5;
        Set(game, nameof(Game.EmergencySessionIsActive), true);

        foreach (var rival in new[] { Faction.Green, Faction.Red, Faction.Black, Faction.Orange })
        {
            Assert.IsTrue(game.MayUseInfluenceOfLandsraad(landsraad, rival));
            Invoke(game, "UseInfluenceOfLandsraad", landsraad, rival);
            Assert.IsFalse(game.MayUseInfluenceOfRival(game.GetPlayer(rival)!, rival));
        }

        Assert.AreEqual(0, game.InfluenceUsesLeft);
        Invoke(game, "ReturnInfluenceCards");
        Assert.AreEqual(5, landsraad.Resources);
        Assert.HasCount(4, game.InfluenceHeld);
        Assert.IsFalse(game.EmergencySessionIsActive);
    }

    [TestMethod]
    public void AllyMayUseOneCardPerTurnButNotTheirOwn()
    {
        var game = CreateGame(Faction.Crimson, Faction.Green, Faction.Red, Faction.Black);
        var ally = game.GetPlayer(Faction.Green)!;
        game.GetPlayer(Faction.Crimson)!.Ally = Faction.Green;
        ally.Ally = Faction.Crimson;

        Set(game, nameof(Game.CrimsonSharesInfluence), false);
        Assert.IsFalse(game.MayUseInfluenceOfLandsraad(ally, Faction.Red));
        Set(game, nameof(Game.CrimsonSharesInfluence), true);
        Assert.IsTrue(game.MayUseInfluenceOfLandsraad(ally, Faction.Red));
        Assert.IsFalse(game.MayUseInfluenceOfLandsraad(ally, Faction.Green));

        Invoke(game, "UseInfluenceOfLandsraad", ally, Faction.Red);

        Assert.IsFalse(game.MayUseInfluenceOfLandsraad(ally, Faction.Black));
        Assert.IsTrue(game.MayUseInfluenceOfLandsraad(game.GetPlayer(Faction.Crimson)!, Faction.Black));
    }

    [TestMethod]
    public void VoiceDoesNotForceAForbiddenDefense()
    {
        var game = CreateGame(Faction.Orange, Faction.Crimson, Faction.Blue);
        var guild = game.GetPlayer(Faction.Orange)!;
        guild.Ship(game, 5);
        guild.TreacheryCards.Add(TreacheryCardManager.Items.First(c => c.Type == TreacheryCardType.Shield));
        Set(game, nameof(Game.CurrentBattle), new BattleInitiated(game, Faction.Crimson) { Target = Faction.Orange, Territory = game.Map.Arrakeen.Territory });
        Set(game, nameof(Game.CurrentVoice), new Voice(game, Faction.Blue) { Must = true, Type = TreacheryCardType.Shield });
        game.GetPlayer(Faction.Crimson)!.Ally = Faction.Blue;
        game.GetPlayer(Faction.Blue)!.Ally = Faction.Crimson;
        var plan = new Battle(game, Faction.Orange) { Hero = Battle.ValidBattleHeroes(game, guild).First(), Weapon = null, Defense = null };

        Assert.Contains("Invalid defense", plan.Validate()!.ToString(DefaultSkin.Default));

        Set(game, nameof(Game.FactionWithForbiddenDefense), Faction.Orange);
        Set(game, nameof(Game.PoisonDefenseIsForbidden), false);

        Assert.IsNull(plan.Validate()?.ToString(DefaultSkin.Default));
        CollectionAssert.AreEqual(new TreacheryCard?[] { null }, Battle.ValidDefenses(game, guild, null, game.Map.Arrakeen.Territory, true).ToArray());
    }

    #endregion Influence

    #region FiefRuler

    [TestMethod]
    public void RivalsElectTheFiefRulerByMajority()
    {
        var game = CreateElection(Faction.Green, Faction.Red);

        Vote(game, Faction.Green, Faction.Green);
        Vote(game, Faction.Red, Faction.Red);
        Assert.AreEqual(Faction.None, game.FiefRuler);
        Vote(game, Faction.Black, Faction.Red);

        Assert.AreEqual(Faction.Red, game.FiefRuler);
    }

    [TestMethod]
    public void LandsraadBreakATieForTheFiefRuler()
    {
        var game = CreateElection(Faction.Green, Faction.Red, Faction.Orange);

        Vote(game, Faction.Green, Faction.Green);
        Vote(game, Faction.Red, Faction.Red);
        Vote(game, Faction.Black, Faction.Red);
        Vote(game, Faction.Orange, Faction.Green);

        Assert.AreEqual(Phase.FiefRulerDecision, game.CurrentPhase);
        Assert.IsNull(new FiefRulerDecided(game, Faction.Crimson) { Nominee = Faction.Green }.Execute(true, true));
        Assert.AreEqual(Faction.Green, game.FiefRuler);
    }

    [TestMethod]
    [DataRow("Keep Emperor", Faction.Red, false)]
    [DataRow("Overrule: Atreides", Faction.Green, true)]
    public void HouseVoxMayKeepOrOverruleTheVote(string button, Faction expectedRuler, bool expectedUse)
    {
        var game = CreateElection(Faction.Green, Faction.Red);
        Set(game, nameof(Game.Speaker), game.GetPlayer(Faction.Crimson)!.Leaders.Single(l => l.Id == LeaderManager.VoxId));
        Vote(game, Faction.Green, Faction.Green);
        Vote(game, Faction.Red, Faction.Red);
        Vote(game, Faction.Black, Faction.Red);
        Vote(game, Faction.Crimson, Faction.Red);
        Assert.AreEqual(Phase.FiefRulerDecision, game.CurrentPhase);

        using var test = new ComponentTestContext(game, Faction.Crimson);
        test.Client.RequestGameEvent(Arg.Do<FiefRulerDecided>(e => Assert.IsNull(e.Execute(true, true)))).Returns(Task.FromResult<string?>(null));
        var buttons = test.RenderContext.Render<FiefRulerDecidedComponent>().FindAll("button").Where(b => b.TextContent.Contains(':') || b.TextContent.StartsWith("Keep")).ToList();

        CollectionAssert.AreEquivalent(new[] { "Keep Emperor", "Overrule: Atreides" }, buttons.Select(b => b.TextContent.Trim()).ToArray());
        Assert.IsFalse(buttons.Any(b => b.HasAttribute("disabled")));
        buttons.Single(b => b.TextContent.Trim() == button).Click();

        Assert.AreEqual(expectedRuler, game.FiefRuler);
        Assert.AreEqual(expectedUse, game.UsedHouses.Any());
        Assert.AreNotEqual(Phase.FiefRulerDecision, game.CurrentPhase);
    }

    [TestMethod]
    public void AlliesAndTheLandsraadAreNotNominatedTogether()
    {
        var game = CreateGame(Faction.Crimson, Faction.Green, Faction.Red, Faction.Black);
        game.GetPlayer(Faction.Green)!.Ally = Faction.Red;
        game.GetPlayer(Faction.Red)!.Ally = Faction.Green;

        var pairs = FiefRulerNominated.ValidPairs(game).ToList();

        CollectionAssert.AreEquivalent(new[] { (Faction.Green, Faction.Black), (Faction.Red, Faction.Black) }, pairs);
    }

    [TestMethod]
    public void BlackMarketIsSkippedWhenOnlyTheFiefRulerHasRoomForCards()
    {
        var game = CreateGame(Faction.Crimson, Faction.White, Faction.Green);
        game.Rules.Add(Rule.WhiteBlackMarket);
        var richese = game.GetPlayer(Faction.White)!;
        var cards = new Queue<TreacheryCard>(TreacheryCardManager.Items);
        richese.TreacheryCards.Add(cards.Dequeue());
        foreach (var rival in game.Players.Where(p => p != richese))
            while (rival.HasRoomForCards) rival.TreacheryCards.Add(cards.Dequeue());

        Invoke(game, "ContinueStartOfBidding");
        Assert.AreEqual(Phase.BlackMarketAnnouncement, game.CurrentPhase, "Richese can buy the card themselves.");

        Set(game, nameof(Game.FiefRuler), Faction.White);
        Invoke(game, "ContinueStartOfBidding");
        Assert.AreEqual(Phase.BiddingReport, game.CurrentPhase);
    }

    #endregion FiefRuler

    #region AllianceOfThree

    [TestMethod]
    public void AllianceOfThreeNeedsFiveStrongholdsAndCannotShareATerritory()
    {
        var game = CreateGame(Faction.Crimson, Faction.Green, Faction.Red, Faction.Black);
        var landsraad = game.GetPlayer(Faction.Crimson)!;
        var ally = game.GetPlayer(Faction.Green)!;
        var third = game.GetPlayer(Faction.Red)!;
        landsraad.Ally = Faction.Green;
        ally.Ally = Faction.Crimson;

        Invoke(game, "FormPact", Faction.Red);

        Assert.AreEqual(Faction.Red, game.PactPartner);
        CollectionAssert.AreEquivalent(new[] { landsraad, ally, third }, game.SideOf(third).ToList());
        Assert.IsFalse(game.IsOnSideOf(third, Faction.Black));

        third.Ship(game, 5);
        landsraad.Ship(game, 4);

        Assert.IsTrue(game.IsSharedWithinPact(third, game.Map.Arrakeen.Territory));
        Assert.IsFalse(game.LandsraadAllowsEntering(landsraad, game.Map.Arrakeen));
        Assert.IsTrue(game.LandsraadAllowsEntering(landsraad, game.Map.Carthag));
        Assert.IsTrue(game.LandsraadAllowsEntering(game.GetPlayer(Faction.Black)!, game.Map.Arrakeen));

        Invoke(game, "SeparateForcesOfPact");

        Assert.AreEqual(0, third.AnyForcesIn(game.Map.Arrakeen));
        Assert.AreEqual(4, landsraad.AnyForcesIn(game.Map.Arrakeen));
        Assert.AreEqual(20, third.ForcesInReserve);

        Invoke(game, "EndPact");
        Assert.IsFalse(game.IsOnSideOf(third, Faction.Crimson));
    }

    #endregion AllianceOfThree

    #region CompleteGames

    [TestMethod]
    [DataRow(Ruleset.AllExpansionsAdvancedGame)]
    [DataRow(Ruleset.SecondEdition)]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void SavedGameWithTheLandsraadReplaysTheSame(Ruleset ruleset)
    {
        var game = CreateBotGame(ruleset, true, 4);
        PlayUntil(game, g => g.CurrentPhase == Phase.GameEnded);

        Assert.IsTrue(game.History.OfType<InfluencePlayed>().Any());
        Assert.IsTrue(game.History.OfType<FiefRulerVoted>().Any());

        var state = GameState.Load(GameState.GetStateAsString(game));
        Assert.IsNull(Game.TryLoad(state, new Participation(), true, true, out var loaded)?.ToString(DefaultSkin.Default));

        Assert.AreEqual(game.CurrentPhase, loaded!.CurrentPhase);
        Assert.AreEqual(game.Speaker, loaded.Speaker);
        Assert.AreEqual(game.FiefRuler, loaded.FiefRuler);
        CollectionAssert.AreEqual(game.Players.Select(Describe).ToList(), loaded.Players.Select(Describe).ToList());

        static string Describe(Player p) => $"{p.Faction} {p.Resources} {p.ForcesKilled} {p.ForcesInReserve} {string.Join(',', p.TreacheryCards.Select(c => c.Id))}";
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void EveryPanelRendersInAGameWithTheLandsraad()
    {
        var game = CreateBotGame(Ruleset.AllExpansionsAdvancedGame, true, 4);
        var rendered = new HashSet<Type>();

        PlayUntil(game, g =>
        {
            foreach (var player in g.Players)
            {
                var actions = g.GetApplicableEvents(player, true);
                if (actions.All(rendered.Contains)) continue;

                using var test = new ComponentTestContext(g, player.Faction);
                test.Client.Actions.Returns(actions);
                test.Client.IsHost.Returns(true);
                test.RenderContext.Render<ActionPanel>();
                rendered.UnionWith(actions);
            }

            return g.CurrentPhase == Phase.GameEnded;
        });

        foreach (var expected in new[] { typeof(SpeakerNamed), typeof(FiefRulerNominated), typeof(FiefRulerVoted), typeof(FiefRulerPlaced), typeof(InfluencePlayed) })
            Assert.Contains(expected, rendered);
    }

    #endregion CompleteGames

    #region Support

    private static Game CreateGame(params Faction[] factions)
    {
        var game = new Game();
        foreach (var faction in factions)
        {
            var player = new Player(game, faction) { Seat = game.Players.Count };
            player.AssignLeaders(game);
            game.Players.Add(player);
        }

        Set(game, nameof(Game.TreacheryDiscardPile), new Deck<TreacheryCard>(new LoggedRandom()));
        Invoke(game, "SetUpLandsraad");
        foreach (var player in game.Players) player.InitializeHomeworld(game.Map.Homeworlds.First(w => w.Faction == player.Faction && w.IsHomeOfNormalForces), 20, 0);
        return game;
    }

    private static Game CreateElection(Faction first, Faction second, params Faction[] others)
    {
        var game = CreateGame([Faction.Crimson, first, second, Faction.Black, .. others]);
        Set(game, nameof(Game.CurrentTurn), 1);
        Set(game, nameof(Game.CurrentPhase), Phase.FiefRulerVote);
        game.FiefRulerNominees.AddRange([first, second]);
        return game;
    }

    private static void Vote(Game game, Faction voter, Faction nominee)
    {
        Assert.IsTrue(FiefRulerVoted.IsApplicable(game, game.GetPlayer(voter)!));
        Assert.IsNull(new FiefRulerVoted(game, voter) { Nominee = nominee }.Execute(true, true));
    }

    private static Game CreateBotGame(Ruleset ruleset, bool withLandsraad, int turns = 2)
    {
        Message.DefaultDescriber = DefaultSkin.Default;
        var game = new Game(Game.LatestVersion, new Participation());
        var rules = Game.RulesetDefinition[ruleset].ToList();
        rules.Add(Rule.FillWithBots);
        var others = EstablishPlayers.AvailableFactions(rules).Where(f => f != Faction.Crimson).ToList();

        var establishPlayers = new EstablishPlayers(game, Faction.None)
        {
            Seed = 1729,
            Settings = new GameSettings
            {
                InitialRules = rules,
                AllowedFactionsInPlay = withLandsraad ? [Faction.Crimson, .. others.Take(5)] : others,
                MaximumTurns = turns,
                NumberOfPlayers = 6
            }
        };

        Assert.IsNull(establishPlayers.Execute(true, true)?.ToString(DefaultSkin.Default));
        return game;
    }

    private static void PlayUntil(Game game, Func<Game, bool> reached)
    {
        var bots = game.Players.ToDictionary(p => p.Faction, p => new BasicBot(game, p, BotParameters.GetDefaultParameters(p.Faction)));

        for (var eventNumber = 0; !reached(game); eventNumber++)
        {
            Assert.IsLessThan(3_000, eventNumber);
            foreach (var player in game.Players.Where(p => !bots.ContainsKey(p.Faction))) bots.Add(player.Faction, new BasicBot(game, player, BotParameters.GetDefaultParameters(player.Faction)));
            var gameEvent = DetermineBotEvent(game, bots);
            Assert.IsNotNull(gameEvent, $"No bot could act in phase {game.CurrentPhase}.");
            gameEvent.Time = DateTimeOffset.UnixEpoch.AddSeconds(eventNumber);
            Assert.IsNull(gameEvent.Execute(true, true)?.ToString(DefaultSkin.Default), $"Invalid {gameEvent.GetType().Name} in phase {game.CurrentPhase}.");
        }
    }

    private static GameEvent? DetermineBotEvent(Game game, Dictionary<Faction, BasicBot> bots)
    {
        foreach (var priority in new Func<BasicBot, List<Type>, GameEvent?>[]
                 {
                     (bot, actions) => bot.DetermineHighestPriorityInPhaseAction(actions),
                     (bot, actions) => bot.DetermineHighPriorityInPhaseAction(actions),
                     (bot, actions) => bot.DetermineMiddlePriorityInPhaseAction(actions),
                     (bot, actions) => bot.DetermineLowPriorityInPhaseAction(actions),
                     (bot, actions) => bot.DetermineEndPhaseAction(actions)
                 })
            foreach (var player in game.Players)
                if (priority(bots[player.Faction], game.GetApplicableEvents(player, true)) is { } gameEvent)
                    return gameEvent;

        return null;
    }

    private static void Set(Game game, string name, object value) =>
        typeof(Game).GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.SetValue(game, value);

    private static void Invoke(Game game, string name, params object?[] values) =>
        typeof(Game).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.Invoke(game, values);

    #endregion Support
}

file static class LandsraadTestExtensions
{
    /// <summary>Places forces from reserves in Arrakeen.</summary>
    public static void Ship(this Player player, Game game, int amount) => player.ShipForces(game.Map.Arrakeen, amount);
}
