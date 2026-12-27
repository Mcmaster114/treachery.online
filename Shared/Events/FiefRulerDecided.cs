/*
 * Copyright (C) 2020-2025 Ronald Ossendrijver (admin@treachery.online)
 * This program is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of the License, or (at your option) any later version. This
 * program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public License for more details. You should have
 * received a copy of the GNU General Public License along with this program. If not, see <http://www.gnu.org/licenses/>.
 */


namespace Treachery.Shared;

/// <summary>The Landsraad break a tie, or decide whether House Vox overrules the vote.</summary>
public class FiefRulerDecided : GameEvent
{
    #region Construction

    public FiefRulerDecided(Game game, Faction initiator) : base(game, initiator)
    {
    }

    public FiefRulerDecided()
    {
    }

    #endregion Construction

    #region Properties

    public Faction Nominee { get; set; }

    [JsonIgnore]
    private bool OverrulesVote => Game.FiefRulerElect != Faction.None && Game.FiefRulerElect != Nominee;

    #endregion Properties

    #region Validation

    public override Message? Validate()
    {
        if (!Game.FiefRulerNominees.Contains(Nominee)) return Message.Express("Choose one of the nominees");
        if (OverrulesVote && !Game.MayUseHouse(LeaderManager.VoxId)) return Message.Express("You can't overrule the vote");

        return null;
    }

    #endregion Validation

    #region Execution

    protected override void ExecuteConcreteEvent()
    {
        if (OverrulesVote)
        {
            Log(Initiator, " overrule the vote");
            Game.UseHouse();
        }
        else if (Game.FiefRulerElect == Faction.None)
        {
            Log(Initiator, " break the tie");
        }

        Game.AppointFiefRuler(Nominee);
    }

    public override Message GetMessage()
    {
        return Message.Express(Initiator, " give the title of Fief Ruler to ", Nominee);
    }

    #endregion Execution
}
