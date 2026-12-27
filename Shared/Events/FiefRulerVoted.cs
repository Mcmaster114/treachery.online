/*
 * Copyright (C) 2020-2025 Ronald Ossendrijver (admin@treachery.online)
 * This program is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of the License, or (at your option) any later version. This
 * program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public License for more details. You should have
 * received a copy of the GNU General Public License along with this program. If not, see <http://www.gnu.org/licenses/>.
 */


namespace Treachery.Shared;

public class FiefRulerVoted : GameEvent
{
    #region Construction

    public FiefRulerVoted(Game game, Faction initiator) : base(game, initiator)
    {
    }

    public FiefRulerVoted()
    {
    }

    #endregion Construction

    #region Properties

    public Faction Nominee { get; set; }

    #endregion Properties

    #region Validation

    public override Message? Validate()
    {
        if (!Game.FiefRulerNominees.Contains(Nominee)) return Message.Express("Vote for one of the nominees");

        return null;
    }

    public static bool IsApplicable(Game g, Player p) =>
        g.CurrentPhase == Phase.FiefRulerVote && g.PlayersThatVote.Contains(p) && !g.FiefRulerVotes.ContainsKey(p.Faction);

    #endregion Validation

    #region Execution

    protected override void ExecuteConcreteEvent()
    {
        Log();
        Game.RegisterFiefRulerVote(Initiator, Nominee);
    }

    /// <summary>Does not reveal the vote: everyone votes at the same time.</summary>
    public override Message GetMessage()
    {
        return Message.Express(Initiator, " vote for the Fief Ruler");
    }

    #endregion Execution
}
