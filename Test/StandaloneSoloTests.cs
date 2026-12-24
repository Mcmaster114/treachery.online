using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using System.Text.Json;

namespace Treachery.Test;

[TestClass]
public sealed class StandaloneSoloTests
{
    private sealed class Navigation : NavigationManager
    {
        public Navigation() => Initialize("https://example.org/", "https://example.org/");
    }

    private sealed class Storage : IJSRuntime
    {
        internal GameInitInfo? Saved;
        private Shared.GameInfo? _summary;

        public ValueTask<T> InvokeAsync<T>(string identifier, System.Threading.CancellationToken token, object?[]? args)
            => Respond<T>(identifier, args);

        public ValueTask<T> InvokeAsync<T>(string identifier, object?[]? args) => Respond<T>(identifier, args);

        private ValueTask<T> Respond<T>(string identifier, object?[]? args)
        {
            switch (identifier)
            {
                case "soloStore.save":
                    Saved = JsonSerializer.Deserialize<GameInitInfo>(JsonSerializer.Serialize(args![0]));
                    _summary = JsonSerializer.Deserialize<Shared.GameInfo>(JsonSerializer.Serialize(args[1]));
                    break;
                case "soloStore.list":
                    return ValueTask.FromResult((T)(object)(_summary == null ? Array.Empty<Shared.GameInfo>() : new[] { _summary }));
                case "soloStore.read":
                    return ValueTask.FromResult((T)(object)Saved!);
            }
            return default;
        }
    }

    [TestMethod]
    public async Task LocalGameSurvivesRestartWithHostSeatBotsAndSpeed()
    {
        var storage = new Storage();
        await using var client = new Client.Client(new Navigation(), new Browser(storage)) { Standalone = true };
        client.RefreshHandler += () => { };
        await client.Start();
        Assert.IsTrue(client.IsConnected && client.LoggedIn);
        Assert.IsNull(await client.RequestCreateGame("Solo", ""));
        var rules = Game.RulesetDefinition[Ruleset.AllExpansionsAdvancedGame].ToList();
        rules.Add(Rule.FillWithBots);
        Assert.IsNull(await client.RequestSetBotSpeed(0));
        var setup = new EstablishPlayers(client.Game!, Faction.None)
        {
            Seed = 1729,
            Settings = new GameSettings
            {
                InitialRules = rules, MaximumTurns = 2, NumberOfPlayers = 6,
                AllowedFactionsInPlay = EstablishPlayers.AvailableFactions().ToList()
            }
        };
        Assert.IsNull(await client.RequestGameEvent(setup));
        Assert.IsNotNull(storage.Saved);
        Assert.IsNotNull(client.Player);
        Assert.AreEqual(5, client.Game!.NumberOfBots);
        var seat = client.Player.Seat;
        await client.ExitGame();
        Assert.AreEqual("Solo", client.OwnGames.Single().Name);
        await using var next = new Client.Client(new Navigation(), new Browser(storage)) { Standalone = true };
        next.RefreshHandler += () => { };
        await next.Start();
        Assert.IsNull(await next.RequestJoinGame(next.OwnGames.Single().GameId, "", seat));
        Assert.IsTrue(next.IsHost);
        Assert.AreEqual(seat, next.Player!.Seat);
        Assert.AreEqual(0, next.Game!.Participation.BotsSpeed);
        Assert.AreEqual(5, next.Game.NumberOfBots);
        Assert.IsFalse(next.PlayersNeedSeating);

        var game = next.Game;
        var human = next.Player;
        var helper = new BasicBot(game, human, BotParameters.GetDefaultParameters(human.Faction));
        int opponentTurns = 0;
        for (var i = 0; i < 25 && opponentTurns < 3; i++)
        {
            var action = next.NextLocalAction(game);
            if (action != null)
            {
                Assert.AreNotEqual(human.Faction, action.Initiator);
                Assert.IsNull(action.Validate());
                opponentTurns++;
            }
            else
            {
                var options = next.Actions;
                action = helper.DetermineHighestPriorityInPhaseAction(options)
                    ?? helper.DetermineHighPriorityInPhaseAction(options)
                    ?? helper.DetermineMiddlePriorityInPhaseAction(options)
                    ?? helper.DetermineLowPriorityInPhaseAction(options)
                    ?? helper.DetermineEndPhaseAction(options);
            }
            Assert.IsNotNull(action);
            Assert.IsNull(await next.RequestGameEvent(action));
        }
        Assert.AreEqual(3, opponentTurns);
        Assert.AreEqual(game.EventCount, GameState.Load(storage.Saved.GameState).Events.Count());
    }
}
