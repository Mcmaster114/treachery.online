using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Sections;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Treachery.Client.OtherComponents;
using Treachery.Shared;
using Treachery.Shared.Model;

namespace Treachery.Client.Test;

[TestClass]
public sealed class MapContinueTests
{
    private const int LongerThanTheGuard = 550;

    private readonly BunitContext _context = new();
    private readonly IGameService _client = Substitute.For<IGameService>();
    private readonly Game _game = StartedGame();

    [TestInitialize]
    public void Setup()
    {
        _client.Game.Returns(_game);
        _client.CurrentSkin.Returns(DefaultSkin.Default);
        _client.IsHost.Returns(true);
        _client.Actions.Returns([typeof(EndPhase)]);
        _client.Status.Returns(GameStatus.DetermineStatus(_game, null, true));
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton(_client);
        _context.Services.AddScoped<Browser>();
    }

    [TestCleanup]
    public void Cleanup() => _context.Dispose();

    [TestMethod]
    public async Task ContinuesTheGameOncePerTap()
    {
        var page = Render(canEndPhase: true);
        await Task.Delay(LongerThanTheGuard);

        await page.Find("#bar .map-continue").ClickAsync();
        await page.Find("#bar .map-continue").ClickAsync();
        Assert.AreEqual(1, Continued(), "A double tap must not skip a phase.");

        await Task.Delay(LongerThanTheGuard);
        await page.Find("#bar .map-continue").ClickAsync();
        Assert.AreEqual(2, Continued());
    }

    [TestMethod]
    public async Task IgnoresATapThatWasMeantForWhatTheBarShowedJustBefore()
    {
        var page = Render(canEndPhase: true);

        await page.Find("#bar .map-continue").ClickAsync();

        Assert.AreEqual(0, Continued());
    }

    [TestMethod]
    [DataRow(0, 0, DisplayName = "Too quick: meant for the phase before")]
    [DataRow(LongerThanTheGuard, 1, DisplayName = "The first tap counts")]
    public async Task ContinuesTheNextPhaseAsWell(int delay, int expected)
    {
        var page = Render(canEndPhase: true);
        await Task.Delay(1500); // Until the component is fully initialized.
        var phase = _game.CurrentPhase;
        new EndPhase(_game, Faction.None) { Time = DateTime.Now }.Execute(false, true);
        Assert.AreNotEqual(phase, _game.CurrentPhase);
        await _context.Renderer.Dispatcher.InvokeAsync(() => _client.RefreshHandler += Raise.Event<Action>());

        await Task.Delay(delay);
        await page.Find("#bar .map-continue").ClickAsync();

        Assert.AreEqual(expected, Continued());
    }

    [TestMethod]
    public void IsOnlyThereWhenTheGameCanBeContinued()
    {
        Assert.IsEmpty(Render(canEndPhase: false).FindAll(".map-continue"));
    }

    [TestMethod]
    public async Task StopsContinuingAutomatically()
    {
        var page = Render(canEndPhase: true);
        await page.Find(".continue-split-auto").ClickAsync();

        await page.Find("#bar .map-continue.is-auto").ClickAsync();

        Assert.IsEmpty(page.FindAll(".is-auto"));
        Assert.AreEqual("Continue", page.Find("#bar .map-continue").TextContent);
        Assert.AreEqual(0, Continued());
    }

    [TestMethod]
    public void MentionsOnlyChoicesThatAreLostByContinuing()
    {
        Assert.AreEqual(0, GameStatusComponent.ChoicesLostByContinuing([typeof(EndPhase), typeof(DealOffered), typeof(Donated), typeof(Karma)]));
        Assert.AreEqual(2, GameStatusComponent.ChoicesLostByContinuing([typeof(EndPhase), typeof(CharityClaimed), typeof(DealOffered), typeof(Revival)]));
    }

    private int Continued() => _client.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(IGameService.RequestGameEvent));

    private IRenderedComponent<IComponent> Render(bool canEndPhase) => _context.Render(builder =>
    {
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "id", "bar");
        builder.OpenComponent<SectionOutlet>(2);
        builder.AddComponentParameter(3, nameof(SectionOutlet.SectionName), GameStatusComponent.MapContinueSection);
        builder.CloseComponent();
        builder.CloseElement();
        builder.OpenComponent<GameStatusComponent>(4);
        builder.AddComponentParameter(5, nameof(GameStatusComponent.CanEndPhase), canEndPhase);
        builder.CloseComponent();
    });

    private static Game StartedGame()
    {
        var game = new Game();
        new EstablishPlayers(game, Faction.None)
        {
            Players = [],
            Seed = 1,
            Time = DateTime.Now,
            Settings = new GameSettings
            {
                InitialRules = [.. Game.RulesetDefinition[Ruleset.BasicGame], Rule.FillWithBots],
                AllowedFactionsInPlay = [Faction.Green, Faction.Black, Faction.Yellow],
                MaximumTurns = 5,
                NumberOfPlayers = 3
            }
        }.Execute(false, true);
        return game;
    }
}
