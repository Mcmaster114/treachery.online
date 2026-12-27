/*
 * Copyright (C) 2020-2025 Ronald Ossendrijver (admin@treachery.online)
 * This program is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of the License, or (at your option) any later version. This
 * program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public License for more details. You should have
 * received a copy of the GNU General Public License along with this program. If not, see <http://www.gnu.org/licenses/>.
 */


namespace Treachery.Shared;

/// <summary>The Landsraad use the once per game effect of the Great House of their Speaker.</summary>
public class HousePlayed : GameEvent
{
    #region Construction

    public HousePlayed(Game game, Faction initiator) : base(game, initiator)
    {
    }

    public HousePlayed()
    {
    }

    #endregion Construction

    #region Properties

    /// <summary>The faction that is banned by House Colus.</summary>
    public Faction Target { get; set; }

    #endregion Properties

    #region Validation

    public override Message? Validate()
    {
        if (!IsApplicable(Game, Player)) return Message.Express("You can't use this Great House now");
        if (Game.MayUseHouse(LeaderManager.ColusId) && !ValidTargets(Game, Player).Contains(Target)) return Message.Express("Choose a faction to ban");

        return null;
    }

    public static IEnumerable<Faction> ValidTargets(Game g, Player p) => g.Players.Where(other => !g.IsOnSideOf(p, other.Faction)).Select(other => other.Faction);

    public static bool IsApplicable(Game g, Player p)
    {
        if (!g.LandsraadIsPlaying || !p.Is(Faction.Crimson)) return false;

        if (g.MayUseHouse(LeaderManager.ThorvaldId)) return g.MayStillShip(p) && g.ShipmentPerkOf(p) == LandsraadShipmentPerk.None && !g.PreventedFromShipping(p.Faction) && p.ForcesInReserve > 0;
        if (g.MayUseHouse(LeaderManager.ColusId)) return g.CurrentPhase == Phase.BeginningOfShipAndMove && ValidTargets(g, p).Any();
        if (g.MayUseHouse(LeaderManager.HagalId)) return g.CurrentMainPhase is >= MainPhase.Storm and <= MainPhase.Contemplate;

        return false;
    }

    #endregion Validation

    #region Execution

    protected override void ExecuteConcreteEvent()
    {
        Log();

        switch (Game.ActiveSpeaker!.Id)
        {
            case LeaderManager.ThorvaldId: Game.PlayCallToArms(); break;
            case LeaderManager.ColusId: Game.Ban(Target); break;
            case LeaderManager.HagalId: Player.Resources += CashInAmount; break;
        }

        Game.UseHouse();
    }

    private const int CashInAmount = 5;

    public override Message GetMessage() => Game.ActiveSpeaker?.Id switch
    {
        LeaderManager.ThorvaldId => Message.Express(Initiator, " call to arms: their next shipment of up to ", Game.CallToArmsMaximum, " forces is free"),
        LeaderManager.ColusId => Message.Express(Initiator, " ban ", Target, " from the strongholds they occupy this turn"),
        LeaderManager.HagalId => Message.Express(Initiator, " cash in ", Payment.Of(CashInAmount)),
        _ => Message.Express(Initiator, " use the power of their Great House")
    };

    #endregion Execution
}
