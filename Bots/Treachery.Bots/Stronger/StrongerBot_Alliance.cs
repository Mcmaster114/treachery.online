/*
 * Copyright (C) 2020-2025 Ronald Ossendrijver (admin@treachery.online)
 * This program is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of the License, or (at your option) any later version. This
 * program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public License for more details. You should have
 * received a copy of the GNU General Public License along with this program. If not, see <http://www.gnu.org/licenses/>.
 */

namespace Treachery.Bots;

public partial class StrongerBot
{
    /// <summary>How often each faction wins compared to an average faction, measured over 3000 bot games in BotArena (all expansions, 6 players).</summary>
    private static float FactionStrength(Faction faction) => faction switch
    {
        Faction.Orange => 1.9f,
        Faction.Grey => 1.75f,
        Faction.Black => 1.3f,
        Faction.Yellow => 1.15f,
        Faction.Green => 1.0f,
        Faction.Blue => 1.0f,
        Faction.Purple => 0.9f,
        Faction.Red => 0.7f,
        Faction.Brown => 0.7f,
        Faction.Cyan => 0.6f,
        Faction.Pink => 0.55f,
        Faction.Crimson => 0.65f,
        Faction.White => 0.55f,
        _ => 1
    };

    /// <summary>Four out of five games are won by an alliance, so an ally is judged by its faction as well as its position.
    /// The strengths come from games between bots, so they never count against a human player.</summary>
    protected override int PlayerStanding(Player p)
    {
        var standing = base.PlayerStanding(p);
        if (!Uses("ally-strong")) return standing;
        var strength = FactionStrength(p.Faction);
        return (int)(standing * (Game.IsBot(p) ? strength : Math.Max(1, strength)));
    }
}
