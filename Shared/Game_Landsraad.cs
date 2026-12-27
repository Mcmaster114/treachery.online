/*
 * Copyright (C) 2020-2025 Ronald Ossendrijver (admin@treachery.online)
 * This program is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of the License, or (at your option) any later version. This
 * program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public License for more details. You should have
 * received a copy of the GNU General Public License along with this program. If not, see <http://www.gnu.org/licenses/>.
 */


namespace Treachery.Shared;

/// <summary>What the next shipment of <see cref="Game.InfluenceShipper"/> costs less because of an Influence or Great House card.</summary>
public enum LandsraadShipmentPerk
{
    None = 0,
    HalfPrice = 10,
    ThreeForPriceOfOne = 20,
    CallToArms = 30
}

/// <summary>The Landsraad faction: Influence cards, Great Houses, the Fief Ruler and alliances of three.</summary>
public partial class Game
{
    public const int InfluenceCardsPerTurn = 2;
    public const int InfluenceCardsInEmergencySession = 4;
    public const int ResourcesPerUnusedInfluenceCard = 2;
    public const int EntranceToll = 3;
    public const int CallToArmsMaximum = 6;
    public const int StrongholdsNeededByAllianceOfThree = 5;

    #region State

    public bool LandsraadIsPlaying => Map.FiefRulerStronghold != null;

    // Influence cards. Every card is in exactly one of these lists.

    /// <summary>Influence cards that lie face up in front of the Landsraad.</summary>
    public List<Faction> InfluenceHeld { get; } = [];

    /// <summary>Influence cards that were passed to the matching faction, which did not use them yet.</summary>
    public List<Faction> InfluencePassed { get; } = [];

    /// <summary>Influence cards that were used by the matching faction this turn.</summary>
    public List<Faction> InfluenceUsedByRivals { get; } = [];

    /// <summary>Influence cards whose use by the matching faction was cancelled by the Landsraad. They count as unused.</summary>
    public List<Faction> InfluenceVoided { get; } = [];

    /// <summary>Influence cards that were used this turn but stay with the Landsraad (Karama or an Emergency Session).</summary>
    public List<Faction> InfluenceSpent { get; } = [];

    public int InfluenceUsesThisTurn { get; private set; }
    public bool InfluenceUsedByAllyThisTurn { get; private set; }
    public bool EmergencySessionIsActive { get; internal set; }

    /// <summary>The Fremen card was passed after the Fremen shipped, so they keep it until the end of the next turn.</summary>
    private bool YellowInfluenceStaysUntilNextTurn { get; set; }

    // Lasting effects of Influence cards

    public Faction InfluencePeeker { get; private set; }
    public bool InfluencePeekIsForNextCard { get; private set; }
    public Faction InfluenceShipper { get; private set; }
    public LandsraadShipmentPerk InfluenceShipmentPerk { get; private set; }
    public Faction InfluenceExtraMover { get; private set; }
    public Territory? TollTerritory { get; private set; }
    public Faction TollCollector { get; private set; }
    public Faction FactionWithForbiddenDefense { get; private set; }
    public bool PoisonDefenseIsForbidden { get; private set; }
    public InfluencePlayed? CurrentInfluencePrescience { get; private set; }
    public bool RedInfluenceIsActive { get; private set; }
    public bool YellowInfluenceIsActive { get; private set; }
    public bool PinkInfluenceIsActive { get; private set; }
    public bool PurpleInfluenceIsActive { get; private set; }
    public bool WhiteInfluenceIsActive { get; private set; }
    public CardPurchase? LastCardPurchase { get; private set; }

    // Great Houses

    public Leader? Speaker { get; private set; }

    /// <summary>Great Houses whose card has left the game.</summary>
    public List<Leader> RemovedHouses { get; } = [];

    /// <summary>Great Houses that used their once per game effect.</summary>
    public List<Leader> UsedHouses { get; } = [];

    public bool SpeakerWasChangedThisTurn { get; private set; }
    public Faction BannedFaction { get; private set; }

    // Fief Ruler

    public Faction FiefRuler { get; private set; }
    public List<Faction> FiefRulerNominees { get; } = [];
    public Dictionary<Faction, Faction> FiefRulerVotes { get; } = [];

    /// <summary>Winner of the vote, or None in case of a tie.</summary>
    public Faction FiefRulerElect { get; private set; }

    // Waiting for the Landsraad to decide about cancelling an Influence card

    public InfluencePlayed? PendingInfluence { get; private set; }
    private Phase PhaseBeforeInfluenceResponse { get; set; }

    /// <summary>The third member of an alliance of three, next to the Landsraad and their ally.</summary>
    public Faction PactPartner { get; private set; }

    #endregion State

    #region Setup

    internal void SetUpLandsraad()
    {
        Map.AddLandsraadLocations();
        InfluenceHeld.AddRange(Players.Where(p => p.Faction != Faction.Crimson).Select(p => p.Faction));
        Log(Faction.Crimson, " take the Influence card of each of their rivals");
    }

    internal void NameSpeaker(Leader leader)
    {
        if (Speaker != null)
        {
            RemovedHouses.Add(Speaker);
            Log("The Great House card of ", Speaker, " leaves the game");
        }

        SpeakerWasChangedThisTurn = CurrentTurn > 0;
        Speaker = leader;

        if (CurrentTurn > 0 && GetPlayer(Faction.Crimson)!.HasHighThreshold())
        {
            GetPlayer(Faction.Crimson)!.Resources += 2;
            Log(Faction.Crimson, " collect ", Payment.Of(2), " for their new Speaker");
        }
    }

    #endregion Setup

    #region GreatHouses

    /// <summary>The leader whose Great House card is in effect right now, if any.</summary>
    public Leader? ActiveSpeaker =>
        Speaker != null && IsAlive(Speaker) && GetPlayer(Faction.Crimson)?.Leaders.Contains(Speaker) == true ? Speaker : null;

    private bool SpeakerIs(int leaderId) => ActiveSpeaker?.Id == leaderId;

    public bool MayUseHouse(int leaderId) => SpeakerIs(leaderId) && !UsedHouses.Contains(Speaker!);

    internal void UseHouse() => UsedHouses.Add(Speaker!);

    /// <summary>House Colus: their Speaker is no traitor or face dancer and cannot be captured.</summary>
    public bool IsProtectedByRuleOfLaw(IHero? hero) => hero != null && hero is Leader leader && SpeakerIs(LeaderManager.ColusId) && leader == Speaker;

    /// <summary>House Thorvald: stronger against a side with more strongholds.</summary>
    public int DefianceBonus(Player p, Player opponent)
    {
        if (!p.Is(Faction.Crimson) || !SpeakerIs(LeaderManager.ThorvaldId)) return 0;
        var contested = Applicable(Rule.ContestedStongholdsCountAsOccupied);
        return Strongholds.Count(t => SideOf(opponent).Any(m => m.Controls(this, t, contested))) >
               Strongholds.Count(t => SideOf(p).Any(m => m.Controls(this, t, contested))) ? 1 : 0;
    }

    private void CollectLandsraadIncome()
    {
        if (!LandsraadIsPlaying) return;

        foreach (var player in Players) CollectResourcesFromStronghold(Map.FiefRulerStronghold!, player, 2);

        if (SpeakerIs(LeaderManager.HagalId))
        {
            GetPlayer(Faction.Crimson)!.Resources += 2;
            Log(Faction.Crimson, " collect ", Payment.Of(2), " from the quartz of ", Speaker);
        }
    }

    internal void PlayCallToArms()
    {
        InfluenceShipper = Faction.Crimson;
        InfluenceShipmentPerk = LandsraadShipmentPerk.CallToArms;
    }

    internal void Ban(Faction faction) => BannedFaction = faction;

    #endregion GreatHouses

    #region Influence

    public int InfluenceUsesLeft => Math.Max(0, (EmergencySessionIsActive ? InfluenceCardsInEmergencySession : InfluenceCardsPerTurn) - InfluenceUsesThisTurn);

    /// <summary>Whether this player may use the Landsraad effect of this Influence card (regardless of the moment in the turn).</summary>
    public bool MayUseInfluenceOfLandsraad(Player p, Faction influence) =>
        InfluenceHeld.Contains(influence) &&
        InfluenceUsesLeft > 0 &&
        !IsOccupiedByFactionOrTheirAlly(World.Crimson, influence) &&
        (p.Is(Faction.Crimson) || (p.Ally == Faction.Crimson && CrimsonSharesInfluence && p.Faction != influence && !InfluenceUsedByAllyThisTurn));

    public bool MayUseInfluenceOfRival(Player p, Faction influence) => p.Faction == influence && InfluencePassed.Contains(influence);

    /// <summary>
    /// Registers that the Landsraad (or their ally) use this Influence card and passes it on. Returns false if its use was cancelled by a Karama card.
    /// </summary>
    internal bool UseInfluenceOfLandsraad(Player user, Faction influence)
    {
        InfluenceUsesThisTurn++;
        if (!user.Is(Faction.Crimson)) InfluenceUsedByAllyThisTurn = true;
        InfluenceHeld.Remove(influence);

        if (Prevented(FactionAdvantage.CrimsonInfluence))
        {
            LogPreventionByKarma(FactionAdvantage.CrimsonInfluence);
            Allow(FactionAdvantage.CrimsonInfluence);
            InfluenceSpent.Add(influence);
            return false;
        }

        if (EmergencySessionIsActive)
        {
            InfluenceSpent.Add(influence);
        }
        else
        {
            InfluencePassed.Add(influence);
            YellowInfluenceStaysUntilNextTurn |= influence == Faction.Yellow && YellowHasShippedThisTurn;
            Log(influence, " receive their Influence card");
        }

        return true;
    }

    private bool YellowHasShippedThisTurn =>
        CurrentMainPhase > MainPhase.ShipmentAndMove ||
        (CurrentMainPhase == MainPhase.ShipmentAndMove &&
         (HasActedOrPassed.Contains(Faction.Yellow) || (CurrentPhase > Phase.NonOrangeShip && ShipmentAndMoveSequence?.CurrentFaction == Faction.Yellow) || CurrentPhase == Phase.ShipmentAndMoveConcluded));

    internal bool LandsraadMayCancelInfluence => MayUseHouse(LeaderManager.MolayId);

    internal void AskLandsraadAboutInfluence(InfluencePlayed influence)
    {
        PendingInfluence = influence;
        PhaseBeforeInfluenceResponse = CurrentPhase;
        Enter(Phase.InfluenceResponse, false);
    }

    internal InfluencePlayed FinishInfluenceResponse()
    {
        var pending = PendingInfluence!;
        PendingInfluence = null;
        Enter(PhaseBeforeInfluenceResponse, false);
        return pending;
    }

    internal void UseInfluenceOfRival(Faction influence)
    {
        InfluencePassed.Remove(influence);
        InfluenceUsedByRivals.Add(influence);

        if (SpeakerIs(LeaderManager.MolayId))
        {
            GetPlayer(Faction.Crimson)!.Resources += 1;
            Log(Faction.Crimson, " collect ", Payment.Of(1), " in quiet fees");
        }
    }

    internal void VoidInfluenceOfRival(Faction influence)
    {
        InfluencePassed.Remove(influence);
        InfluenceVoided.Add(influence);
    }

    internal void ActivateLandsraadEffect(InfluencePlayed e)
    {
        switch (e.Influence)
        {
            case Faction.Green:
                InfluencePeeker = e.Initiator;
                InfluencePeekIsForNextCard = CurrentPhase is not (Phase.WaitingForNextBiddingRound or Phase.Bidding);
                break;

            case Faction.Blue:
                FactionWithForbiddenDefense = CurrentBattle?.OpponentOf(e.Initiator)?.Faction ?? Faction.None;
                PoisonDefenseIsForbidden = e.ForbidPoisonDefense;
                RevokePlanIfNeeded(FactionWithForbiddenDefense);
                break;

            case Faction.Pink:
                TollTerritory = e.To?.Territory;
                TollCollector = e.Initiator;
                break;

            case Faction.Yellow:
                InfluenceExtraMover = e.Initiator;
                break;

            case Faction.Orange:
                InfluenceShipper = e.Initiator;
                InfluenceShipmentPerk = LandsraadShipmentPerk.HalfPrice;
                break;

            case Faction.White:
                InfluenceShipper = e.Initiator;
                InfluenceShipmentPerk = LandsraadShipmentPerk.ThreeForPriceOfOne;
                break;
        }
    }

    internal void ActivateRivalEffect(InfluencePlayed e)
    {
        switch (e.Influence)
        {
            case Faction.Green: CurrentInfluencePrescience = e; break;
            case Faction.Red: RedInfluenceIsActive = true; break;
            case Faction.Yellow: YellowInfluenceIsActive = true; break;
            case Faction.Pink: PinkInfluenceIsActive = true; break;
            case Faction.Purple: PurpleInfluenceIsActive = true; break;
            case Faction.White: WhiteInfluenceIsActive = true; break;
        }
    }

    /// <summary>Richese card: their cards return to them instead of going to the discard pile.</summary>
    private bool ReturnsToWhite(TreacheryCard card) => WhiteInfluenceIsActive && card.Rules.Contains(Rule.WhiteTreacheryCards);

    internal bool ConsumePinkInfluence()
    {
        var result = PinkInfluenceIsActive;
        PinkInfluenceIsActive = false;
        return result;
    }

    internal bool ConsumePurpleInfluence()
    {
        var result = PurpleInfluenceIsActive;
        PurpleInfluenceIsActive = false;
        return result;
    }

    private void NextCardIsOnAuction() => InfluencePeekIsForNextCard = false;

    private void ForgetInfluencePeek()
    {
        if (!InfluencePeekIsForNextCard) InfluencePeeker = Faction.None;
    }

    private bool MayPeekAtCardOnAuction(Player p) => InfluencePeeker == p.Faction && p.Faction != Faction.None && !InfluencePeekIsForNextCard;

    private void StartInfluenceInBidding()
    {
        InfluencePeeker = Faction.None;
        InfluencePeekIsForNextCard = false;
        LastCardPurchase = null;
    }

    private void RegisterCardPurchase(Faction buyer, int paidByBuyer, int totalPrice, Faction receiver, int received)
    {
        LastCardPurchase = new CardPurchase(buyer, Math.Max(0, Math.Min(Math.Min(paidByBuyer, totalPrice - 1), 3)), receiver, received);
    }

    /// <summary>Emperor card: 3 less for the card that was just bought, but at least 1 is paid.</summary>
    public int RefundForLastPurchase(Player p) => LastCardPurchase != null && LastCardPurchase.Buyer == p.Faction ? LastCardPurchase.Refund : 0;

    internal void RefundLastPurchase(Player p)
    {
        var refund = RefundForLastPurchase(p);
        p.Resources += refund;

        var receiver = GetPlayer(LastCardPurchase!.Receiver);
        var takenFromReceiver = receiver == null ? 0 : Math.Min(receiver.Resources, Math.Min(refund, LastCardPurchase.Received));
        if (receiver != null) receiver.Resources -= takenFromReceiver;

        Log(p.Faction, " get back ", Payment.Of(refund), " of what they paid for their card", MessagePart.ExpressIf(takenFromReceiver > 0, " from ", receiver?.Faction));
        LastCardPurchase = null;
    }

    public LandsraadShipmentPerk ShipmentPerkOf(Player p) => InfluenceShipper == p.Faction && p.Faction != Faction.None ? InfluenceShipmentPerk : LandsraadShipmentPerk.None;

    internal void FinishInfluencedShipment(Faction shipper)
    {
        if (InfluenceShipper == shipper)
        {
            InfluenceShipper = Faction.None;
            InfluenceShipmentPerk = LandsraadShipmentPerk.None;
        }

        if (shipper == Faction.Yellow) YellowInfluenceIsActive = false;
    }

    internal void FinishInfluencedMove(Faction mover)
    {
        if (InfluenceExtraMover == mover) InfluenceExtraMover = Faction.None;
    }

    public bool DefenseIsForbidden(Player p, TreacheryCard card) =>
        FactionWithForbiddenDefense == p.Faction && p.Faction != Faction.None &&
        (PoisonDefenseIsForbidden ? card.IsPoisonDefense || card.IsNonAntidotePoisonDefense || card.IsPortableAntidote : card.IsProjectileDefense);

    /// <summary>Moritani card: keep a card that was used in a lost battle.</summary>
    internal bool InfluenceAllowsKeepingCards(Player p) => LandsraadIsPlaying && MayUseInfluenceOfLandsraad(p, Faction.Cyan);

    internal void EndInfluenceInBattle()
    {
        FactionWithForbiddenDefense = Faction.None;
        CurrentInfluencePrescience = null;
        RedInfluenceIsActive = false;
    }

    /// <summary>All Influence cards return to the Landsraad, who are paid for those that were not used.</summary>
    private void ReturnInfluenceCards()
    {
        if (!LandsraadIsPlaying) return;

        var yellowKeepsCard = YellowInfluenceStaysUntilNextTurn && InfluencePassed.Contains(Faction.Yellow);
        var unused = InfluencePassed.Count(f => f != Faction.Yellow || !yellowKeepsCard) + InfluenceVoided.Count;

        if (unused > 0)
        {
            var income = unused * ResourcesPerUnusedInfluenceCard;
            GetPlayer(Faction.Crimson)!.Resources += income;
            Log(Faction.Crimson, " collect ", Payment.Of(income), " for ", unused, " Influence cards their rivals did not use");
        }

        InfluenceHeld.Clear();
        InfluencePassed.Clear();
        InfluenceUsedByRivals.Clear();
        InfluenceVoided.Clear();
        InfluenceSpent.Clear();

        InfluenceHeld.AddRange(Players.Where(p => p.Faction != Faction.Crimson && !(yellowKeepsCard && p.Is(Faction.Yellow))).Select(p => p.Faction));
        if (yellowKeepsCard) InfluencePassed.Add(Faction.Yellow);

        YellowInfluenceStaysUntilNextTurn = false;
        InfluenceUsesThisTurn = 0;
        InfluenceUsedByAllyThisTurn = false;
        EmergencySessionIsActive = false;
        PinkInfluenceIsActive = false;
        PurpleInfluenceIsActive = false;
        WhiteInfluenceIsActive = false;
        SpeakerWasChangedThisTurn = false;
    }

    #endregion Influence

    #region Movement

    /// <summary>Fremen card: they may bring their forces to any territory within 2 of the Polar Sink.</summary>
    public bool YellowInfluenceAllowsRallyingIn(Location l) => YellowInfluenceIsActive && !l.IsHomeworld && Map.IsNearPolarSink(l);

    /// <summary>Whether this player still has their shipment this turn.</summary>
    public bool MayStillShip(Player p)
    {
        if (CurrentMainPhase != MainPhase.ShipmentAndMove || HasActedOrPassed.Contains(p.Faction)) return false;

        return CurrentPhase switch
        {
            Phase.BeginningOfShipAndMove => true,
            Phase.OrangeShip or Phase.NonOrangeShip => !InOrangeCunningShipment || !p.Is(Faction.Orange),
            Phase.OrangeMove => !p.Is(Faction.Orange),
            Phase.NonOrangeMove => ShipmentAndMoveSequence?.CurrentPlayer != p,
            _ => false
        };
    }

    internal void EndLandsraadShipmentAndMoveEffects()
    {
        BannedFaction = Faction.None;
        TollTerritory = null;
        TollCollector = Faction.None;
        InfluenceExtraMover = Faction.None;
        InfluenceShipper = Faction.None;
        InfluenceShipmentPerk = LandsraadShipmentPerk.None;
        YellowInfluenceIsActive = false;
    }

    public int TollFor(Player p, Location? to) =>
        to != null && TollTerritory == to.Territory && p.AnyForcesIn(to.Territory) == 0 && !IsOnSideOf(p, TollCollector) ? EntranceToll : 0;

    internal void PayToll(Player p, Location? to)
    {
        var toll = Math.Min(TollFor(p, to), p.Resources);
        if (TollTerritory == null || TollFor(p, to) == 0) return;

        p.Resources -= toll;
        GetPlayer(TollCollector)!.Resources += toll;
        Log(p.Faction, " pay ", Payment.Of(toll), " to ", TollCollector, " to enter ", TollTerritory);
        TollTerritory = null;
        TollCollector = Faction.None;
    }

    /// <summary>Whether this player is allowed to enter this location, given the bans, tolls and alliances of the Landsraad.</summary>
    public bool LandsraadAllowsEntering(Player p, Location to)
    {
        if (!LandsraadIsPlaying) return true;

        if (BannedFaction == p.Faction && to.Territory.IsStronghold && GetPlayer(Faction.Crimson)!.Occupies(to.Territory)) return false;
        if (TollFor(p, to) > p.Resources) return false;

        return PactPartner == Faction.None || to.Id == Map.PolarSink.Id || !SideOf(p).Any(m => m != p && m.Faction != p.Ally && (m.AnyForcesIn(to.Territory) > 0 || to is Homeworld world && m.IsNative(world)));
    }

    #endregion Movement

    #region FiefRuler

    public bool IsFiefRuler(Faction f) => FiefRuler != Faction.None && f == FiefRuler;

    private bool FiefRulerElectionIsDue => LandsraadIsPlaying && CurrentTurn % 2 == 1 && FiefRulerNominated.ValidPairs(this).Any();

    private void StartFiefRulerElection()
    {
        FiefRulerNominees.Clear();
        FiefRulerVotes.Clear();
        FiefRulerElect = Faction.None;
        Enter(Phase.FiefRulerNomination);
    }

    internal IEnumerable<Player> PlayersThatVote => Players.Where(p => !p.Is(Faction.Crimson) || SpeakerIs(LeaderManager.VoxId));

    internal void RegisterFiefRulerVote(Faction voter, Faction nominee)
    {
        FiefRulerVotes[voter] = nominee;
        if (PlayersThatVote.Any(p => !FiefRulerVotes.ContainsKey(p.Faction))) return;

        foreach (var nomineeVotes in FiefRulerNominees)
            Log(nomineeVotes, " get ", FiefRulerVotes.Values.Count(v => v == nomineeVotes), " votes: ",
                FiefRulerVotes.Where(kvp => kvp.Value == nomineeVotes).Select(kvp => (object)kvp.Key).ToList());

        var votesForFirst = FiefRulerVotes.Values.Count(v => v == FiefRulerNominees[0]);
        var votesForSecond = FiefRulerVotes.Count - votesForFirst;
        FiefRulerElect = votesForFirst == votesForSecond ? Faction.None : votesForFirst > votesForSecond ? FiefRulerNominees[0] : FiefRulerNominees[1];

        if (FiefRulerElect == Faction.None || MayUseHouse(LeaderManager.VoxId))
            Enter(Phase.FiefRulerDecision);
        else
            AppointFiefRuler(FiefRulerElect);
    }

    internal void AppointFiefRuler(Faction faction)
    {
        FiefRuler = faction;
        FiefRulerElect = faction;
        Stone(Milestone.FiefRulerChosen);
        Log(faction, " are the new Fief Ruler");
        GiveFiefRulerCardAndStartBidding();
    }

    private void GiveFiefRulerCardAndStartBidding()
    {
        var ruler = GetPlayer(FiefRuler);
        if (ruler is { HasRoomForCards: true } && FiefRuler != Faction.None)
        {
            var card = DrawTreacheryCard();
            if (card != null)
            {
                ruler.TreacheryCards.Add(card);
                Log(FiefRuler, " receive a free treachery card as Fief Ruler and may not bid");
                LogTo(FiefRuler, "Your free card is: ", card);
            }
        }

        ContinueStartOfBidding();
    }

    internal bool FiefRulerMayPlaceForces =>
        LandsraadIsPlaying && GetPlayer(FiefRuler) is { } ruler && FiefRuler != Faction.None && FiefRulerPlaced.MaximumForces(this, ruler) > 0;

    #endregion FiefRuler

    #region AllianceOfThree

    public bool IsInPact(Faction f) => PactPartner != Faction.None && f != Faction.None &&
                                       (f == PactPartner || f == Faction.Crimson || f == GetPlayer(Faction.Crimson)?.Ally);

    /// <summary>This player and everyone they are allied with, including the third member of an alliance of three.</summary>
    public IEnumerable<Player> SideOf(Player p) =>
        IsInPact(p.Faction) ? Players.Where(m => IsInPact(m.Faction)) :
        p.AlliedPlayer != null ? [p, p.AlliedPlayer] : [p];

    public bool IsOnSideOf(Player p, Faction other) => other != Faction.None && (p.Faction == other || p.Ally == other || (IsInPact(p.Faction) && IsInPact(other)));

    internal void FormPact(Faction third)
    {
        PactPartner = third;
        var landsraad = GetPlayer(Faction.Crimson)!;
        DiscardNexusCard(GetPlayer(third)!);
        Log(third, " join ", Faction.Crimson, " and ", landsraad.Ally, " in an alliance of three");
    }

    /// <summary>Like other allies, members of an alliance of three can't stay together in a territory. The third member makes way.</summary>
    internal void SeparateForcesOfPact()
    {
        if (GetPlayer(PactPartner) is not { } third || PactPartner == Faction.None) return;

        foreach (var territory in third.OccupiedTerritories.Where(t => IsSharedWithinPact(third, t)).ToList()) ReturnAlliedForcesToReserves(third, territory);
    }

    /// <summary>Whether another member of the alliance of three, who is not their direct ally, occupies this territory.</summary>
    public bool IsSharedWithinPact(Player p, Territory t) =>
        IsInPact(p.Faction) && t != Map.PolarSink.Territory && SideOf(p).Any(m => m != p && m.Faction != p.Ally && m.Occupies(t));

    internal void EndPact()
    {
        if (PactPartner == Faction.None) return;
        Log("The alliance of three is dissolved: ", PactPartner, " are on their own again");
        PactPartner = Faction.None;
    }

    /// <summary>All members of an alliance of three share a victory.</summary>
    private void ShareVictoryWithPact()
    {
        if (!Winners.Any(w => IsInPact(w.Faction))) return;

        foreach (var member in Players.Where(p => IsInPact(p.Faction) && !Winners.Contains(p)).ToList()) Winners.Add(member);
    }

    #endregion AllianceOfThree
}

/// <summary>The most recent sale of a treachery card, with the amount an Influence card would give back to the buyer.</summary>
public record CardPurchase(Faction Buyer, int Refund, Faction Receiver, int Received);
