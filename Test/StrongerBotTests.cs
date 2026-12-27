/*
 * Copyright (C) 2020-2025 Ronald Ossendrijver (admin@treachery.online)
 * This program is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of the License, or (at your option) any later version. This
 * program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public License for more details. You should have
 * received a copy of the GNU General Public License along with this program. If not, see <http://www.gnu.org/licenses/>.
 */

namespace Treachery.Test;

[TestClass]
public sealed class StrongerBotTests
{
    private const int Turns = 6;

    private static Game NewGame(int seed)
    {
        var rules = Game.RulesetDefinition[Ruleset.AllExpansionsAdvancedGame].ToList();
        rules.Add(Rule.FillWithBots);
        var game = new Game();
        new EstablishPlayers(game, Faction.None)
        {
            Players = [],
            Seed = seed,
            Time = DateTime.Now,
            Settings = new GameSettings
            {
                InitialRules = rules,
                AllowedFactionsInPlay = EstablishPlayers.AvailableFactions(rules).ToList(),
                MaximumTurns = Turns,
                NumberOfPlayers = 6
            }
        }.Execute(false, true);
        return game;
    }

    private static Dictionary<Player, StrongerBot> BotsFor(Game game) =>
        game.Players.ToDictionary(p => p, p => new StrongerBot(game, p, BotParameters.GetDefaultParameters(p.Faction)));

    /// <summary>Plays to the end of the game, letting the test look at (and act on) the game before each decision.</summary>
    private static void Play(Game game, Dictionary<Player, StrongerBot> bots, Action? beforeDecision = null, Action<GameEvent>? beforeExecution = null)
    {
        while (game.CurrentPhase != Phase.GameEnded)
        {
            Assert.IsLessThan(6000, game.History.Count, $"The game does not end; stuck in {game.CurrentPhase}");
            beforeDecision?.Invoke();
            var events = game.Players.ToDictionary(p => p, p => game.GetApplicableEvents(p, true));
            var decision =
                game.Players.Select(p => bots[p].DetermineHighestPriorityInPhaseAction(events[p])).FirstOrDefault(e => e != null) ??
                game.Players.Select(p => bots[p].DetermineHighPriorityInPhaseAction(events[p])).FirstOrDefault(e => e != null) ??
                game.Players.Select(p => bots[p].DetermineMiddlePriorityInPhaseAction(events[p])).FirstOrDefault(e => e != null) ??
                game.Players.Select(p => bots[p].DetermineLowPriorityInPhaseAction(events[p])).FirstOrDefault(e => e != null) ??
                game.Players.Select(p => bots[p].DetermineEndPhaseAction(events[p])).FirstOrDefault(e => e != null);

            Assert.IsNotNull(decision, $"No bot acts in {game.CurrentPhase}");
            Assert.IsNull(decision.Validate(), $"{decision.GetType().Name} by {decision.Initiator}");
            beforeExecution?.Invoke(decision);
            decision.Time = DateTime.Now;
            decision.Execute(false, true);
        }
    }

    private static DealOffered ForfeitOffer(Game game, Player from, Player to, Territory territory, Faction loser, int price = 0, int benefit = 0) => new(game, from.Faction)
    {
        To = [to.Faction],
        Type = DealType.ForfeitBattle,
        DealParameter1 = territory.Id.ToString(),
        DealParameter2 = loser.ToString(),
        EndPhase = Phase.TurnConcluded,
        Price = price,
        Benefit = benefit
    };

    /// <summary>The first battle that is about to be fought between two players.</summary>
    private static (Player A, Player B, Territory Territory)? UpcomingBattle(Game game) => game.CurrentPhase != Phase.BeginningOfBattle ? null :
        game.Players.SelectMany(a => Battle.BattlesToBeFought(game, a).Select(f => ((Player, Player, Territory)?)(a, game.GetPlayer(f.Faction)!, f.Territory))).FirstOrDefault();

    [TestMethod]
    [DataRow(11)]
    [DataRow(12)]
    [DataRow(13)]
    public void PlaysCompleteGames(int seed)
    {
        var game = NewGame(seed);
        Play(game, BotsFor(game));
        Assert.IsNotEmpty(game.Winners);
    }

    [TestMethod]
    public void HonoursForfeitDealsUnlessAVoiceForcesACard()
    {
        var plansUnderDeal = 0;
        for (var seed = 21; seed < 27; seed++)
        {
            var game = NewGame(seed);
            var turnOfLastDeal = 0;

            Play(game, BotsFor(game),
                () =>
                {
                    if (game.CurrentTurn == turnOfLastDeal || UpcomingBattle(game) is not { } battle) return;
                    turnOfLastDeal = game.CurrentTurn;
                    var offer = ForfeitOffer(game, battle.A, battle.B, battle.Territory, battle.A.Faction);
                    Assert.IsNull(offer.Execute(true, true));
                    Assert.IsNull(offer.Acceptance(battle.B.Faction).Execute(true, true));
                },
                e =>
                {
                    if (e is not Battle plan || game.CurrentVoice is { Must: true }) return;
                    var opponent = game.CurrentBattle!.OpponentOf(plan.Initiator)!.Faction;
                    var deal = game.Deals.FirstOrDefault(d => d.Type == DealType.ForfeitBattle && d.GetParameter1<Territory>(game) == game.CurrentBattle.Territory &&
                                                              new[] { d.BoundFaction, d.ConsumingFaction }.Order().SequenceEqual(new[] { plan.Initiator, opponent }.Order()));
                    if (deal == null) return;

                    plansUnderDeal++;
                    Assert.IsNull(plan.Weapon, $"{plan.Initiator} plays a weapon");
                    Assert.IsNull(plan.Defense, $"{plan.Initiator} plays a defense");
                    if (deal.ForfeitBattleLoser() == plan.Initiator)
                        Assert.AreEqual(0, plan.Forces + plan.ForcesAtHalfStrength + plan.SpecialForces + plan.SpecialForcesAtHalfStrength, $"{plan.Initiator} dials");
                });
        }

        Assert.IsGreaterThan(5, plansUnderDeal);
    }

    [TestMethod]
    public void AcceptsGoodForfeitOffersAndRefusesBadOnes()
    {
        var checkedOffers = 0;
        for (var seed = 31; seed < 35; seed++)
        {
            var game = NewGame(seed);
            var bots = BotsFor(game);

            Play(game, bots, () =>
            {
                if (UpcomingBattle(game) is not { } battle || battle.A.Resources < 1) return;
                DealAccepted? Answer(DealOffered offer)
                {
                    var otherOffers = game.DealOffers.ToList();
                    game.DealOffers.Clear();
                    Assert.IsNull(offer.Execute(true, true));
                    var answer = bots[battle.B].DetermineMiddlePriorityInPhaseAction([typeof(DealAccepted)]) as DealAccepted;
                    game.DealOffers.Clear();
                    game.DealOffers.AddRange(otherOffers);
                    return answer;
                }

                if (game.Deals.Any(d => d.Type == DealType.ForfeitBattle) || game.EconomicsStatus == BrownEconomicsStatus.Double) return;
                Assert.IsNotNull(Answer(ForfeitOffer(game, battle.A, battle.B, battle.Territory, battle.A.Faction, benefit: 1)), "They forfeit and pay me");
                Assert.IsNull(Answer(ForfeitOffer(game, battle.A, battle.B, battle.Territory, battle.B.Faction)), "I forfeit for nothing");
                Assert.IsNull(Answer(ForfeitOffer(game, battle.A, battle.B, battle.Territory, battle.A.Faction, price: battle.B.Resources + 1)), "I can't afford it");
                checkedOffers++;
            });
        }

        Assert.IsGreaterThan(5, checkedOffers);
    }

    [TestMethod]
    public void OnlyMakesDealsAboutBattlesThatWillBeFought()
    {
        var offers = 0;
        for (var seed = 41; seed < 49; seed++)
        {
            var game = NewGame(seed);
            Play(game, BotsFor(game), beforeExecution: e =>
            {
                if (e is not DealOffered { Type: DealType.ForfeitBattle, Cancel: false } offer) return;
                offers++;
                var territory = Deal.GetParameter1<Territory>(game, offer.Type, offer.DealParameter1!);
                Assert.IsTrue(Battle.BattlesToBeFought(game, offer.Player).Any(f => f.Territory == territory && offer.To.Contains(f.Faction)),
                    $"{offer.Initiator} offers to forfeit a battle against {offer.To[0]} in {territory} that will not take place");
            });
        }

        Assert.IsGreaterThan(5, offers);
    }

    [TestMethod]
    public void NeverCallsATraitorInABattleThatIsAgreed()
    {
        var agreedBattles = 0;
        for (var seed = 51; seed < 57; seed++)
        {
            var game = NewGame(seed);
            var bots = BotsFor(game);
            Play(game, bots,
                () =>
                {
                    if (UpcomingBattle(game) is not { } battle || game.Deals.Any(d => d.Type == DealType.ForfeitBattle)) return;
                    var offer = ForfeitOffer(game, battle.A, battle.B, battle.Territory, battle.A.Faction);
                    Assert.IsNull(offer.Execute(true, true));
                    Assert.IsNull(offer.Acceptance(battle.B.Faction).Execute(true, true));
                },
                e =>
                {
                    if (e is not TreacheryCalled call || game.CurrentBattle is not { } battle) return;
                    if (!game.Deals.Any(d => d.Type == DealType.ForfeitBattle && d.GetParameter1<Territory>(game) == battle.Territory &&
                                             new[] { d.BoundFaction, d.ConsumingFaction }.Order().SequenceEqual(new[] { battle.Aggressor, battle.Defender }.Order()))) return;

                    // Make every leader in this battle a traitor to the one deciding, so only the deal keeps it from calling.
                    agreedBattles++;
                    var opponentHero = game.CurrentBattle.PlanOfOpponent(call.Player)?.Hero;
                    if (opponentHero != null) call.Player.Traitors.Add(opponentHero);
                    var decision = bots[call.Player].DetermineHighestPriorityInPhaseAction([typeof(TreacheryCalled)]) ??
                                   bots[call.Player].DetermineHighPriorityInPhaseAction([typeof(TreacheryCalled)]) ??
                                   bots[call.Player].DetermineMiddlePriorityInPhaseAction([typeof(TreacheryCalled)]) ??
                                   bots[call.Player].DetermineLowPriorityInPhaseAction([typeof(TreacheryCalled)]);
                    if (opponentHero != null) call.Player.Traitors.Remove(opponentHero);
                    Assert.IsFalse((decision as TreacheryCalled)?.TraitorCalled ?? false, $"{call.Initiator} calls a traitor under a deal");
                    Assert.IsFalse(call.TraitorCalled);
                });
        }

        Assert.IsGreaterThan(5, agreedBattles);
    }

    [TestMethod]
    public void RemembersWhoBrokeADealAndRefusesToDealWithThemAgain()
    {
        var (broken, refused) = (0, 0);
        for (var seed = 61; seed < 67; seed++)
        {
            var game = NewGame(seed);
            var bots = BotsFor(game);

            // One player acts in bad faith: it agrees to forfeit and then plays a normal battle plan, like a bot that knows nothing of deals.
            Faction? cheater = null;
            Play(game, bots, () =>
            {
                if (UpcomingBattle(game) is not { } battle || game.Deals.Any(d => d.Type == DealType.ForfeitBattle)) return;

                if (cheater == null)
                {
                    cheater = battle.A.Faction;
                    bots[battle.A] = new StrongerBot(game, battle.A, BotParameters.GetDefaultParameters(battle.A.Faction), new HashSet<string>());
                    var offer = ForfeitOffer(game, battle.A, battle.B, battle.Territory, battle.A.Faction);
                    Assert.IsNull(offer.Execute(true, true));
                    Assert.IsNull(offer.Acceptance(battle.B.Faction).Execute(true, true));
                    return;
                }

                var breakers = StrongerBot.ForfeitDealBreakers(game);
                Assert.IsTrue(breakers.All(f => f == cheater), "Only the cheater can be to blame: " + string.Join(", ", breakers));
                if (!breakers.Contains(battle.A.Faction) || battle.A.Resources < 1 || game.EconomicsStatus == BrownEconomicsStatus.Double) return;

                var otherOffers = game.DealOffers.ToList();
                game.DealOffers.Clear();
                Assert.IsNull(ForfeitOffer(game, battle.A, battle.B, battle.Territory, battle.A.Faction, benefit: 1).Execute(true, true));
                Assert.IsNull(bots[battle.B].DetermineMiddlePriorityInPhaseAction([typeof(DealAccepted)]), "Accepts another promise from a player who broke one");
                game.DealOffers.Clear();
                game.DealOffers.AddRange(otherOffers);
                refused++;
            });

            if (StrongerBot.ForfeitDealBreakers(game).Count > 0) broken++;
        }

        Assert.IsGreaterThan(1, broken);
        Assert.IsGreaterThan(0, refused);
    }

    /// <summary>Pink can leave a battle to its ally. Its deal does not cover that battle, so then nobody breaks it.</summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void OnlyThoseWhoFightTheBattleCanBreakItsDeal(bool pinksAllyFights)
    {
        var game = NewGame(1);
        var territory = game.Map.Territories(false).First(t => t.IsStronghold);
        var weapon = game.TreacheryDeck!.Items.First(c => c.IsWeapon && !c.IsUseless);
        game.History.AddRange(
        [
            new DealAccepted(game, Faction.Yellow) { BoundFaction = Faction.Pink, Type = DealType.ForfeitBattle, DealParameter1 = territory.Id.ToString(), DealParameter2 = nameof(Faction.Pink) },
            new BattleInitiated(game, Faction.Pink) { Target = Faction.Yellow, Territory = territory },
            new BattleClaimed(game, Faction.Pink) { Passed = pinksAllyFights },
            new Battle(game, Faction.Yellow) { Weapon = weapon }
        ]);
        Assert.IsEmpty(StrongerBot.ForfeitDealBreakers(game), "One plan alone does not tell who fights");

        game.History.Add(new Battle(game, pinksAllyFights ? Faction.Black : Faction.Pink) { Forces = 3 });
        game.History.Add(new TreacheryCalled(game, Faction.Pink) { TraitorCalled = true });

        Faction[] expected = pinksAllyFights ? [] : [Faction.Pink, Faction.Yellow];
        CollectionAssert.AreEquivalent(expected, StrongerBot.ForfeitDealBreakers(game).ToArray());
    }

    /// <summary>A bot that uses agreed battles to get rid of a worthless card.</summary>
    private sealed class JunkDumpingBot(Game game, Player player) : StrongerBot(game, player, BotParameters.GetDefaultParameters(player.Faction))
    {
        protected override Battle DetermineBattlePlan(bool includeLeaderInFrontOfShield)
        {
            var plan = base.DetermineBattlePlan(includeLeaderInFrontOfShield);
            if (CurrentBattleIsNotAgreed || plan is not { Weapon: null, Hero: not null }) return plan;
            plan.Weapon = Player.TreacheryCards.FirstOrDefault(c => c.IsUseless);
            if (plan.Validate() != null) plan.Weapon = null;
            return plan;
        }

        private bool CurrentBattleIsNotAgreed => ForfeitDealFor(Game.CurrentBattle?.Territory, Game.CurrentBattle?.OpponentOf(Player)) == null;
    }

    [TestMethod]
    public void ThrowingAwayAWorthlessCardDoesNotBreakADeal()
    {
        var dumped = 0;
        for (var seed = 101; seed < 121 && dumped < 2; seed++)
        {
            var game = NewGame(seed);
            var bots = game.Players.ToDictionary(p => p, p => (StrongerBot)new JunkDumpingBot(game, p));
            Play(game, bots, () =>
            {
                if (UpcomingBattle(game) is { } battle && game.Deals.All(d => d.Type != DealType.ForfeitBattle))
                {
                    var offer = ForfeitOffer(game, battle.A, battle.B, battle.Territory, battle.A.Faction);
                    if (offer.Execute(true, true) == null) offer.Acceptance(battle.B.Faction).Execute(true, true);
                }

                if (game.LatestEvent() is Battle { Weapon.IsUseless: true } plan && game.CurrentBattle is { } current &&
                    game.Deals.Any(d => d.Type == DealType.ForfeitBattle && d.GetParameter1<Territory>(game) == current.Territory && (d.BoundFaction == plan.Initiator || d.ConsumingFaction == plan.Initiator))) dumped++;
            });

            Assert.IsEmpty(StrongerBot.ForfeitDealBreakers(game));
        }

        Assert.IsGreaterThan(0, dumped);
    }

    /// <summary>The solo game saves after every event and writes each event only once. Whenever it is resumed, it must be the same game.</summary>
    [TestMethod]
    [DataRow(71)]
    [DataRow(72)]
    [DataRow(73)]
    public void SavingEventByEventKeepsTheWholeGame(int seed)
    {
        var game = NewGame(seed);
        var writer = new GameStateWriter();
        var moves = new List<string>();
        Play(game, BotsFor(game), () =>
        {
            var saved = Save(game);
            if (game.History.Count % 100 == 0 || game.LatestEvent() is PortableAntidoteUsed) AssertResumesAs(game, saved);
        });
        AssertResumesAs(game, Save(game));

        var undone = game.Undo(game.History.Count / 2);
        AssertResumesAs(undone, Save(undone));
        Play(undone, BotsFor(undone), () => Save(undone));
        AssertResumesAs(undone, Save(undone));

        string Save(Game g)
        {
            var (from, added) = writer.GetChanges(g);
            moves.RemoveRange(from, moves.Count - from);
            moves.AddRange(added);
            Assert.HasCount(g.History.Count, moves);
            return $"{{\"Version\":{g.Version},\"_events\":[{string.Join(",", moves)}]}}";
        }
    }

    /// <summary>Every undo keeps the game as it was. A long game with many of them would fill up a phone.</summary>
    [TestMethod]
    public void TheLastThreeUndosCanBeRestored()
    {
        var game = NewGame(74);
        Play(game, BotsFor(game), () => { });
        var states = new List<string>();
        for (var i = 0; i < 5; i++)
        {
            states.Add(GameState.GetStateAsString(game));
            game = game.Undo(game.History.Count - 10);
        }

        for (var i = 4; i >= 2; i--)
        {
            Assert.AreEqual(10, game.RecentlyUndoneEventCount);
            game = game.RestoreRecentlyUndone();
            Assert.AreEqual(states[i], GameState.GetStateAsString(game));
        }

        Assert.AreEqual(0, game.RecentlyUndoneEventCount);
        Assert.AreSame(game, game.RestoreRecentlyUndone());
    }

    private static void AssertResumesAs(Game game, string saved)
    {
        Assert.IsNull(Game.TryLoad(GameState.Load(saved), new Participation(), false, false, out var resumed));
        Assert.IsNotNull(resumed);
        Assert.AreEqual(GameState.GetStateAsString(game), GameState.GetStateAsString(resumed));
        Assert.AreEqual(Summary(game), Summary(resumed));

        // The solo client loads like this, to be able to show how far it is.
        var steps = 0;
        var (error, stepped) = Game.TryLoadInSteps(GameState.Load(saved), new Participation(), false, false, done => { steps = done; return Task.CompletedTask; }).GetAwaiter().GetResult();
        Assert.IsNull(error);
        Assert.AreEqual(game.History.Count, steps);
        Assert.AreEqual(Summary(game), Summary(stepped!));
        Assert.AreEqual(GameState.GetStateAsString(game), GameState.GetStateAsString(stepped!));

        static string Summary(Game g) => $"{g.CurrentTurn} {g.CurrentPhase} " + string.Join("; ", g.Players.Select(p =>
            $"{p.Faction} {p.Ally} {p.Resources} {p.ForcesInReserve} {p.ForcesKilled} {string.Join(",", p.TreacheryCards.Select(c => c.Id))} {string.Join(",", p.Leaders.Select(l => l.Id))}"));
    }

    private sealed class ExpectingBot(Game game, Player player) : StrongerBot(game, player, BotParameters.GetDefaultParameters(player.Faction))
    {
        public string Expected(Player opponent, Territory territory) => string.Join("; ", LikelyPlans(opponent, territory).Select(p =>
            $"{p.Hero?.Id} {p.Weapon?.Id} {p.Defense?.Id} {p.Forces} {p.ForcesAtHalfStrength} {p.SpecialForces} {p.SpecialForcesAtHalfStrength}"));
    }

    /// <summary>Bots prepare for the plans an opponent is likely to have. Cards they have not seen must not influence that.</summary>
    [TestMethod]
    public void DoesNotPeekAtUnseenCardsOrPlans()
    {
        var compared = 0;
        for (var seed = 81; seed < 85; seed++)
        {
            var game = NewGame(seed);
            Play(game, BotsFor(game), beforeExecution: e =>
            {
                if (e is not Battle plan || game.CurrentBattle?.OpponentOf(plan.Player) is not { } me || game.CurrentPrescience != null) return;

                // The opponent is about to submit its plan; look at it from the other side of the table, with and without different cards.
                var opponent = plan.Player;
                var known = game.KnownCards(me);
                var unseen = opponent.TreacheryCards.Where(c => !known.Contains(c)).ToList();
                var others = TreacheryCardManager.GetCardsInPlay(game).Where(c => !known.Contains(c) && !unseen.Contains(c) && !game.TreacheryDiscardPile!.Items.Contains(c)).Take(unseen.Count).ToList();
                if (unseen.Count == 0 || others.Count < unseen.Count) return;

                var bot = new ExpectingBot(game, me);
                var expected = bot.Expected(opponent, game.CurrentBattle.Territory!);
                Assert.AreNotEqual("", expected);
                foreach (var card in unseen) opponent.TreacheryCards.Remove(card);
                opponent.TreacheryCards.AddRange(others);
                var expectedWithOtherCards = bot.Expected(opponent, game.CurrentBattle.Territory!);
                foreach (var card in others) opponent.TreacheryCards.Remove(card);
                opponent.TreacheryCards.AddRange(unseen);
                Assert.AreEqual(expected, expectedWithOtherCards);
                compared++;
            });
        }

        Assert.IsGreaterThan(20, compared);
    }

    /// <summary>A bot that wants two impossible things: to swap factions with itself and to bid less than nothing.</summary>
    private sealed class FaultyBot(Game game, Player player) : StrongerBot(game, player, BotParameters.GetDefaultParameters(player.Faction))
    {
        protected override FactionTradeOffered DetermineFactionTradeOffered() => new(Game, Faction) { Target = Faction };

        protected override Bid DetermineBid() => new(Game, Faction) { Amount = -1 };
    }

    [TestMethod]
    public void AnImpossibleWishDoesNotKeepABotFromItsOtherOptions()
    {
        var game = NewGame(91);
        Play(game, BotsFor(game), () =>
        {
            if (game.CurrentTurn > 1) return;
            foreach (var player in game.Players.Where(p => game.GetApplicableEvents(p, true).Contains(typeof(StormDialled))))
            {
                var bot = new FaultyBot(game, player);
                Assert.IsInstanceOfType<StormDialled>(bot.DetermineLowPriorityInPhaseAction([typeof(FactionTradeOffered), typeof(StormDialled)]));
                Assert.HasCount(1, bot.DrainInvalidDecisions());
            }
        });
    }

    /// <summary>In the solo game nobody can step in when a bot gets stuck, so a plain bot takes over for that decision.</summary>
    [TestMethod]
    public void SoloGameGoesOnWhenABotWantsSomethingImpossible()
    {
        var game = NewGame(91);
        var team = new BotTeam((g, p) => new FaultyBot(g, p));
        var bids = 0;
        while (game.CurrentPhase != Phase.GameEnded && game.CurrentTurn < 4)
        {
            Assert.IsLessThan(3000, game.History.Count);
            var action = team.NextAction(game) ??
                         game.Players.Select(p => new BasicBot(game, p, BotParameters.GetDefaultParameters(p.Faction)).DetermineEndPhaseAction(game.GetApplicableEvents(p, true))).FirstOrDefault(e => e != null);
            Assert.IsNotNull(action, $"The bots are stuck in {game.CurrentPhase}");
            Assert.IsNull(action.Validate());
            if (action is Bid) bids++;
            action.Time = DateTime.Now;
            action.Execute(false, true);
        }

        Assert.IsGreaterThan(5, bids);
    }

    /// <summary>Shows the plan of a bot that shipped only to keep up appearances.</summary>
    private sealed class DummyShipper(Game game, Player player) : BasicBot(game, player, BotParameters.GetDefaultParameters(player.Faction))
    {
        public Battle Plan(Player opponent, Territory territory) => ConstructLostBattleMinimizingLosses(opponent, territory);
    }

    /// <summary>
    /// The Emperor's Sardaukar fight for free while its homeworld is strong. With Arrakeen's advantage too, the bot planned to pay for all its other
    /// forces. If it couldn't, its plan was refused over and over and the game stopped.
    /// </summary>
    [TestMethod]
    public void GivingUpABattleIsFreeForTheEmperorInArrakeen()
    {
        var game = NewGame(Enumerable.Range(1, 100).First(seed => NewGame(seed).IsPlaying(Faction.Red)));
        var team = new BotTeam((g, p) => new StrongerBot(g, p, BotParameters.GetDefaultParameters(p.Faction)));
        while (game.CurrentPhase != Phase.BeginningOfBattle)
        {
            var action = team.NextAction(game) ??
                         game.Players.Select(p => new BasicBot(game, p, BotParameters.GetDefaultParameters(p.Faction)).DetermineEndPhaseAction(game.GetApplicableEvents(p, true))).FirstOrDefault(e => e != null);
            Assert.IsNotNull(action);
            action.Execute(false, true);
        }

        var red = game.GetPlayer(Faction.Red)!;
        var opponent = game.Players.First(p => p != red && p != red.AlliedPlayer);
        red.AddForces(game.Map.Arrakeen, 8, false);
        red.AddSpecialForces(game.Map.Arrakeen, 4, false);
        opponent.AddForces(game.Map.Arrakeen, 5, false);
        red.Resources = 3;
        game.StrongholdOwnership[game.Map.Arrakeen] = Faction.Red;
        Assert.IsNull(new BattleInitiated(game, Faction.Red) { Target = opponent.Faction, Territory = game.Map.Arrakeen.Territory }.Execute(false, true));
        Assert.IsTrue(Battle.MustPayForAnyForcesInBattle(game, red));
        Assert.IsFalse(Battle.MustPayForSpecialForcesInBattle(game, red));

        var plan = new DummyShipper(game, red).Plan(opponent, game.Map.Arrakeen.Territory);

        Assert.IsNull(plan.Validate());
        Assert.AreEqual(0, plan.Cost(game));
        Assert.AreEqual(red.ForcesIn(game.Map.Arrakeen.Territory) + red.SpecialForcesIn(game.Map.Arrakeen.Territory), plan.TotalForces);
    }
}
