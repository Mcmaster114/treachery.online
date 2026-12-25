/*
 * Copyright (C) 2020-2025 Ronald Ossendrijver (admin@treachery.online)
 * This program is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of the License, or (at your option) any later version. This
 * program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public License for more details. You should have
 * received a copy of the GNU General Public License along with this program. If not, see <http://www.gnu.org/licenses/>.
 */

namespace Treachery.Bots;

/// <summary>
/// Deals to forfeit a battle (DealType.ForfeitBattle). The game does not enforce them, so both sides play by them:
/// the loser plays its lowest leader with no weapon, defense or dial; the winner uses no weapons, defenses, traitors or captures.
/// A player who breaks one gets no further deals of this kind.
/// </summary>
public partial class StrongerBot
{
    private const float ValueOfForce = 1.5f;
    private const float ValueOfStronghold = 4;

    /// <summary>Honours forfeit deals; any bot that can make or accept them must.</summary>
    private bool HandlesDeals => Uses("deals") || Uses("offer-forfeit");

    #region Honouring deals

    /// <summary>The forfeit deal between me and my opponent that covers the battle in this territory, if any.</summary>
    protected Deal? ForfeitDealFor(Territory? territory, Player? opponent) => ForfeitDealBetween(territory, Faction, opponent?.Faction);

    private Deal? ForfeitDealBetween(Territory? territory, Faction one, Faction? other)
    {
        if (territory == null || other == null) return null;

        return Game.Deals.FirstOrDefault(deal =>
            deal.Type == DealType.ForfeitBattle &&
            deal.GetParameter1<Territory>(Game) == territory &&
            ((deal.BoundFaction == one && deal.ConsumingFaction == other) ||
             (deal.ConsumingFaction == one && deal.BoundFaction == other)) &&
            deal.ForfeitBattleLoser() is { } loser && (loser == one || loser == other));
    }

    /// <summary>Whether the current battle, mine or my ally's, is covered by a forfeit deal between its two sides.</summary>
    private bool CurrentBattleIsAgreed => Game.CurrentBattle is { } battle && ForfeitDealBetween(battle.Territory, battle.Aggressor, battle.Defender) != null;

    private Deal? CurrentForfeitDeal => ForfeitDealFor(Game.CurrentBattle?.Territory, Game.CurrentBattle?.OpponentOf(Player));

    private bool IForfeitCurrentBattle => CurrentForfeitDeal?.ForfeitBattleLoser() == Faction;

    protected override Battle DetermineBattlePlan(bool includeLeaderInFrontOfShield)
    {
        var plan = base.DetermineBattlePlan(includeLeaderInFrontOfShield);
        if (!HandlesDeals || CurrentForfeitDeal == null)
            return Uses("plan-battles") && !includeLeaderInFrontOfShield ? BestPlanOnAverage(plan) : plan;

        var agreed = IForfeitCurrentBattle ? ForfeitingPlan() : WinningPlanAgainstForfeit(plan);
        var error = agreed.Validate();
        if (error != null) Trace?.Invoke($"{Faction} {(IForfeitCurrentBattle ? "forfeit" : "winner")} plan invalid: {error.ToString(DefaultSkin.Default)}");
        return error == null ? agreed : plan;
    }

    /// <summary>Lowest leader (a real one before a Cheap Hero card), no weapon, defense or dial.</summary>
    private Battle ForfeitingPlan()
    {
        var heroes = HeroesForBattle(Game, Player, false).ToList();
        var hero = heroes.Where(h => h is not TreacheryCard).LowestOrDefault(h => h.Value) ?? heroes.LowestOrDefault(h => h.Value);

        return new Battle(Game, Faction)
        {
            Hero = hero,
            Weapon = null,
            Defense = null,
            Forces = 0,
            ForcesAtHalfStrength = 0,
            SpecialForces = 0,
            SpecialForcesAtHalfStrength = 0
        };
    }

    /// <summary>My usual leader without weapon or defense, dialling only what beats the opponent's lowest leader.</summary>
    private Battle WinningPlanAgainstForfeit(Battle usual)
    {
        var battle = Require(Game.CurrentBattle);
        var territory = Require(battle.Territory);
        var opponent = Require(battle.OpponentOf(Player));
        var heroes = HeroesForBattle(Game, Player, false).ToList();
        var hero = usual.Hero != null && heroes.Contains(usual.Hero) ? usual.Hero : heroes.HighestOrDefault(h => h.Value);

        var opponentPlan = new Battle(Game, opponent.Faction)
        {
            Hero = HeroesForBattle(Game, opponent, false).Where(h => h is not TreacheryCard).LowestOrDefault(h => h.Value),
            Weapon = null,
            Defense = null
        };

        var plan = new Battle(Game, Faction)
        {
            Hero = hero,
            Weapon = null,
            Defense = null,
            Messiah = usual.Messiah,
            BankerBonus = 0
        };

        // Add forces until the game's own calculation has me winning, paying for them while I can.
        var iAmAggressor = battle.Aggressor == Faction;
        var normalLeft = Battle.MaxForces(Game, Player, false);
        var specialLeft = Battle.MaxForces(Game, Player, true);
        var mustPay = Battle.MustPayForAnyForcesInBattle(Game, Player);
        bool Wins() => Battle.DetermineBattleOutcome(iAmAggressor ? plan : opponentPlan, iAmAggressor ? opponentPlan : plan, territory, Game).Winner == Player;

        while (!Wins() && normalLeft + specialLeft > 0)
        {
            var special = specialLeft > 0;
            if (special) { plan.SpecialForces++; specialLeft--; }
            else { plan.Forces++; normalLeft--; }

            if (!mustPay || plan.Cost(Game) <= Resources) continue;
            if (special) { plan.SpecialForces--; plan.SpecialForcesAtHalfStrength++; }
            else { plan.Forces--; plan.ForcesAtHalfStrength++; }
        }

        return Wins() ? plan : WithoutCards(usual);
    }

    /// <summary>A copy of the plan without cards; the original must stay valid in case a Voice requires a card.</summary>
    private Battle WithoutCards(Battle plan) => new(Game, Faction)
    {
        Hero = plan.Hero,
        Weapon = null,
        Defense = null,
        Messiah = plan.Messiah,
        Forces = plan.Forces,
        ForcesAtHalfStrength = plan.ForcesAtHalfStrength,
        SpecialForces = plan.SpecialForces,
        SpecialForcesAtHalfStrength = plan.SpecialForcesAtHalfStrength,
        AllyContributionAmount = plan.AllyContributionAmount,
        BankerBonus = plan.BankerBonus,
        SpiceBonus = plan.SpiceBonus,
        SolarisCardId = plan.SolarisCardId
    };

    /// <summary>A Voice could force cards into a battle that is to be fought without them.</summary>
    protected override Voice? DetermineVoice() => HandlesDeals && CurrentBattleIsAgreed ? null : base.DetermineVoice();

    /// <summary>Calling a traitor would overturn the agreed result, whichever side I'm on.</summary>
    protected override TreacheryCalled? DetermineTreacheryCalled()
    {
        var call = base.DetermineTreacheryCalled();
        if (call is { TraitorCalled: true } && HandlesDeals && CurrentBattleIsAgreed)
            return new TreacheryCalled(Game, Faction) { TraitorCalled = false };

        return call;
    }

    protected override Captured DetermineCaptured()
    {
        if (HandlesDeals && Game.Deals.Any(deal => deal.Type == DealType.ForfeitBattle && deal.ForfeitBattleLoser() is { } loser && loser != Faction &&
                                                    (deal.BoundFaction == Faction || deal.ConsumingFaction == Faction) &&
                                                    deal.GetParameter1<Territory>(Game) == Game.CurrentBattle?.Territory))
            return new Captured(Game, Faction) { Passed = true };

        return base.DetermineCaptured();
    }

    #endregion

    #region Deal breakers

    private int _breakersKnownUntil = -1;
    private readonly HashSet<Faction> _dealBreakers = [];

    /// <summary>
    /// Whether a player broke a forfeit deal earlier in this game. This is read from the game's history, so it holds after resuming a saved game or undoing.
    /// </summary>
    private bool BreaksForfeitDeals(Player player)
    {
        if (_breakersKnownUntil != Game.History.Count)
        {
            _breakersKnownUntil = Game.History.Count;
            _dealBreakers.Clear();
            _dealBreakers.UnionWith(ForfeitDealBreakers(Game));
        }

        return _dealBreakers.Contains(player.Faction);
    }

    /// <summary>The players that fought, played cards or called a traitor in a battle in which they had agreed not to.</summary>
    public static HashSet<Faction> ForfeitDealBreakers(Game game)
    {
        var result = new HashSet<Faction>();
        if (!game.History.Any(e => e is DealAccepted { Type: DealType.ForfeitBattle })) return result;

        var deals = new List<DealAccepted>();
        var shippedThisTurn = new HashSet<Faction>();
        var dealsAboutBattle = new List<DealAccepted>();
        var plans = new Dictionary<Faction, Battle>();
        var traitorCallers = new HashSet<Faction>();
        var cardsForcedByVoice = false;

        foreach (var e in game.History)
        {
            switch (e)
            {
                // Every player ships (or passes) once each turn, so a second time means that a new turn has begun and these deals are over.
                case Shipment when !shippedThisTurn.Add(e.Initiator):
                    shippedThisTurn = [e.Initiator];
                    deals.Clear();
                    break;

                case DealAccepted { Type: DealType.ForfeitBattle } deal:
                    deals.Add(deal);
                    break;

                case BattleInitiated battle:
                    JudgeBattle();
                    plans.Clear();
                    traitorCallers.Clear();
                    cardsForcedByVoice = false;
                    dealsAboutBattle = deals.Where(d => Deal.GetParameter1<Territory>(game, d.Type, d.DealParameter1 ?? "") == battle.Territory).ToList();
                    break;

                case Voice { Passed: false, Must: true }:
                    cardsForcedByVoice = true;
                    break;

                case Battle plan:
                    plans[plan.Initiator] = plan;
                    break;

                // A plan that is taken back does not count.
                case BattleRevision:
                    plans.Remove(e.Initiator);
                    break;

                case TreacheryCalled { TraitorCalled: true }:
                    traitorCallers.Add(e.Initiator);
                    break;
            }
        }

        JudgeBattle();
        return result;

        // Goes by who handed in the battle plans: Pink can leave a battle to its ally, who has made no promises.
        void JudgeBattle()
        {
            if (plans.Count != 2 || dealsAboutBattle.FirstOrDefault(d => plans.ContainsKey(d.Initiator) && plans.ContainsKey(d.BoundFaction)) is not { } deal) return;

            foreach (var plan in plans.Values)
            {
                // Throwing away a worthless card harms nobody.
                var playsCards = !cardsForcedByVoice && (plan.Weapon is { IsUseless: false } || plan.Defense is { IsUseless: false });
                var fightsOn = Deal.ForfeitBattleLoser(deal.DealParameter2) == plan.Initiator && (plan.TotalForces > 0 || plan.Messiah);
                if (playsCards || fightsOn || traitorCallers.Contains(plan.Initiator)) result.Add(plan.Initiator);
            }
        }
    }

    #endregion

    #region Accepting deals

    protected override DealAccepted? DetermineForfeitDealAccepted()
    {
        if (!Uses("deals")) return base.DetermineForfeitDealAccepted();

        foreach (var offer in DealAccepted.AcceptableDeals(Game, Player).Where(o => o.Type == DealType.ForfeitBattle))
        {
            if (offer.Price > Resources) continue;
            if (WorthAccepting(offer)) return offer.Acceptance(Faction);
        }

        return null;
    }

    private bool WorthAccepting(DealOffered offer)
    {
        var territory = Deal.GetParameter1<Territory>(Game, offer.Type, offer.DealParameter1 ?? "");
        var loser = Deal.ForfeitBattleLoser(offer.DealParameter2);
        var offerer = Game.GetPlayer(offer.Initiator);
        if (territory == null || offerer == null || (loser != Faction && loser != offer.Initiator)) return false;
        if (!BattleIsComing(territory, offerer) || ForfeitDealFor(territory, offerer) != null || BreaksForfeitDeals(offerer)) return false;

        var shortage = ExpectedDialShortage(territory, offerer);
        var spice = offer.Benefit - offer.Price;

        if (loser == Faction)
        {
            // Giving up a stronghold that would let them win is never worth it.
            if (territory.IsStronghold && Game.NumberOfVictoryPoints(offerer, true) >= Game.ThresholdForWin(offerer)) return false;

            var whatILose = ValueOfForce * Player.AnyForcesIn(territory) + (territory.IsStronghold ? ValueOfStronghold : 0);
            return shortage switch
            {
                > 2 => spice >= 1,                                          // I'd lose anyway; this keeps my leader and cards.
                >= -2 => spice >= 2 + whatILose / 2,                        // A close fight.
                _ => spice >= whatILose + ValueOfForce * offerer.AnyForcesIn(territory)  // I'd probably win.
            };
        }

        var cost = -spice;
        if (cost <= 0) return true;
        if (Resources - cost < 2) return false;

        // A badly outmatched opponent already plays no cards and no dial, so only pay when the fight is close or I'd lose it.
        var whatIGain = ValueOfForce * offerer.AnyForcesIn(territory) + (territory.IsStronghold ? ValueOfStronghold : 0);
        return shortage switch
        {
            > 2 => cost <= whatIGain + ValueOfForce * Player.AnyForcesIn(territory) / 2,
            >= -2 => cost <= whatIGain / 2,
            _ => false
        };
    }

    /// <summary>Whether my opponent and I are to fight in the territory this turn, and that battle has not started yet.</summary>
    private bool BattleIsComing(Territory territory, Player opponent) =>
        Game.CurrentMainPhase <= MainPhase.Battle &&
        Game.CurrentBattle?.Territory != territory &&
        Battle.BattlesToBeFought(Game, Player).Any(fight => fight.Territory == territory && fight.Faction == opponent.Faction);

    /// <summary>How far my strongest dial in the territory falls short of what I'd need to beat the opponent there (negative: to spare).</summary>
    private float ExpectedDialShortage(Territory territory, Player opponent)
    {
        var needed = GetDialNeeded(territory, opponent, false);
        var special = Faction == Faction.White ? 0 : Player.SpecialForcesIn(territory);
        return DetermineDialShortageForBattle(needed, opponent.Faction, territory, Player.ForcesIn(territory), special, Resources);
    }

    #endregion

    #region Offering deals

    protected override DealOffered? DetermineDealOffered()
    {
        return (Uses("offer-forfeit") ? DetermineForfeitOffer() : null) ?? base.DetermineDealOffered();
    }

    /// <summary>
    /// Before a battle I expect to lose badly has started, offer to forfeit it for a little spice: that keeps my leader and cards.
    /// </summary>
    private DealOffered? DetermineForfeitOffer()
    {
        if (LastTurn || Game.CurrentMainPhase != MainPhase.Battle || Game.Applicable(Rule.DisableResourceTransfers)) return null;
        if (Game.DealOffers.Any(o => o.Initiator == Faction && o.Type == DealType.ForfeitBattle)) return null;

        foreach (var fight in Battle.BattlesToBeFought(Game, Player))
        {
            var territory = fight.Territory;
            if (Game.GetPlayer(fight.Faction) is not { } opponent || Game.CurrentBattle?.Territory == territory) continue;
            if (ForfeitDealFor(territory, opponent) != null || opponent.Resources < 2 || BreaksForfeitDeals(opponent)) continue;
            if (territory.IsStronghold && Game.NumberOfVictoryPoints(opponent, true) >= Game.ThresholdForWin(opponent)) continue;
            if (ExpectedDialShortage(territory, opponent) <= 4) continue;

            return new DealOffered(Game, Faction)
            {
                To = [opponent.Faction],
                Type = DealType.ForfeitBattle,
                DealParameter1 = territory.Id.ToString(),
                DealParameter2 = Faction.ToString(),
                Price = Math.Min(opponent.Resources / 2, 2 + (int)(ValueOfForce * Player.AnyForcesIn(territory) / 2)),
                EndPhase = Phase.TurnConcluded,
                Text = ""
            };
        }

        return null;
    }

    protected override DealOffered? DetermineDealCancelled()
    {
        if (HandlesDeals)
        {
            // Withdraw a forfeit offer once its battle has started or can no longer happen.
            var stale = Game.DealOffers.FirstOrDefault(o => o.Initiator == Faction && o.Type == DealType.ForfeitBattle &&
                (Deal.GetParameter1<Territory>(Game, o.Type, o.DealParameter1 ?? "") is not { } territory ||
                 o.To.Length != 1 || Game.GetPlayer(o.To[0]) is not { } opponent ||
                 !BattleIsComing(territory, opponent)));
            if (stale != null) return stale.Cancellation();
        }

        return base.DetermineDealCancelled();
    }

    #endregion
}
