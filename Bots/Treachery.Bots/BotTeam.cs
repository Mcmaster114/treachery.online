/*
 * Copyright (C) 2020-2025 Ronald Ossendrijver (admin@treachery.online)
 * This program is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of the License, or (at your option) any later version. This
 * program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public License for more details. You should have
 * received a copy of the GNU General Public License along with this program. If not, see <http://www.gnu.org/licenses/>.
 */

namespace Treachery.Bots;

/// <summary>
/// Plays all bots of a game that has no server to do so, one action at a time.
/// </summary>
/// <param name="create">Creates the bot that plays for a player.</param>
public class BotTeam(Func<Game, Player, BasicBot> create)
{
    private readonly Dictionary<Player, BasicBot> _bots = [];
    private Game? _game;

    /// <summary>The next action of any of the bots, or null if they are waiting for a human player.</summary>
    public GameEvent? NextAction(Game game)
    {
        // Undoing and loading replace the game and its players.
        if (_game != game) _bots.Clear();
        _game = game;

        var action = NextAction(game, _bots, create);

        var troubled = 0;
        foreach (var bot in _bots.Values)
            if (bot.DrainInvalidDecisions().Count > 0 || bot.ExceptionCount > 0) troubled++;

        if (action != null || troubled == 0) return action;

        // The bots are not waiting for a human: at least one of them wanted something that is not possible. The game would never go on,
        // so let plain bots decide this time, and start again with new ones after that.
        _bots.Clear();
        return NextAction(game, [], (g, p) => new BasicBot(g, p, BotParameters.GetDefaultParameters(p.Faction)));
    }

    private static GameEvent? NextAction(Game game, Dictionary<Player, BasicBot> bots, Func<Game, Player, BasicBot> create)
    {
        var players = Deck<Player>.Randomize(game.Players.Where(game.IsBot)).ToArray();
        var actions = players.ToDictionary(p => p, p => game.GetApplicableEvents(p, false));
        foreach (var select in new Func<BasicBot, List<Type>, GameEvent?>[]
                 {
                     (b, a) => b.DetermineHighestPriorityInPhaseAction(a),
                     (b, a) => b.DetermineHighPriorityInPhaseAction(a),
                     (b, a) => b.DetermineMiddlePriorityInPhaseAction(a),
                     (b, a) => b.DetermineLowPriorityInPhaseAction(a)
                 })
        foreach (var player in players)
        {
            if (!bots.TryGetValue(player, out var bot)) bots[player] = bot = create(game, player);
            if (select(bot, actions[player]) is { } action) return action;
        }

        return null;
    }
}
