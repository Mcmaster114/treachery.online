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
/// BasicBot prepares for the strongest plan its opponent could possibly have, and gives up if it cannot beat that.
/// This bot instead scores its options against plans the opponent is likely to have, and takes the one that is best on average.
/// </summary>
public partial class StrongerBot
{
    private const int NumberOfLikelyPlans = 24;
    private const float ValueOfPlayedCard = 2;

    private record struct Cards(IHero? Hero, TreacheryCard? Weapon, TreacheryCard? Defense, bool Messiah);

    private record struct Dialled(int Forces, int ForcesAtHalfStrength, int SpecialForces, int SpecialForcesAtHalfStrength)
    {
        public int Total => Forces + ForcesAtHalfStrength + SpecialForces + SpecialForcesAtHalfStrength;
    }

    /// <summary>What is at stake in a battle, whatever plans are made for it.</summary>
    private record Stakes(BattleInitiated Battle, Player Opponent, Territory Territory, bool IAmAggressor, bool IWinTies, int MyForces, int TheirForces, float ValueOfWinning);

    /// <summary>The ways to dial, each with the strength it gives and the spice it costs me.</summary>
    private record Dials(Dialled[] Options, float[] Strengths, float[] Costs);

    /// <summary>The plan that does best on average against the plans the opponent may have.</summary>
    private Battle BestPlanOnAverage(Battle usual)
    {
        var battle = Require(Game.CurrentBattle);
        var opponent = Require(battle.OpponentOf(Player));
        var territory = Require(battle.Territory);

        if (DecidedShipmentAction == ShipmentDecision.DummyShipment || WinWasPredictedByMeThisTurn(opponent.Faction) ||
            Game.Applicable(Rule.SE_SpiceBonus) || usual.Weapon is { IsMirrorWeapon: true } || usual.BankerBonus > 0) return usual;

        var theirPlans = LikelyPlans(opponent, territory);
        if (theirPlans.Count == 0) return usual;

        var myForces = Battle.MaxForces(Game, Player, false) + Battle.MaxForces(Game, Player, true);
        var theirForces = Battle.MaxForces(Game, opponent, false) + Battle.MaxForces(Game, opponent, true);
        var stakes = new Stakes(battle, opponent, territory, battle.Aggressor == Faction, WinsTies(battle, territory) == Faction, myForces, theirForces,
            ValueOfWinning(territory, opponent) + ValueOfForce * theirForces / 2);

        // Of equally good plans the first is chosen, so my usual plan comes first.
        var options = PossibleDials(opponent, territory).Prepend(new Dialled(usual.Forces, usual.ForcesAtHalfStrength, usual.SpecialForces, usual.SpecialForcesAtHalfStrength)).Distinct().ToArray();
        var examples = options.Select(o => PlanWith(default, o)).ToArray();
        var dials = new Dials(options, examples.Select(e => e.Dial(Game, opponent.Faction)).ToArray(), examples.Select(e => (float)(e.Cost(Game) - e.AllyContributionAmount)).ToArray());

        var scored = PossibleCards(usual, territory).Distinct().Select(cards => (Cards: cards, Scores: ScoresOf(cards, dials, theirPlans, stakes))).ToArray();
        while (true)
        {
            var best = (Score: float.NegativeInfinity, Option: 0, Dial: 0);
            for (var option = 0; option < scored.Length; option++)
                for (var dial = 0; dial < options.Length; dial++)
                    if (scored[option].Scores[dial] > best.Score) best = (scored[option].Scores[dial], option, dial);

            if (float.IsNegativeInfinity(best.Score)) return usual;

            var plan = PlanWith(scored[best.Option].Cards, options[best.Dial]);
            if (plan.Validate() == null) return plan;

            // Every dial can be paid for, so these cards are not allowed, usually because of a Voice. Take the next best.
            Array.Fill(scored[best.Option].Scores, float.NegativeInfinity);
        }
    }

    private Battle PlanWith(Cards cards, Dialled dialled) => new(Game, Faction)
    {
        Hero = cards.Hero,
        Messiah = cards.Messiah,
        Weapon = cards.Weapon,
        Defense = cards.Defense,
        Forces = dialled.Forces,
        ForcesAtHalfStrength = dialled.ForcesAtHalfStrength,
        SpecialForces = dialled.SpecialForces,
        SpecialForcesAtHalfStrength = dialled.SpecialForcesAtHalfStrength,
        AllyContributionAmount = Ally != Faction.Brown ? 0 : Math.Min(
            Battle.Cost(Game, Player, dialled.Forces, dialled.SpecialForces, out _),
            Battle.MaxAllyResources(Game, Player, dialled.Forces, dialled.SpecialForces))
    };

    #region My options

    private IEnumerable<Dialled> PossibleDials(Player opponent, Territory territory)
    {
        var normal = Battle.MaxForces(Game, Player, false);
        var special = Battle.MaxForces(Game, Player, true);
        var strongest = normal * Battle.DetermineNormalForceStrength(Game, Faction) + special * Battle.DetermineSpecialForceStrength(Game, Faction, opponent.Faction);

        foreach (var spice in new[] { 0, Resources + (Ally == Faction.Brown ? Game.ResourcesYourAllyCanPay(Player) : 0) })
            for (var dial = 0f; dial <= strongest; dial += 0.5f)
            {
                DetermineDialShortageForBattle(dial, opponent.Faction, normal, special, spice, territory, out var full, out var half, out var specialFull, out var specialHalf);
                yield return new Dialled(full, half, specialFull, specialHalf);
            }
    }

    private IEnumerable<Cards> PossibleCards(Battle usual, Territory territory)
    {
        yield return new Cards(usual.Hero, usual.Weapon, usual.Defense, usual.Messiah);
        var messiah = Battle.MessiahMayBeUsedInBattle(Game, Player);
        var weaponPromise = RulingWeaponClairvoyanceForPlayerBattle;
        var defensePromise = RulingDefenseClairvoyanceForPlayerBattle;

        foreach (var hero in HeroesForBattle(Game, Player, false).ToList())
            foreach (var weapon in Battle.ValidWeapons(Game, Player, null, hero, territory, true)
                         .Where(w => w is not { IsMirrorWeapon: true } && (weaponPromise == null || IsAllowedWithClairvoyance(weaponPromise, w, true))).ToList())
                foreach (var defense in Battle.ValidDefenses(Game, Player, weapon, territory, true)
                             .Where(d => (d == null || d != weapon) && (defensePromise == null || IsAllowedWithClairvoyance(defensePromise, d, false))))
                    yield return new Cards(hero, weapon, defense, messiah);
    }

    #endregion

    #region Scores

    /// <summary>What these cards bring me on average, in spice, for each of the possible dials.</summary>
    private float[] ScoresOf(Cards cards, Dials dials, IReadOnlyList<Battle> theirPlans, Stakes stakes)
    {
        var scores = new float[dials.Options.Length];
        var playedCards = (cards.Weapon is { IsUseless: false } ? ValueOfPlayedCard : 0) + (cards.Defense is { IsUseless: false } ? ValueOfPlayedCard : 0);
        var losingBattle = -ValueOfForce * stakes.MyForces - playedCards;
        var myPlan = PlanWith(cards, default);

        foreach (var theirPlan in theirPlans)
        {
            var theirHero = theirPlan.Hero;
            if (HasLasgunShield(cards.Weapon, cards.Defense, theirPlan.Weapon, theirPlan.Defense))
            {
                var explosion = losingBattle - LossOf(cards.Hero) + (ValueOfForce * stakes.TheirForces + LossOf(theirHero)) / 2;
                for (var i = 0; i < scores.Length; i++) scores[i] += explosion - dials.Costs[i];
                continue;
            }

            // I'd call their leader a traitor and lose nothing.
            if (theirHero != null && !theirPlan.Messiah && Player.Traitors.Contains(theirHero))
            {
                for (var i = 0; i < scores.Length; i++) scores[i] += stakes.ValueOfWinning + theirHero.Value;
                continue;
            }

            var outcome = Battle.DetermineBattleOutcome(stakes.IAmAggressor ? myPlan : theirPlan, stakes.IAmAggressor ? theirPlan : myPlan, stakes.Territory, Game);
            var myHeroDies = stakes.IAmAggressor ? outcome.AggHeroKilled : outcome.DefHeroKilled;
            var theirHeroDies = stakes.IAmAggressor ? outcome.DefHeroKilled : outcome.AggHeroKilled;
            var lead = stakes.IAmAggressor ? outcome.AggTotal - outcome.DefTotal : outcome.DefTotal - outcome.AggTotal;
            var undialledForcesDecide = cards.Weapon is { IsRockMelter: true } || theirPlan.HasRockMelter;

            var heroes = (theirHeroDies ? LossOf(theirHero) / 2 : 0) - (myHeroDies ? LossOf(cards.Hero) : 0);
            var losing = heroes + losingBattle;
            var winning = heroes + stakes.ValueOfWinning + (theirHeroDies ? theirHero?.Value ?? 0 : 0) + (myHeroDies ? cards.Hero?.Value ?? 0 : 0);

            for (var i = 0; i < scores.Length; i++)
            {
                var myLead = lead + (undialledForcesDecide ? -dials.Options[i].Total : dials.Strengths[i]);
                var iWin = myLead > 0 || (myLead == 0 && stakes.IWinTies);
                scores[i] += (iWin ? winning - ValueOfForce * dials.Options[i].Total : losing) - dials.Costs[i];
            }
        }

        var chanceOfTraitor = ChanceOfBeingTraitor(cards, stakes.Opponent);
        for (var i = 0; i < scores.Length; i++)
            scores[i] = (1 - chanceOfTraitor) * scores[i] / theirPlans.Count + chanceOfTraitor * (losingBattle - LossOf(cards.Hero) - dials.Costs[i]);

        return scores;
    }

    private Faction WinsTies(BattleInitiated battle, Territory territory)
    {
        var aggressorHasAdvantage = Game.HasStrongholdAdvantage(battle.Aggressor, StrongholdAdvantage.WinTies, territory);
        var defenderHasAdvantage = Game.HasStrongholdAdvantage(battle.Defender, StrongholdAdvantage.WinTies, territory);
        return defenderHasAdvantage || (BattleInitiated.IsAggressorByJuice(Game, battle.Defender) && !aggressorHasAdvantage) ? battle.Defender : battle.Aggressor;
    }

    private static float LossOf(IHero? hero) => hero is null or TreacheryCard ? 0 : 1 + hero.Value;

    private float ValueOfWinning(Territory territory, Player opponent)
    {
        if (!territory.IsStronghold && !Game.IsSpecialStronghold(territory)) return 1;
        return 8 + (OneStrongholdShortOfWinning ? 8 : 0) + (Game.NumberOfVictoryPoints(opponent, true) >= Game.ThresholdForWin(opponent) - 1 ? 8 : 0);
    }

    /// <summary>How likely it is that the opponent can call my leader a traitor, going by what I know.</summary>
    private float ChanceOfBeingTraitor(Cards cards, Player opponent)
    {
        if (cards.Hero == null || cards.Messiah) return 0;

        var callers = Game.Players.Where(p => p == opponent || (p.Faction == Faction.Black && p.Faction == opponent.Ally)).ToArray();
        if (Player.ToldTraitors.Contains(cards.Hero) || callers.Any(p => p.RevealedTraitors.Contains(cards.Hero)) ||
            (cards.Hero is Leader leader && leader.Faction == opponent.Faction && Game.Applicable(Rule.CapturedLeadersAreTraitorsToOwnFaction))) return 1;
        if (Player.Traitors.Contains(cards.Hero) || Player.KnownNonTraitors.Contains(cards.Hero) ||
            AlliedPlayer is { } ally && (ally.Traitors.Contains(cards.Hero) || ally.KnownNonTraitors.Contains(cards.Hero))) return 0;

        return callers.Any(p => p.Faction == Faction.Black) ? 0.08f : 0.03f;
    }

    #endregion

    #region The opponent's options

    /// <summary>
    /// Plans the opponent may have, going by its leaders, forces, spice and number of cards, the cards I have seen, a Voice and Prescience.
    /// Its cards that I have not seen and the plan it may already have made don't count.
    /// </summary>
    protected virtual IReadOnlyList<Battle> LikelyPlans(Player opponent, Territory territory)
    {
        // The same battle always gives the same plans, so that asking twice doesn't change my mind.
        var random = new Random(HashCode.Combine(Game.CurrentTurn, territory.Id, (int)Faction, (int)opponent.Faction));

        var held = KnownCardsHeldByOtherPlayer(Game, Player, opponent);
        var numberOfUnknownCards = opponent.TreacheryCards.Count - held.Count;
        var discarded = Game.TreacheryDiscardPile?.Items.ToHashSet() ?? [];
        var unknownCards = CardsUnknownToPlayer(Game, Player).Where(c => !discarded.Contains(c)).ToArray();
        var heroes = HeroesForBattle(Game, opponent, true).Where(h => h is not TreacheryCard).OrderByDescending(h => h.Value).ToArray();
        var messiah = Battle.MessiahMayBeUsedInBattle(Game, opponent);
        var voice = Game.CurrentVoice is { Passed: false } v && (v.Initiator == Faction || v.Initiator == Ally) ? v : null;
        var seenPlan = Game.CurrentBattle?.PlanOf(opponent);
        bool Sees(PrescienceAspect aspect) => seenPlan != null && (MyPrescience?.Aspect == aspect || MyInfluencePrescience?.Aspect == aspect);

        TreacheryCard? Play(IEnumerable<TreacheryCard> hand, bool asWeapon, TreacheryCard? other)
        {
            var options = hand.Where(c => c != other && !c.IsMirrorWeapon && (asWeapon ? c.IsWeapon : c.IsDefense && !Game.DefenseIsForbidden(opponent, c))).ToArray();
            if (voice != null)
            {
                var voiced = options.Where(c => Voice.IsVoicedBy(Game, asWeapon, voice.Must, c.Type, voice.Type)).ToArray();
                if (voice.Must && voiced.Length > 0) return voiced[random.Next(voiced.Length)];
                if (!voice.Must) options = options.Except(voiced).ToArray();
            }

            return options.Length == 0 || random.NextDouble() < 0.15 ? null : options[random.Next(options.Length)];
        }

        // Spreading the ways to dial evenly over the plans makes a small number of them more representative.
        var order = Enumerable.Range(0, NumberOfLikelyPlans).ToArray();
        random.Shuffle(order);

        var result = new List<Battle>();
        for (var i = 0; i < NumberOfLikelyPlans; i++)
        {
            random.Shuffle(unknownCards);
            var hand = held.Concat(unknownCards.Take(numberOfUnknownCards)).ToArray();

            var hero = Sees(PrescienceAspect.Leader) ? seenPlan?.Hero
                : heroes.Length == 0 ? hand.FirstOrDefault(c => c.Type == TreacheryCardType.Mercenary)
                : i % 2 == 0 ? heroes[0] : heroes[random.Next(heroes.Length)];
            var weapon = Sees(PrescienceAspect.Weapon) ? seenPlan?.Weapon : hero == null ? null : Play(hand, true, null);
            var defense = Sees(PrescienceAspect.Defense) ? seenPlan?.Defense : hero == null ? null : Play(hand, false, weapon);
            if (weapon is { IsMirrorWeapon: true }) weapon = null;
            if (weapon is { IsLaser: true } && defense is { IsShield: true } && !Sees(PrescienceAspect.Defense)) defense = null;

            var dialled = Sees(PrescienceAspect.Dial) && seenPlan is { } seen
                ? new Dialled(seen.Forces, seen.ForcesAtHalfStrength, seen.SpecialForces, seen.SpecialForcesAtHalfStrength)
                : LikelyDial(opponent, territory, hero, random, (order[i] + random.NextSingle()) / NumberOfLikelyPlans);

            result.Add(new Battle(Game, opponent.Faction)
            {
                Hero = hero,
                Messiah = messiah && hero != null,
                Weapon = weapon,
                Defense = defense,
                Forces = dialled.Forces,
                ForcesAtHalfStrength = dialled.ForcesAtHalfStrength,
                SpecialForces = dialled.SpecialForces,
                SpecialForcesAtHalfStrength = dialled.SpecialForcesAtHalfStrength
            });
        }

        return result;
    }

    /// <summary>The opponent gives up (which still sends all its forces, unpaid), goes all in, dials just enough to beat me, or anything in between.</summary>
    private Dialled LikelyDial(Player opponent, Territory territory, IHero? hero, Random random, float choice)
    {
        var normal = Battle.MaxForces(Game, opponent, false);
        var special = Battle.MaxForces(Game, opponent, true);

        Dialled Dial(int forces, int specialForces, int spice)
        {
            Battle.DetermineForces(Game, opponent, forces, specialForces, spice, out var full, out var half, out var specialFull, out var specialHalf);
            return new Dialled(full, half, specialFull, specialHalf);
        }

        if (choice < 0.15f) return Dial(normal, special, 0);
        if (choice < 0.3f) return Dial(normal, special, opponent.Resources);
        if (choice < 0.4f) return Dial(0, 0, 0);
        if (choice < 0.7f) return Dial(random.Next(normal + 1), random.Next(special + 1), opponent.Resources);

        var myBest = MaxDial(Game, Player, territory, opponent) + HeroesForBattle(Game, Player, true).Select(h => h.Value).DefaultIfEmpty(0).Max();
        for (var total = 0; total <= normal + special; total++)
        {
            var dialled = Dial(Math.Max(0, total - special), Math.Min(total, special), opponent.Resources);
            var plan = new Battle(Game, opponent.Faction) { Forces = dialled.Forces, ForcesAtHalfStrength = dialled.ForcesAtHalfStrength, SpecialForces = dialled.SpecialForces, SpecialForcesAtHalfStrength = dialled.SpecialForcesAtHalfStrength };
            if (plan.Dial(Game, Faction) + (hero?.Value ?? 0) >= myBest) return dialled;
        }

        return Dial(normal, special, random.Next(2) * opponent.Resources);
    }

    #endregion
}
