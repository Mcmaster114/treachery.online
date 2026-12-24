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
    /// <summary>One more stronghold would let me (and my ally) win this turn.</summary>
    private bool OneStrongholdShortOfWinning =>
        !IAmWinning && Game.NumberOfVictoryPoints(Player, true) + 1 >= Game.ThresholdForWin(Player);

    /// <summary>The first step of every shipment decision, so additional high-priority shipments are considered right after it.</summary>
    protected override void DetermineShipment_PreventNormalWin(int maximumChallengedStrongholds, int extraForces, float riskAppetite, int minResourcesToKeep, int maxUnsupportedForces)
    {
        base.DetermineShipment_PreventNormalWin(maximumChallengedStrongholds, extraForces, riskAppetite, minResourcesToKeep, maxUnsupportedForces);

        if (DecidedShipment == null && Uses("go-bold") && OneStrongholdShortOfWinning)
            DetermineShipment_GoForTheWin(extraForces, riskAppetite + 5, maxUnsupportedForces);
    }

    /// <summary>Take an empty stronghold if there is one, else attack the one that is easiest to win, spending all spice if needed.</summary>
    protected virtual void DetermineShipment_GoForTheWin(int extraForces, float riskAppetite, int maxUnsupportedForces)
    {
        LogInfo("DetermineShipment_GoForTheWin()");

        DetermineShipment_TakeVacantStronghold(OpponentsToShipAndMove.Count() + extraForces, 0, 20);
        if (DecidedShipment != null) return;

        var attack = ValidShipmentLocations(false)
            .Where(l => (l.Territory.IsStronghold || Game.IsSpecialStronghold(l.Territory)) &&
                        Player.AnyForcesIn(l.Territory) == 0 &&
                        AllyDoesntBlock(l.Territory) &&
                        !StormWillProbablyHit(l) &&
                        !InStorm(l) &&
                        IDontHaveAdvisorsIn(l))
            .Select(l => ConstructAttack(l, extraForces, 0, Math.Max(20, maxUnsupportedForces)))
            .Where(a => a.HasForces && a.Opponent != null && !WinWasPredictedByMeThisTurn(a.Opponent.Faction) && a.ShortageForShipment <= riskAppetite)
            .LowestOrDefault(a => a.DialNeeded);

        if (attack != null) DoShipment(ShipmentDecision.AttackWeakStronghold, attack, true, true);
    }

    /// <summary>
    /// BasicBot cancels a shipment that would leave few forces on its homeworld, and then often ships nothing at all.
    /// Forces win games on the planet, not at home.
    /// </summary>
    protected override bool WillLeaveMyHomeDefenseless(int shippedAmountOfForces, int shippedAmountOfSpecialForces) =>
        !Uses("ship-all") && base.WillLeaveMyHomeDefenseless(shippedAmountOfForces, shippedAmountOfSpecialForces);
}
