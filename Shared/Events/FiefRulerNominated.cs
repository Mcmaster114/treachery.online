/*
 * Copyright (C) 2020-2025 Ronald Ossendrijver (admin@treachery.online)
 * This program is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of the License, or (at your option) any later version. This
 * program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public License for more details. You should have
 * received a copy of the GNU General Public License along with this program. If not, see <http://www.gnu.org/licenses/>.
 */


namespace Treachery.Shared;

public class FiefRulerNominated : GameEvent
{
    #region Construction

    public FiefRulerNominated(Game game, Faction initiator) : base(game, initiator)
    {
    }

    public FiefRulerNominated()
    {
    }

    #endregion Construction

    #region Properties

    public Faction First { get; set; }

    public Faction Second { get; set; }

    #endregion Properties

    #region Validation

    public override Message? Validate()
    {
        if (!ValidPairs(Game).Any(pair => pair == (First, Second) || pair == (Second, First))) return Message.Express("You can't nominate these factions");

        return null;
    }

    /// <summary>Two factions that are not allied. Not the Landsraad, and not the current Fief Ruler unless there is no other way.</summary>
    public static IEnumerable<(Faction, Faction)> ValidPairs(Game g)
    {
        var result = Pairs(g, g.FiefRuler).ToList();
        return result.Count > 0 ? result : Pairs(g, Faction.None);
    }

    private static IEnumerable<(Faction, Faction)> Pairs(Game g, Faction excluded)
    {
        var candidates = g.Players.Where(p => !p.Is(Faction.Crimson) && p.Faction != excluded).ToList();
        for (var i = 0; i < candidates.Count; i++)
        for (var j = i + 1; j < candidates.Count; j++)
            if (!g.IsOnSideOf(candidates[i], candidates[j].Faction))
                yield return (candidates[i].Faction, candidates[j].Faction);
    }

    #endregion Validation

    #region Execution

    protected override void ExecuteConcreteEvent()
    {
        Log();
        Game.FiefRulerNominees.Add(First);
        Game.FiefRulerNominees.Add(Second);
        Game.Enter(Phase.FiefRulerVote);
    }

    public override Message GetMessage()
    {
        return Message.Express(Initiator, " nominate ", First, " and ", Second, " as Fief Ruler");
    }

    #endregion Execution
}
