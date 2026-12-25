using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Treachery.Client.OtherComponents;
using Treachery.Shared;
using Treachery.Shared.Model;

namespace Treachery.Client.Test;

[TestClass]
public sealed class TrackerTests
{
    private readonly BunitContext _context = new();
    private readonly IGameService _client = Substitute.For<IGameService>();

    [TestInitialize]
    public void Setup()
    {
        _client.CurrentSkin.Returns(DefaultSkin.Default);
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton(_client);
        _context.Services.AddScoped<Browser>();
    }

    [TestCleanup]
    public void Cleanup() => _context.Dispose();

    [TestMethod]
    public async Task StartsAnewWhenAGameWithOtherFactionsIsLoaded()
    {
        // The other game has been played before, so there are notes for it.
        _client.Game.Returns(StartedGame(2, Faction.Green, Faction.Blue, Faction.Red));
        _context.JSInterop.Setup<string?>("localStorage.getItem", "treachery.online;currentgame;2;trackerdata").SetResult(Utilities.Serialize(new GreenIntelligence(_client).ToString()));

        _client.Game.Returns(StartedGame(1, Faction.Green, Faction.Black, Faction.Yellow));
        var tracker = _context.Render<TrackerComponent>();
        CollectionAssert.AreEquivalent(new[] { "Atreides", "Harkonnen", "Fremen" }, Tabs());

        _client.Game.Returns(StartedGame(2, Faction.Green, Faction.Blue, Faction.Red));
        await _context.Renderer.Dispatcher.InvokeAsync(() => _client.RefreshHandler += Raise.Event<Action>());

        tracker.WaitForAssertion(() => CollectionAssert.AreEquivalent(new[] { "Atreides", "Bene Gesserit", "Emperor" }, Tabs()));
        Assert.AreNotEqual("Harkonnen", tracker.Find(".tracker-pane h3").TextContent);

        // The last two tabs are the card piles.
        string[] Tabs() => [.. tracker.FindAll(".tracker-tab:not(.tracker-tab-deck) .tracker-tab-label").Select(t => t.TextContent)];
    }

    private static Game StartedGame(int seed, params Faction[] factions)
    {
        var game = new Game();
        new EstablishPlayers(game, Faction.None)
        {
            Players = [],
            Seed = seed,
            Time = DateTime.Now,
            Settings = new GameSettings
            {
                InitialRules = [.. Game.RulesetDefinition[Ruleset.BasicGame], Rule.FillWithBots],
                AllowedFactionsInPlay = [.. factions],
                MaximumTurns = 5,
                NumberOfPlayers = factions.Length
            }
        }.Execute(false, true);
        return game;
    }
}
