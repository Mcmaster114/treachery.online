/*
 * Copyright (C) 2020-2025 Ronald Ossendrijver (admin@treachery.online)
 * This program is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of the License, or (at your option) any later version. This
 * program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public License for more details. You should have
 * received a copy of the GNU General Public License along with this program. If not, see <http://www.gnu.org/licenses/>.
 */


namespace Treachery.Shared;

/// <summary>Special Karama power of the Landsraad: use up to four Influence cards this turn, which are not passed on.</summary>
public class EmergencySession : GameEvent
{
    #region Construction

    public EmergencySession(Game game, Faction initiator) : base(game, initiator)
    {
    }

    public EmergencySession()
    {
    }

    #endregion Construction

    #region Validation

    public override Message? Validate()
    {
        return CanBePlayed(Game, Player) ? null : Message.Express("You can't call an Emergency Session");
    }

    public static bool CanBePlayed(Game g, Player p) =>
        p.Is(Faction.Crimson) &&
        g.Applicable(Rule.AdvancedKarama) &&
        g.CurrentMainPhase is >= MainPhase.Storm and < MainPhase.Contemplate &&
        !g.EmergencySessionIsActive &&
        !g.KarmaPrevented(p.Faction) &&
        !p.SpecialKarmaPowerUsed &&
        Karma.ValidKarmaCards(g, p).Any();

    #endregion Validation

    #region Execution

    protected override void ExecuteConcreteEvent()
    {
        Game.Discard(Player, Karma.ValidKarmaCards(Game, Player).First());
        Player.SpecialKarmaPowerUsed = true;
        Game.EmergencySessionIsActive = true;
        Log();
        Game.Stone(Milestone.Karma);
    }

    public override Message GetMessage()
    {
        return Message.Express("Using ", TreacheryCardType.Karma, ", ", Initiator, " call an Emergency Session: this turn they may use up to ", Game.InfluenceCardsInEmergencySession, " Influence cards, which stay with them");
    }

    #endregion Execution
}
