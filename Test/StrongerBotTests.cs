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
}
