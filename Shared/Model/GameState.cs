/*
 * Copyright (C) 2020-2025 Ronald Ossendrijver (admin@treachery.online)
 * This program is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of the License, or (at your option) any later version. This
 * program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public License for more details. You should have
 * received a copy of the GNU General Public License along with this program. If not, see <http://www.gnu.org/licenses/>.
 */

using System.IO;
using System.Text;

namespace Treachery.Shared;

public class GameState
{
    public int Version { get; set; }

    public GameEvent[] _events = [];

    [JsonIgnore]
    public IEnumerable<GameEvent> Events
    {
        get => _events;
        set => _events = value.ToArray();
    }

    public static GameState Load(string data)
    {
        var fixedStateData = FixGameStateString(data);
        return Utilities.Deserialize<GameState>(fixedStateData) ?? throw new  InvalidOperationException("Cannot load game state");
    }

    public static string GetStateAsString(Game g)
    {
        var state = new GameState { Version = g.Version, Events = g.History };
        return Utilities.Serialize(state);
    }

    private static string FixGameStateString(string state)
    {
        return state.Replace("Treachery.online", "Treachery");
    }
}

/// <summary>
/// Turns a game into text that loads into the same game as that of <see cref="GameState.GetStateAsString"/>, but remembers the text of earlier events.
/// For a game that is saved after every event, this makes each save cost as much as one event instead of the whole game so far.
/// Events are kept as they were played. The game later adds a portable antidote to the battle plan it was used in; loading does that again.
/// </summary>
public class GameStateWriter
{
    private readonly List<(GameEvent Event, string Text)> _written = [];

    public string GetStateAsString(Game g)
    {
        // Undo takes events away and loading replaces them all, so keep only what is still the start of this game's history.
        var unchanged = 0;
        while (unchanged < _written.Count && unchanged < g.History.Count && ReferenceEquals(_written[unchanged].Event, g.History[unchanged])) unchanged++;
        _written.RemoveRange(unchanged, _written.Count - unchanged);

        foreach (var e in g.History.Skip(unchanged)) _written.Add((e, Utilities.Serialize<GameEvent>(e)));

        var result = new StringBuilder($"{{\"{nameof(GameState.Version)}\":{g.Version},\"{nameof(GameState._events)}\":[", _written.Sum(w => w.Text.Length + 1) + 64);
        for (var i = 0; i < _written.Count; i++)
        {
            if (i > 0) result.Append(',');
            result.Append(_written[i].Text);
        }

        return result.Append("]}").ToString();
    }
}
