/*
 * Copyright (C) 2020-2025 Ronald Ossendrijver (admin@treachery.online)
 * This program is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of the License, or (at your option) any later version. This
 * program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public License for more details. You should have
 * received a copy of the GNU General Public License along with this program. If not, see <http://www.gnu.org/licenses/>.
 */


namespace Treachery.Shared;

/// <summary>At the end of the Revival phase, the Fief Ruler may place 2 forces from reserves in their stronghold.</summary>
public class FiefRulerPlaced : PassableGameEvent
{
    public const int MaximumNumberOfForces = 2;

    #region Construction

    public FiefRulerPlaced(Game game, Faction initiator) : base(game, initiator)
    {
    }

    public FiefRulerPlaced()
    {
    }

    #endregion Construction

    #region Properties

    public int ForceAmount { get; set; }

    public int SpecialForceAmount { get; set; }

    #endregion Properties

    #region Validation

    public override Message? Validate()
    {
        if (Passed) return null;
        if (ForceAmount < 0 || SpecialForceAmount < 0 || ForceAmount + SpecialForceAmount == 0) return Message.Express("Select forces to place");
        if (ForceAmount + SpecialForceAmount > MaximumForces(Game, Player)) return Message.Express("You can't place that many forces");
        if (ForceAmount > Player.ForcesInReserve) return Message.Express("Not enough ", Player.Force, " in reserve");
        if (SpecialForceAmount > MaximumSpecialForces(Player)) return Message.Express("Not enough ", Player.SpecialForce, " in reserve");

        return null;
    }

    public static int MaximumSpecialForces(Player p) =>
        p.Faction is Faction.White or Faction.Blue ? 0 : Math.Min(MaximumNumberOfForces, p.SpecialForcesInReserve);

    public static int MaximumForces(Game g, Player p)
    {
        var stronghold = g.Map.FiefRulerStronghold;
        if (stronghold == null || !g.IsNotFull(p, stronghold) || (p.HasAlly && p.AlliedPlayer.AnyForcesIn(stronghold) > 0) || g.IsSharedWithinPact(p, stronghold.Territory)) return 0;
        return Math.Min(MaximumNumberOfForces, p.ForcesInReserve + MaximumSpecialForces(p));
    }

    #endregion Validation

    #region Execution

    protected override void ExecuteConcreteEvent()
    {
        Log();

        if (!Passed)
        {
            var stronghold = Game.Map.FiefRulerStronghold!;
            Player.ShipForcesOrAdvisors(stronghold, ForceAmount);
            Player.ShipSpecialForces(stronghold, SpecialForceAmount);
        }

        Game.Enter(Phase.ResurrectionReport);
    }

    public override Message GetMessage()
    {
        return Passed
            ? Message.Express(Initiator, " place no forces as Fief Ruler")
            : Message.Express(Initiator, " place ",
                MessagePart.ExpressIf(ForceAmount > 0, ForceAmount, Player.Force),
                MessagePart.ExpressIf(ForceAmount > 0 && SpecialForceAmount > 0, " and "),
                MessagePart.ExpressIf(SpecialForceAmount > 0, SpecialForceAmount, Player.SpecialForce),
                " in ", Game.Map.FiefRulerStronghold);
    }

    #endregion Execution
}
