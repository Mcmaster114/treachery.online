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
/// Keeps track of which moves of a game have been saved, for a game that is saved after every move.
/// Each save then costs as much as the moves that are new, however long the game is.
/// Moves are saved as they were played. The game later adds a portable antidote to the battle plan it was used in; loading does that again.
/// </summary>
public class GameStateWriter
{
    private readonly List<GameEvent> _saved = [];

    /// <summary>The texts of the moves that are not saved yet. They replace whatever was saved from move number <c>From</c> on.</summary>
    public (int From, string[] Added) GetChanges(Game g)
    {
        // Undo takes moves away and opening another game replaces them all, so keep only what is still the start of this game's history.
        var from = 0;
        while (from < _saved.Count && from < g.History.Count && ReferenceEquals(_saved[from], g.History[from])) from++;

        var added = g.History.Skip(from).ToArray();
        _saved.RemoveRange(from, _saved.Count - from);
        _saved.AddRange(added);
        return (from, added.Select(e => Utilities.Serialize<GameEvent>(e)).ToArray());
    }

    /// <summary>Call this when all moves of this game were just read from where they are saved.</summary>
    public void SetSaved(Game g)
    {
        _saved.Clear();
        _saved.AddRange(g.History);
    }

    /// <summary>Call this when saving went wrong: the next save has all moves.</summary>
    public void SetNothingSaved() => _saved.Clear();
}
