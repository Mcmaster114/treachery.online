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
/// A BasicBot that picks stronger allies, takes more risks when one stronghold short of winning, trusts its leaders to survive a little more,
/// and deals in forfeited battles. Each change was tested against BasicBot in Bots/BotArena: the first three win more games there; deals don't
/// change how often bots win, but give a human player opponents to bargain with.
/// </summary>
public partial class StrongerBot(Game game, Player player, BotParameters param, IReadOnlySet<string>? features = null)
    : BasicBot(game, player, Tune(param, features ?? DefaultFeatures))
{
    /// <summary>The improvements in use by default. Pass another set to test them separately.</summary>
    public static readonly IReadOnlySet<string> DefaultFeatures = new HashSet<string> { "ally-strong", "go-bold", "trust-leader", "deals", "offer-forfeit" };

    private readonly IReadOnlySet<string> _features = features ?? DefaultFeatures;

    private bool Uses(string feature) => _features.Contains(feature);

    private static BotParameters Tune(BotParameters param, IReadOnlySet<string> features)
    {
        var result = param.Copy();
        if (features.Contains("trust-leader")) result.Battle_MimimumChanceToAssumeMyLeaderSurvives -= 0.2f;
        return result;
    }

    /// <summary>Receives notes about unexpected decisions, for testing.</summary>
    public static Action<string>? Trace { get; set; }
}
