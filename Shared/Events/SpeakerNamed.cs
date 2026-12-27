/*
 * Copyright (C) 2020-2025 Ronald Ossendrijver (admin@treachery.online)
 * This program is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of the License, or (at your option) any later version. This
 * program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public License for more details. You should have
 * received a copy of the GNU General Public License along with this program. If not, see <http://www.gnu.org/licenses/>.
 */


namespace Treachery.Shared;

public class SpeakerNamed : PassableGameEvent
{
    #region Construction

    public SpeakerNamed(Game game, Faction initiator) : base(game, initiator)
    {
    }

    public SpeakerNamed()
    {
    }

    #endregion Construction

    #region Properties

    private readonly int _speakerId;

    [JsonIgnore]
    public Leader? Speaker
    {
        get => LeaderManager.LeaderLookup.Find(_speakerId);
        init => _speakerId = LeaderManager.LeaderLookup.GetId(value);
    }

    #endregion Properties

    #region Validation

    public override Message? Validate()
    {
        if (Passed) return Game.CurrentPhase == Phase.CrimsonSettingUp ? Message.Express("Choose a Speaker") : null;
        if (!ValidSpeakers(Game, Player).Contains(Speaker)) return Message.Express("Invalid Speaker");

        return null;
    }

    public static IEnumerable<Leader> ValidSpeakers(Game g, Player p) => p.Leaders.Where(l =>
        l.Faction == Faction.Crimson && g.IsAlive(l) && l != g.Speaker && !g.RemovedHouses.Contains(l));

    public static bool IsApplicable(Game g, Player p) =>
        p.Is(Faction.Crimson) &&
        (g.CurrentPhase == Phase.CrimsonSettingUp || (g.CurrentPhase == Phase.Contemplate && !g.SpeakerWasChangedThisTurn)) &&
        ValidSpeakers(g, p).Any();

    #endregion Validation

    #region Execution

    protected override void ExecuteConcreteEvent()
    {
        if (Passed) return;

        Log();
        Game.NameSpeaker(Speaker ?? throw new InvalidEventException());
        if (Game.CurrentPhase == Phase.CrimsonSettingUp) Game.EnterStormPhase();
    }

    public override Message GetMessage()
    {
        return Passed
            ? Message.Express(Initiator, " keep their Speaker")
            : Message.Express(Initiator, " name ", Speaker, " as Speaker of the Landsraad");
    }

    #endregion Execution
}
