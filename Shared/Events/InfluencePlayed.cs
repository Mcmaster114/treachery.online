/*
 * Copyright (C) 2020-2025 Ronald Ossendrijver (admin@treachery.online)
 * This program is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of the License, or (at your option) any later version. This
 * program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public License for more details. You should have
 * received a copy of the GNU General Public License along with this program. If not, see <http://www.gnu.org/licenses/>.
 */


namespace Treachery.Shared;

/// <summary>
/// Use of an Influence card. The Landsraad (or their ally) use its Landsraad effect and pass it to the matching rival, who may then use their own effect.
/// The Moritani card is the exception: its Landsraad effect is part of <see cref="LoserConcluded"/>.
/// </summary>
public class InfluencePlayed : GameEvent, ILocationEvent
{
    public const int MaximumForcesOfOrange = 3;
    public const int MaximumForcesOfBlue = 2;
    public const int MaximumForcesRevived = 2;

    #region Construction

    public InfluencePlayed(Game game, Faction initiator) : base(game, initiator)
    {
    }

    public InfluencePlayed()
    {
    }

    #endregion Construction

    #region Properties

    /// <summary>The faction this Influence card belongs to.</summary>
    public Faction Influence { get; set; }

    private readonly int _toId = -1;

    /// <summary>Ecaz (Landsraad): stronghold with a toll. Guild: destination of the shipment. Ixians: destination of their stronghold.</summary>
    [JsonIgnore]
    public Location? To
    {
        get => Game.Map.LocationLookup.Find(_toId);
        init => _toId = Game.Map.LocationLookup.GetId(value);
    }

    /// <summary>Bene Gesserit and Guild: forces placed. Tleilaxu (Landsraad): forces revived.</summary>
    public int ForceAmount { get; set; }

    /// <summary>Bene Gesserit (Landsraad): forbid poison defenses, otherwise projectile defenses.</summary>
    public bool ForbidPoisonDefense { get; set; }

    /// <summary>Atreides: the part of the opponent's battle plan to see.</summary>
    public PrescienceAspect Aspect { get; set; }

    private readonly int _cardId = -1;

    /// <summary>CHOAM: the card to discard.</summary>
    [JsonIgnore]
    public TreacheryCard? Card
    {
        get => TreacheryCardManager.Get(_cardId);
        init => _cardId = TreacheryCardManager.GetId(value);
    }

    private readonly int _heroId = -1;

    /// <summary>Tleilaxu (Landsraad): the leader to revive.</summary>
    [JsonIgnore]
    public IHero? Hero
    {
        get => LeaderManager.HeroLookup.Find(_heroId);
        init => _heroId = LeaderManager.HeroLookup.GetId(value);
    }

    [JsonIgnore]
    public bool IsUsedByRival => Initiator == Influence;

    [JsonIgnore]
    public int ForcesAddedToLocation => Influence == Faction.Orange ? ForceAmount : 0;

    [JsonIgnore]
    public int SpecialForcesAddedToLocation => 0;

    [JsonIgnore]
    public int TotalAmountOfForcesAddedToLocation => ForcesAddedToLocation;

    #endregion Properties

    #region Validation

    public override Message? Validate()
    {
        if (!ValidInfluences(Game, Player).Contains(Influence)) return Message.Express("You can't use this Influence card now");

        return IsUsedByRival ? ValidateRivalEffect() : ValidateLandsraadEffect();
    }

    private Message? ValidateLandsraadEffect()
    {
        switch (Influence)
        {
            case Faction.Pink when !ValidTollLocations(Game, Player).Contains(To):
                return Message.Express("Choose a stronghold where only you have forces");

            case Faction.Purple when Hero != null:
                return Game.KilledHeroes(Player).Contains(Hero) ? null : Message.Express("Invalid leader");

            case Faction.Purple when ForceAmount < 1 || ForceAmount > MaximumForcesToRevive(Player):
                return Message.Express("Choose a leader or up to ", MaximumForcesRevived, " forces to revive");
        }

        return null;
    }

    private Message? ValidateRivalEffect()
    {
        switch (Influence)
        {
            case Faction.Green when !ValidAspects(Game).Contains(Aspect):
                return Message.Express("Choose a part of the battle plan you don't already see");

            case Faction.Blue when ForceAmount < 1 || ForceAmount > MaximumForcesToPlace(Player, MaximumForcesOfBlue):
                return Message.Express("Invalid number of forces");

            case Faction.Brown when Card == null || !Player.Has(Card):
                return Message.Express("Choose a card to discard");

            case Faction.Orange:
                if (ForceAmount < 1 || ForceAmount > MaximumForcesToPlace(Player, MaximumForcesOfOrange)) return Message.Express("Invalid number of forces");
                if (To == null || !ValidShipmentLocations(Game, Player).Contains(To)) return Message.Express("You can't ship there");
                if (CostOfShipment(ForceAmount, To) + Game.TollFor(Player, To) > Player.Resources) return Message.Express("You can't pay that much");
                break;

            case Faction.Grey when !ValidHmsLocations(Game).Contains(To):
                return Message.Express("Invalid location");
        }

        return null;
    }

    public static bool IsApplicable(Game g, Player p) => ValidInfluences(g, p).Any();

    /// <summary>The Influence cards this player can use right now, either as (or as if they were) the Landsraad, or as the matching rival.</summary>
    public static IEnumerable<Faction> ValidInfluences(Game g, Player p)
    {
        if (!g.LandsraadIsPlaying || g.CurrentPhase is Phase.InfluenceResponse or Phase.Bureaucracy or Phase.Discarding or Phase.DiscardingTraitor or Phase.PerformingKarmaHandSwap) return [];

        var result = new List<Faction>();
        if (p.Is(Faction.Crimson) || p.Ally == Faction.Crimson)
            result.AddRange(g.InfluenceHeld.Where(f => g.MayUseInfluenceOfLandsraad(p, f) && MayUseLandsraadEffect(g, p, f)));

        if (g.MayUseInfluenceOfRival(p, p.Faction) && MayUseRivalEffect(g, p)) result.Add(p.Faction);

        return result;
    }

    private static bool MayUseLandsraadEffect(Game g, Player p, Faction influence) => influence switch
    {
        Faction.Green => MayPeekAtNextCard(g, p),
        Faction.Blue => IsPreparingForBattle(g, p) && g.FactionWithForbiddenDefense == Faction.None,
        Faction.Brown => g is { CurrentPhase: Phase.ClaimingCharity, CharityIsCancelled: false },
        Faction.Pink => IsMidShipmentAndMove(g) && g.TollTerritory == null && ValidTollLocations(g, p).Any(),
        Faction.Red => g.CurrentMainPhase == MainPhase.Bidding && g.RefundForLastPurchase(p) > 0,
        Faction.Yellow => IsMidShipmentAndMove(g) && !g.HasActedOrPassed.Contains(p.Faction) && g.InfluenceExtraMover == Faction.None && PlacementEvent.ValidMovementSources(g, p).Any(),
        Faction.Orange => MayGetShipmentPerk(g, p) && !Shipment.MayShipWithDiscount(g, p),
        Faction.White => MayGetShipmentPerk(g, p),
        Faction.Black => g.CurrentPhase == Phase.Resurrection && !p.Is(Faction.Purple) && g.TraitorDeck is { IsEmpty: false },
        Faction.Grey => g.CurrentMainPhase == MainPhase.Bidding && g.CurrentPhase != Phase.ReplacingCardJustWon && g.LastCardPurchase?.Buyer == p.Faction && g.CardJustWon != null && p.Has(g.CardJustWon),
        Faction.Purple => g.CurrentPhase == Phase.Resurrection && !g.PreventedFromReviving(p.Faction) && (g.KilledHeroes(p).Any() || MaximumForcesToRevive(p) > 0),
        _ => false
    };

    private static bool MayUseRivalEffect(Game g, Player p) => p.Faction switch
    {
        Faction.Green => IsPreparingForBattle(g, p, false) && ValidAspects(g).Any(),
        Faction.Blue => g.CurrentMainPhase == MainPhase.Collection && p.ForcesInReserve > 0,
        Faction.Brown => g.CurrentMainPhase == MainPhase.Collection && p.TreacheryCards.Count > 0,
        Faction.Pink => g.CurrentMainPhase <= MainPhase.ShipmentAndMove && !g.PinkInfluenceIsActive && g.AmbassadorsOnPlanet.Count > 0,
        Faction.Red => IsPreparingForBattle(g, p) && !g.RedInfluenceIsActive && g.Applicable(Rule.RedSpecialForces) && p.ForcesIn(g.CurrentBattle!.Territory) > 0,
        Faction.Yellow => !g.YellowInfluenceIsActive && g.MayStillShip(p) && p.ForcesInReserve + p.SpecialForcesInReserve > 0,
        Faction.Orange => g.CurrentPhase is Phase.OrangeShip or Phase.OrangeMove or Phase.NonOrangeShip or Phase.NonOrangeMove &&
                          !g.PreventedFromShipping(p.Faction) && p.ForcesInReserve > 0 && p.Resources > 0,
        Faction.Black => g is { CurrentPhase: Phase.BattleReport, BattleWinner: Faction.Black } && p.HasRoomForCards,
        Faction.Grey => IsMidShipmentAndMove(g) && p.AnyForcesIn(g.Map.HiddenMobileStronghold) > 0 && ValidHmsLocations(g).Any(),
        Faction.Cyan => g is { CurrentPhase: Phase.Contemplate, CyanHasPerformedTerror: true } && !g.Prevented(FactionAdvantage.CyanPlantingTerror),
        Faction.White => !g.WhiteInfluenceIsActive && g.CurrentMainPhase < MainPhase.Contemplate,
        Faction.Purple => !g.PurpleInfluenceIsActive && g.CurrentMainPhase <= MainPhase.Battle && p.FaceDancers.Any(f => !p.RevealedFaceDancers.Contains(f)),
        _ => false
    };

    private static bool MayPeekAtNextCard(Game g, Player p) =>
        !g.HasBiddingPrescience(p) && g.InfluencePeeker == Faction.None &&
        (g.CurrentPhase is Phase.BeginningOfBidding or Phase.WaitingForNextBiddingRound ||
         (g is { CurrentPhase: Phase.Bidding, CurrentBid: null, Bids.Count: 0, CurrentAuctionType: AuctionType.Normal }));

    private static bool IsPreparingForBattle(Game g, Player p, bool ownPlanMustBeOpen = true) =>
        g is { CurrentPhase: Phase.BattlePhase, CurrentBattle: not null } && g.CurrentBattle.IsAggressorOrDefender(p) &&
        (g.AggressorPlan == null || g.DefenderPlan == null) &&
        (!ownPlanMustBeOpen || (p.Faction == g.CurrentBattle.Aggressor ? g.AggressorPlan : g.DefenderPlan) == null);

    private static bool IsMidShipmentAndMove(Game g) =>
        g.CurrentPhase is Phase.BeginningOfShipAndMove or Phase.OrangeShip or Phase.OrangeMove or Phase.NonOrangeShip or Phase.NonOrangeMove;

    private static bool MayGetShipmentPerk(Game g, Player p) =>
        g.MayStillShip(p) && g.InfluenceShipmentPerk == LandsraadShipmentPerk.None && !g.PreventedFromShipping(p.Faction) && p.ForcesInReserve + p.SpecialForcesInReserve > 0;

    public static IEnumerable<Location> ValidTollLocations(Game g, Player p) =>
        g.Map.Strongholds.Where(l => p.Occupies(l) && !g.Players.Any(other => other != p && other.AnyForcesIn(l.Territory) > 0));

    public static int MaximumForcesToRevive(Player p) => Math.Min(MaximumForcesRevived, p.ForcesKilled);

    public static int MaximumForcesToPlace(Player p, int maximum) => Math.Min(maximum, p.ForcesInReserve);

    public static IEnumerable<PrescienceAspect> ValidAspects(Game g) =>
        new[] { PrescienceAspect.Leader, PrescienceAspect.Weapon, PrescienceAspect.Defense, PrescienceAspect.Dial }.Where(a =>
            a != g.CurrentPrescience?.Aspect && a != g.CurrentNexusPrescience?.GreenPrescienceAspect && a != g.CurrentInfluencePrescience?.Aspect);

    public static IEnumerable<Location> ValidShipmentLocations(Game g, Player p) =>
        Shipment.ValidShipmentLocations(g, p, false, false).Where(l => !l.IsHomeworld && (!p.HasAlly || l.Id == g.Map.PolarSink.Id || p.AlliedPlayer.AnyForcesIn(l.Territory) == 0));

    public static int CostOfShipment(int forces, Location to) => (int)Math.Ceiling(0.5 * forces * (to.Territory.HasReducedShippingCost ? 1 : 2));

    public static IEnumerable<Location> ValidHmsLocations(Game g) => KarmaHmsMovement.ValidLocations(g);

    #endregion Validation

    #region Execution

    protected override void ExecuteConcreteEvent()
    {
        Log();
        Game.Stone(Milestone.InfluencePlayed);

        if (IsUsedByRival)
        {
            if (Game.LandsraadMayCancelInfluence)
                Game.AskLandsraadAboutInfluence(this);
            else
                ResolveUseByRival();
        }
        else if (Game.UseInfluenceOfLandsraad(Player, Influence))
        {
            ResolveUseByLandsraad();
        }
    }

    private void ResolveUseByLandsraad()
    {
        switch (Influence)
        {
            case Faction.Brown:
                Player.Resources += 2;
                Log(Initiator, " collect ", Payment.Of(2));
                break;

            case Faction.Red:
                Game.RefundLastPurchase(Player);
                break;

            case Faction.Black:
                Player.Traitors.Add(Game.TraitorDeck!.Draw());
                Game.PhaseBeforeDiscardingTraitor = Game.CurrentPhase;
                Game.FactionThatMustDiscardTraitor = Initiator;
                Game.NumberOfTraitorsToDiscard = 1;
                Game.Enter(Phase.DiscardingTraitor);
                break;

            case Faction.Grey:
                Game.Discard(Player, Game.CardJustWon);
                DrawCard();
                break;

            case Faction.Purple:
                if (Hero != null)
                {
                    Log(Initiator, " revive ", Game.IsFaceDownDead(Hero) ? "a face down leader" : Hero, " for free");
                    Game.Revive(Player, Hero);
                }
                else
                {
                    Log(Initiator, " revive ", ForceAmount, Player.Force, " for free");
                    Player.ReviveForces(ForceAmount);
                }
                break;

            default:
                Game.ActivateLandsraadEffect(this);
                break;
        }
    }

    internal void ResolveUseByRival()
    {
        Game.UseInfluenceOfRival(Influence);

        switch (Influence)
        {
            case Faction.Blue:
                Player.ShipForcesOrAdvisors(Game.Map.PolarSink, ForceAmount);
                break;

            case Faction.Brown:
                Game.Discard(Player, Card);
                DrawCard();
                break;

            case Faction.Orange:
                ShipForcesOfOrange();
                break;

            case Faction.Black:
                DrawCard();
                break;

            case Faction.Grey:
                Game.Map.HiddenMobileStronghold.PointAt(Game, To!);
                Game.Stone(Milestone.HmsMovement);
                break;

            case Faction.Cyan:
                Game.CyanHasPerformedTerror = false;
                break;

            default:
                Game.ActivateRivalEffect(this);
                break;
        }
    }

    private void ShipForcesOfOrange()
    {
        var cost = CostOfShipment(ForceAmount, To!);
        Game.PayToll(Player, To);
        Player.Resources -= cost;
        Player.ShipForces(To!, ForceAmount);
        Log(Initiator, " pay ", Payment.Of(cost));
        Game.Stone(Milestone.Shipment);
        Game.LastShipmentOrMovement = this;

        if (Game.CheckIntrusion(this))
        {
            Game.PhaseBeforeCaravanCausedIntrusion = Game.CurrentPhase;
            Game.Enter(Game.LastBlueIntrusion != null, Phase.BlueIntrudedByCaravan, Game.LastTerrorTrigger != null, Phase.TerrorTriggeredByCaravan, Phase.AmbassadorTriggeredByCaravan);
        }

        Game.FlipBlueAdvisorsWhenAlone();
        Game.DetermineOccupation(To!);
    }

    private void DrawCard()
    {
        var card = Game.DrawTreacheryCard();
        if (card == null) return;

        Player.TreacheryCards.Add(card);
        Log(Initiator, " draw a treachery card");
        LogTo(Initiator, "You draw: ", card);
    }

    public override Message GetMessage() => IsUsedByRival ? RivalMessage : LandsraadMessage;

    private Message LandsraadMessage => Influence switch
    {
        Faction.Green => Use("to look at the next card on auction"),
        Faction.Blue => Use("to forbid ", ForbidPoisonDefense ? "poison" : "projectile", " defenses in this battle"),
        Faction.Brown => Use("to collect extra charity"),
        Faction.Pink => Use("to ask a toll of ", Payment.Of(Game.EntranceToll), " for entering ", To),
        Faction.Red => Use("to pay less for their card"),
        Faction.Yellow => Use("to move 1 territory further"),
        Faction.Orange => Use("to ship at half price"),
        Faction.White => Use("to ship up to 3 forces for the price of 1"),
        Faction.Black => Use("to draw a new traitor"),
        Faction.Grey => Use("to replace the card they bought"),
        Faction.Purple => Use("to revive for free"),
        _ => Use()
    };

    private Message RivalMessage => Influence switch
    {
        Faction.Green => Use("to see the ", Aspect, " in the battle plan of their opponent"),
        Faction.Blue => Use("to place ", ForceAmount, FactionForce.Blue, " in ", Game.Map.PolarSink),
        Faction.Brown => Use("to replace a treachery card"),
        Faction.Pink => Use("to keep their next ambassador on the board"),
        Faction.Red => Use("to let 3 ", FactionForce.Red, " fight as ", FactionSpecialForce.Red),
        Faction.Yellow => Use("to bring forces to any territory near ", Game.Map.PolarSink),
        Faction.Orange => Use("to ship ", ForceAmount, FactionForce.Orange, " to ", To),
        Faction.Black => Use("to draw a treachery card"),
        Faction.Grey => Use("to move their stronghold to ", To),
        Faction.Cyan => Use("to place or move another terror token"),
        Faction.White => Use("to get back their cards that are discarded this turn"),
        Faction.Purple => Use("to replace a face dancer they reveal this turn"),
        _ => Use()
    };

    private Message Use(params object?[] effect) => Message.Express([Initiator, " use the ", Influence, " Influence card ", ..effect]);

    #endregion Execution
}
