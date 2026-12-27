namespace Treachery.Bots;

public partial class BasicBot
{
    #region Speaker and Great Houses

    protected virtual SpeakerNamed? DetermineSpeakerNamed()
    {
        var candidates = SpeakerNamed.ValidSpeakers(Game, Player).ToList();
        var best = candidates.HighestOrDefault(l => HouseValue(l, false));
        if (best == null) return null;

        if (Game.CurrentPhase == Phase.CrimsonSettingUp) return new SpeakerNamed(Game, Faction) { Speaker = best };

        var valueOfCurrentHouse = Game.ActiveSpeaker == null ? 0 : HouseValue(Game.ActiveSpeaker, Game.UsedHouses.Contains(Game.ActiveSpeaker));
        return LastTurn || HouseValue(best, false) <= valueOfCurrentHouse ? null : new SpeakerNamed(Game, Faction) { Speaker = best };
    }

    /// <summary>Roughly how much spice a Great House will be worth in the next turns.</summary>
    protected virtual int HouseValue(Leader leader, bool effectIsUsed)
    {
        var turns = Math.Clamp(Game.MaximumTurns - Game.CurrentTurn, 0, 3);
        return leader.Id switch
        {
            LeaderManager.HagalId => 2 * turns + (effectIsUsed ? 0 : 5),
            LeaderManager.ThorvaldId => turns + (effectIsUsed ? 0 : Math.Min(8, Player.ForcesInReserve)),
            LeaderManager.MolayId => 2 * turns + (effectIsUsed ? 0 : 3),
            LeaderManager.ColusId => 1 + (effectIsUsed ? 0 : 4),
            LeaderManager.VoxId => 1 + (effectIsUsed ? 0 : 3),
            _ => 0
        };
    }

    protected virtual HousePlayed? DetermineHousePlayed()
    {
        if (Game.MayUseHouse(LeaderManager.HagalId)) return new HousePlayed(Game, Faction);

        if (Game.MayUseHouse(LeaderManager.ThorvaldId))
            return SavingsOnShipment(LandsraadShipmentPerk.CallToArms) >= (LastTurn ? 1 : 5) ? new HousePlayed(Game, Faction) : null;

        if (Game.MayUseHouse(LeaderManager.ColusId))
        {
            if (!IAmWinning && Game.CurrentTurn < 3 || !Game.Map.Strongholds.Any(l => Player.Occupies(l))) return null;

            var target = HousePlayed.ValidTargets(Game, Player).Select(f => Game.GetPlayer(f)!)
                .Where(p => !Game.HasActedOrPassed.Contains(p.Faction))
                .HighestOrDefault(p => p.Resources + p.ForcesInReserve + 2 * p.SpecialForcesInReserve);

            return target == null ? null : new HousePlayed(Game, Faction) { Target = target.Faction };
        }

        return null;
    }

    protected virtual EmergencySession? DetermineEmergencySession() =>
        Game.CurrentMainPhase <= MainPhase.Charity && Game.CurrentTurn >= 2 && Game.InfluenceUsesThisTurn == 0 && Game.InfluenceHeld.Count >= 4
            ? new EmergencySession(Game, Faction)
            : null;

    #endregion Speaker and Great Houses

    #region Fief Ruler

    protected virtual FiefRulerNominated DetermineFiefRulerNominated()
    {
        // The other factions will mostly vote for the weakest nominee, so allies are nominated next to the strongest opponent.
        var pairs = FiefRulerNominated.ValidPairs(Game).ToList();
        var pair = pairs.HighestOrDefault(p => ValueOfNominees(Game.GetPlayer(p.Item1)!, Game.GetPlayer(p.Item2)!));
        return new FiefRulerNominated(Game, Faction) { First = pair.Item1, Second = pair.Item2 };
    }

    private int ValueOfNominees(Player a, Player b)
    {
        if (Game.IsOnSideOf(Player, a.Faction)) return 1000 + PlayerStanding(b);
        if (Game.IsOnSideOf(Player, b.Faction)) return 1000 + PlayerStanding(a);
        return 500 - PlayerStanding(a) - PlayerStanding(b);
    }

    /// <summary>Myself, someone on my side or else the least threatening nominee.</summary>
    private Faction FavouriteNominee =>
        Game.FiefRulerNominees.LowestOrDefault(f => f == Faction ? -2000 : Game.IsOnSideOf(Player, f) ? -1000 : PlayerStanding(Game.GetPlayer(f)!));

    protected virtual FiefRulerVoted DetermineFiefRulerVoted() => new(Game, Faction) { Nominee = FavouriteNominee };

    protected virtual FiefRulerDecided DetermineFiefRulerDecided()
    {
        var favourite = FavouriteNominee;
        var overrule = Game.FiefRulerElect != Faction.None && Game.MayUseHouse(LeaderManager.VoxId) &&
                       (Game.IsOnSideOf(Player, favourite) || PlayerStanding(Game.GetPlayer(Game.FiefRulerElect)!) > 1.4f * PlayerStanding(Game.GetPlayer(favourite)!));

        return new FiefRulerDecided(Game, Faction) { Nominee = Game.FiefRulerElect == Faction.None || overrule ? favourite : Game.FiefRulerElect };
    }

    protected virtual FiefRulerPlaced DetermineFiefRulerPlaced()
    {
        var stronghold = Game.Map.FiefRulerStronghold!;
        var maximum = FiefRulerPlaced.MaximumForces(Game, Player);
        var enemyForces = Opponents.Sum(p => p.AnyForcesIn(stronghold));

        if (maximum <= 0 || (enemyForces > 0 && enemyForces >= Player.AnyForcesIn(stronghold) + maximum + (Player.TreacheryCards.Any(c => c.IsWeapon) ? 1 : 0)))
            return new FiefRulerPlaced(Game, Faction) { Passed = true };

        var forces = Math.Min(maximum, Player.ForcesInReserve);
        return new FiefRulerPlaced(Game, Faction) { ForceAmount = forces, SpecialForceAmount = Math.Min(maximum - forces, FiefRulerPlaced.MaximumSpecialForces(Player)) };
    }

    #endregion Fief Ruler

    #region Influence as Landsraad

    protected virtual InfluencePlayed? DetermineInfluencePlayed()
    {
        foreach (var influence in InfluencePlayed.ValidInfluences(Game, Player))
        {
            var result = influence == Faction ? DetermineInfluenceAsRival() : DetermineInfluenceAsLandsraad(influence);
            if (result?.Validate() == null && result != null) return result;
        }

        return null;
    }

    private InfluencePlayed UseInfluence(Faction influence) => new(Game, Faction) { Influence = influence };

    protected virtual InfluencePlayed? DetermineInfluenceAsLandsraad(Faction influence)
    {
        // The last card of the turn is kept for a battle in which it will help.
        if (Game.InfluenceUsesLeft == 1 && Game.CurrentMainPhase is > MainPhase.Charity and < MainPhase.Battle && influence is not (Faction.Red or Faction.Black) &&
            Game.InfluenceHeld.Contains(Faction.Blue) && ExpectsBattleWithWeapon) return null;

        switch (influence)
        {
            case Faction.Brown:
                return UseInfluence(influence);

            case Faction.Green:
                return Player.HasRoomForCards && Player.MayBuyCards && Resources >= 6 ? UseInfluence(influence) : null;

            case Faction.Red:
                return Game.RefundForLastPurchase(Player) >= 2 ? UseInfluence(influence) : null;

            case Faction.Grey:
                return CardQuality(Game.CardJustWon!, Player) <= 1 ? UseInfluence(influence) : null;

            case Faction.Black:
                return UseInfluence(influence);

            case Faction.Purple:
                var livingLeaders = Player.Leaders.Count(l => Game.IsAlive(l));
                var hero = Game.KilledHeroes(Player).HighestOrDefault(h => h.Value);
                if (hero != null && (livingLeaders <= 3 || hero.Value >= 4)) return new InfluencePlayed(Game, Faction) { Influence = influence, Hero = hero };
                var forces = InfluencePlayed.MaximumForcesToRevive(Player);
                return forces == InfluencePlayed.MaximumForcesRevived ? new InfluencePlayed(Game, Faction) { Influence = influence, ForceAmount = forces } : null;

            case Faction.Orange:
                return SavingsOnShipment(LandsraadShipmentPerk.HalfPrice) >= 3 ? UseInfluence(influence) : null;

            case Faction.White:
                return SavingsOnShipment(LandsraadShipmentPerk.ThreeForPriceOfOne) >= 2 ? UseInfluence(influence) : null;

            case Faction.Yellow:
                return Game.ShipmentAndMoveSequence?.CurrentPlayer == Player && Game.CurrentPhase == Phase.NonOrangeMove && !Game.HasOrnithopters(Player) &&
                       Player.ForcesOnPlanet.Any(b => !b.Key.IsStronghold && !Equals(b.Key, Game.Map.PolarSink) && ResourcesIn(b.Key) == 0 && b.Value.TotalAmountOfForces >= 3)
                    ? UseInfluence(influence) : null;

            case Faction.Pink:
                var toll = InfluencePlayed.ValidTollLocations(Game, Player).LowestOrDefault(l => Player.AnyForcesIn(l));
                return toll != null && OpponentsToShipAndMove.Count >= 2 && Game.CurrentPhase == Phase.BeginningOfShipAndMove ? new InfluencePlayed(Game, Faction) { Influence = influence, To = toll } : null;

            case Faction.Blue:
                return DetermineForbiddenDefense();
        }

        return null;
    }

    private bool ExpectsBattleWithWeapon => Player.TreacheryCards.Any(c => c.IsProjectileWeapon || c.IsPoisonWeapon) && Player.ForcesOnPlanet.Any(b => OccupiedByOpponent(b.Key.Territory));

    protected virtual InfluencePlayed? DetermineForbiddenDefense()
    {
        var battle = Game.CurrentBattle!;
        var opponent = Require(battle.OpponentOf(Player));
        var weapons = Weapons(Game, Player, null, null, battle.Territory).Where(w => w.IsProjectileWeapon != w.IsPoisonWeapon && w.Type is not (TreacheryCardType.PoisonTooth or TreacheryCardType.ArtilleryStrike)).ToArray();
        if (weapons.Length == 0 || opponent.TreacheryCards.Count == 0) return null;

        var known = KnownOpponentDefenses(Game, Player, opponent);
        var weapon = weapons.FirstOrDefault(w => known.Any(d => w.IsPoisonWeapon ? d.IsPoisonDefense : d.IsProjectileDefense)) ?? weapons[0];

        VoicePlan = new VoicePlan
        {
            Battle = battle,
            Voice = new Voice(Game, Faction) { Must = false, Type = weapon.IsPoisonWeapon ? TreacheryCardType.Antidote : TreacheryCardType.Shield },
            WeaponToUse = weapon,
            OpponentHeroWillCertainlyBeZero = true
        };

        return new InfluencePlayed(Game, Faction) { Influence = Faction.Blue, ForbidPoisonDefense = weapon.IsPoisonWeapon };
    }

    /// <summary>What the shipment I'm about to make would cost less.</summary>
    protected virtual int SavingsOnShipment(LandsraadShipmentPerk perk)
    {
        if (!IsMyTurnToShip) return 0;

        var shipment = DetermineShipment();
        if (!UsesReserves(shipment)) return 0;

        var amount = shipment.ForceAmount + shipment.SpecialForceAmount;
        var cost = Shipment.DetermineCost(Game, Player, amount, 0, shipment.To!, false, false, false, false, false);
        return perk switch
        {
            LandsraadShipmentPerk.HalfPrice => cost / 2,
            LandsraadShipmentPerk.CallToArms => amount <= Game.CallToArmsMaximum ? cost : 0,
            LandsraadShipmentPerk.ThreeForPriceOfOne => amount <= 3 ? cost - Shipment.DetermineCost(Game, Player, 1, 0, shipment.To!, false, false, false, false, false) : 0,
            _ => 0
        };
    }

    private bool IsMyTurnToShip => Faction == Faction.Orange
        ? Game.CurrentPhase == Phase.OrangeShip
        : Game.CurrentPhase == Phase.NonOrangeShip && Game.ShipmentAndMoveSequence?.CurrentPlayer == Player;

    private static bool UsesReserves(Shipment shipment) =>
        shipment is { Passed: false, To: not null, KarmaCard: null, NoFieldValue: < 0, CunningNoFieldValue: < 0, ShipmentType: ShipmentType.ShipmentNormal } && shipment.ForceAmount + shipment.SpecialForceAmount > 0;

    /// <summary>Ships as many forces as an Influence or Great House card gives for the same price.</summary>
    protected virtual Shipment UseShipmentPerk(Shipment shipment)
    {
        var amount = Game.ShipmentPerkOf(Player) switch
        {
            LandsraadShipmentPerk.CallToArms => Game.CallToArmsMaximum,
            LandsraadShipmentPerk.ThreeForPriceOfOne => 3,
            _ => 0
        };

        if (amount == 0) return shipment;

        Location? to;
        if (UsesReserves(shipment))
        {
            if (shipment.ForceAmount + shipment.SpecialForceAmount >= amount) return shipment;
            to = shipment.To;
        }
        else
        {
            if (!shipment.Passed) return shipment;
            to = Shipment.ValidShipmentLocations(Game, Player, false, false)
                .Where(l => l.IsStronghold && !InStorm(l) && AllyDoesntBlock(l.Territory) && (Player.Occupies(l) || Vacant(l.Territory)))
                .LowestOrDefault(l => Player.AnyForcesIn(l.Territory));
        }

        if (to == null) return shipment;

        var special = UsesReserves(shipment) ? shipment.SpecialForceAmount : 0;
        var improved = new Shipment(Game, Faction)
        {
            ShipmentType = ShipmentType.ShipmentNormal,
            To = to,
            SpecialForceAmount = special,
            ForceAmount = Math.Min(amount - special, Player.ForcesInReserve),
            NoFieldValue = -1,
            CunningNoFieldValue = -1
        };
        UseAllyResources(improved);

        return improved.Validate() == null ? improved : shipment;
    }

    #endregion Influence as Landsraad

    #region Influence as rival

    protected virtual InfluencePlayed? DetermineInfluenceAsRival()
    {
        // Not using the card gives spice to the Landsraad, so a small advantage is enough, except when they are on my side.
        var onlyIfUseful = Game.IsOnSideOf(Player, Faction.Crimson);

        switch (Faction)
        {
            case Faction.Green:
                var opponent = Require(Game.CurrentBattle!.OpponentOf(Player));
                if (Game.CurrentBattle.PlanOf(Player) != null || opponent.TreacheryCards.Count == 0) return null;
                var aspects = InfluencePlayed.ValidAspects(Game).ToArray();
                var aspect = new[] { PrescienceAspect.Weapon, PrescienceAspect.Defense, PrescienceAspect.Leader, PrescienceAspect.Dial }.First(a => aspects.Contains(a));
                return new InfluencePlayed(Game, Faction) { Influence = Faction, Aspect = aspect };

            case Faction.Blue:
                return new InfluencePlayed(Game, Faction) { Influence = Faction, ForceAmount = InfluencePlayed.MaximumForcesToPlace(Player, InfluencePlayed.MaximumForcesOfBlue) };

            case Faction.Brown:
                var worst = Player.TreacheryCards.LowestOrDefault(c => CardQuality(c, Player));
                return worst != null && CardQuality(worst, Player) <= 1 ? new InfluencePlayed(Game, Faction) { Influence = Faction, Card = worst } : null;

            case Faction.Orange:
                return DetermineExtraShipment();

            case Faction.Yellow:
                return IsMyTurnToShip && Player.ForcesInReserve + Player.SpecialForcesInReserve >= 3 ? UseInfluence(Faction) : null;

            case Faction.Grey:
                var current = Game.Map.HiddenMobileStronghold.AttachedToLocation;
                var richest = InfluencePlayed.ValidHmsLocations(Game).HighestOrDefault(l => ResourcesIn(l));
                return richest != null && current != null && ResourcesIn(richest) > ResourcesIn(current) && !InStorm(richest) ? new InfluencePlayed(Game, Faction) { Influence = Faction, To = richest } : null;

            case Faction.Cyan:
                return TerrorPlanted.ValidTerrorTypes(Game, false).Any(t => !Game.TerrorOnPlanet.ContainsKey(t)) && TerrorPlanted.ValidStrongholds(Game, Player).Any() ? UseInfluence(Faction) : null;

            case Faction.White:
                return Game.CurrentMainPhase == MainPhase.Battle && Game.Players.Any(p => p.TreacheryCards.Any(c => c.Rules.Contains(Rule.WhiteTreacheryCards))) ? UseInfluence(Faction) : null;

            case Faction.Purple:
                if (Game.CurrentPhase == Phase.Facedancing) return DetermineFaceDanced().Passed ? null : UseInfluence(Faction);
                return !onlyIfUseful && Game.CurrentPhase == Phase.BattlePhase ? UseInfluence(Faction) : null;

            case Faction.Pink:
                return Game.CurrentMainPhase == MainPhase.ShipmentAndMove ? UseInfluence(Faction) : null;

            default:
                return UseInfluence(Faction);
        }
    }

    /// <summary>The extra shipment of the Guild: to a threatened or vacant stronghold, or else to spice.</summary>
    protected virtual InfluencePlayed? DetermineExtraShipment()
    {
        if (Game.CurrentPhase != Phase.OrangeMove && !Game.HasActedOrPassed.Contains(Faction)) return null;

        var forces = InfluencePlayed.MaximumForcesToPlace(Player, InfluencePlayed.MaximumForcesOfOrange);
        var locations = InfluencePlayed.ValidShipmentLocations(Game, Player)
            .Where(l => !InStorm(l) && InfluencePlayed.CostOfShipment(forces, l) + Game.TollFor(Player, l) <= Resources).ToArray();
        var strongholds = locations.Where(l => l.IsStronghold).ToArray();

        var to = strongholds.FirstOrDefault(l => Player.Occupies(l) && OccupiedByOpponent(l.Territory)) ??
                 strongholds.FirstOrDefault(l => Vacant(l.Territory)) ??
                 locations.Where(l => ResourcesIn(l) >= 4 && NotOccupied(l.Territory) && !StormWillProbablyHit(l)).HighestOrDefault(l => ResourcesIn(l)) ??
                 strongholds.Where(l => Player.Occupies(l)).LowestOrDefault(l => Player.AnyForcesIn(l));

        return to == null ? null : new InfluencePlayed(Game, Faction) { Influence = Faction, To = to, ForceAmount = forces };
    }

    protected virtual InfluenceCancelled DetermineInfluenceCancelled()
    {
        var pending = Game.PendingInfluence!;
        var harmsMe = pending.Influence is Faction.Green or Faction.Red && Game.CurrentBattle?.IsAggressorOrDefender(Player) == true;
        var isValuable = pending.Influence is Faction.Orange or Faction.Black or Faction.Yellow;
        var cancel = !Game.IsOnSideOf(Player, pending.Initiator) && (harmsMe || (isValuable && Game.CurrentTurn >= 3) || AlmostLastTurn);
        return new InfluenceCancelled(Game, Faction) { Passed = !cancel };
    }

    #endregion Influence as rival
}
