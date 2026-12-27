/*
 * Copyright (C) 2020-2025 Ronald Ossendrijver (admin@treachery.online)
 * This program is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of the License, or (at your option) any later version. This
 * program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public License for more details. You should have
 * received a copy of the GNU General Public License along with this program. If not, see <http://www.gnu.org/licenses/>.
 */


namespace Treachery.Shared;

/// <summary>House Molay may cancel a rival's use of an Influence card.</summary>
public class InfluenceCancelled : PassableGameEvent
{
    #region Construction

    public InfluenceCancelled(Game game, Faction initiator) : base(game, initiator)
    {
    }

    public InfluenceCancelled()
    {
    }

    #endregion Construction

    #region Validation

    public override Message? Validate()
    {
        return Game.PendingInfluence == null ? Message.Express("There is no Influence card to cancel") : null;
    }

    #endregion Validation

    #region Execution

    protected override void ExecuteConcreteEvent()
    {
        var influence = Game.FinishInfluenceResponse();

        if (Passed)
        {
            influence.ResolveUseByRival();
        }
        else
        {
            Log(Initiator, " cancel this use of their Influence card, which counts as unused");
            Game.UseHouse();
            Game.VoidInfluenceOfRival(influence.Influence);
        }
    }

    public override Message GetMessage()
    {
        return Passed
            ? Message.Express(Initiator, " allow the use of their Influence card")
            : Message.Express(Initiator, " cancel the use of their Influence card");
    }

    #endregion Execution
}
