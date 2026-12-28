/*
 * Copyright (C) 2020-2025 Ronald Ossendrijver (admin@treachery.online)
 * This program is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of the License, or (at your option) any later version. This
 * program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public License for more details. You should have
 * received a copy of the GNU General Public License along with this program. If not, see <http://www.gnu.org/licenses/>.
 */

using System.Reflection;
using Treachery.Shared;

namespace Treachery.Test;

[TestClass]
public class ShipmentTests
{
    [TestMethod]
    [DataRow(Faction.White, 3, 1)]
    [DataRow(Faction.White, -1, 0)]
    [DataRow(Faction.Black, 3, 0)]
    [DataRow(Faction.Black, 5, 0)]
    public void NoFieldShipmentOnlyAddsSpecialForceForRichese(Faction faction, int noFieldValue, int expected)
    {
        Assert.AreEqual(expected, Shipment.DefaultNoFieldSpecialForceAmount(faction, noFieldValue));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void TheTurnContinuesAfterTheExtraShipmentOfTheGuild(bool isLastToAct)
    {
        var game = CreateGameWithMoveOfTheGuild();
        var next = game.ShipmentAndMoveSequence!.CurrentPlayer;
        foreach (var location in next.ForcesOnPlanet.Keys.ToList()) next.ForcesToReserves(location.Territory);
        var acted = (ICollection<Faction>)typeof(Game).GetProperty("HasActedOrPassed", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(game)!;
        acted.Clear();
        foreach (var player in game.Players.Where(p => p.Faction != Faction.Orange && (isLastToAct || p != next))) acted.Add(player.Faction);
        typeof(Game).GetProperty(nameof(Game.CurrentOrangeCunning))!.SetValue(game, new NexusPlayed(game, Faction.Orange));

        Execute(new Move(game, Faction.Orange) { Passed = true });
        Assert.AreEqual(Phase.OrangeShip, game.CurrentPhase);
        Assert.IsTrue(game.InOrangeCunningShipment);

        Execute(new Shipment(game, Faction.Orange) { Passed = true });
        Assert.IsFalse(game.InOrangeCunningShipment);
        Assert.IsNull(game.CurrentOrangeCunning);

        if (isLastToAct)
        {
            Assert.AreEqual(Phase.ShipmentAndMoveConcluded, game.CurrentPhase);
        }
        else
        {
            Assert.AreEqual(Phase.NonOrangeShip, game.CurrentPhase);
            Assert.AreEqual(next, game.ShipmentAndMoveSequence.CurrentPlayer);
            Assert.DoesNotContain(next.Faction, acted);

            Execute(new Shipment(game, next.Faction) { Passed = true });
            Assert.AreEqual(Phase.ShipmentAndMoveConcluded, game.CurrentPhase);
        }
    }

    private static Game CreateGameWithMoveOfTheGuild()
    {
        Message.DefaultDescriber = DefaultSkin.Default;
        var game = new Game();
        Execute(new EstablishPlayers(game, Faction.None)
        {
            Seed = 1729,
            Settings = new GameSettings
            {
                InitialRules = [.. Game.RulesetDefinition[Ruleset.AdvancedGame], Rule.FillWithBots],
                AllowedFactionsInPlay = [Faction.Orange, Faction.Black, Faction.Red, Faction.Green],
                MaximumTurns = 4,
                NumberOfPlayers = 4
            }
        });

        var bots = game.Players.ToDictionary(p => p, p => new BasicBot(game, p, BotParameters.GetDefaultParameters(p.Faction)));
        while (game.CurrentPhase != Phase.OrangeMove)
        {
            var gameEvent = new Func<BasicBot, List<Type>, GameEvent?>[]
            {
                (bot, actions) => bot.DetermineHighestPriorityInPhaseAction(actions),
                (bot, actions) => bot.DetermineHighPriorityInPhaseAction(actions),
                (bot, actions) => bot.DetermineMiddlePriorityInPhaseAction(actions),
                (bot, actions) => bot.DetermineLowPriorityInPhaseAction(actions),
                (bot, actions) => bot.DetermineEndPhaseAction(actions)
            }.SelectMany(_ => game.Players, (priority, player) => priority(bots[player], game.GetApplicableEvents(player, true))).First(e => e != null)!;
            gameEvent.Time = DateTimeOffset.UnixEpoch;
            Execute(gameEvent);
        }

        return game;
    }

    private static void Execute(GameEvent gameEvent) => Assert.IsNull(gameEvent.Execute(true, true)?.ToString(DefaultSkin.Default));
}
