using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Treachery.Client.GenericComponents;
using Treachery.Shared;
using Treachery.Shared.Model;

namespace Treachery.Client.Test;

[TestClass]
public sealed class MapPickTests
{
    private readonly BunitContext _context = new();
    private readonly Map _map = new();
    private Client _client = null!;
    private Location? _chosen;

    [TestInitialize]
    public void Setup()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _client = new Client(_context.Services.BuildServiceProvider().GetRequiredService<NavigationManager>(), new Browser(_context.JSInterop.JSRuntime)) { CurrentSkin = DefaultSkin.Default };
        _context.Services.AddSingleton<IGameService>(_client);
        _context.Services.AddScoped<Browser>();
    }

    [TestCleanup]
    public async Task Cleanup()
    {
        await _context.DisposeAsync();
        await _client.DisposeAsync();
    }

    [TestMethod]
    public void ChoosesTheLocationTappedOnTheMap()
    {
        var list = Render(_map.Arrakeen, _map.Carthag);

        list.Find(".map-pick-button").Click();
        Assert.IsNotNull(_client.MapPick);
        Tap(_map.Carthag);

        Assert.AreEqual(_map.Carthag, _chosen);
        Assert.IsNull(_client.MapPick);
    }

    [TestMethod]
    public void KeepsWaitingAfterATapOnSomethingElse()
    {
        var list = Render(_map.Arrakeen, _map.Carthag);

        list.Find(".map-pick-button").Click();
        Tap(_map.TueksSietch);

        Assert.AreEqual(_map.Arrakeen, _chosen, "Still the one that was chosen in the list.");
        Assert.IsTrue(_client.MapPick!.Missed);
    }

    [TestMethod]
    public void AnySectorWillDoWhenOnlyOneOfTheTerritoryCanBeChosen()
    {
        var sectors = _map.FalseWallSouth.Locations.ToArray();
        var one = Render(_map.Arrakeen, sectors[0]);
        one.Find(".map-pick-button").Click();
        Tap(sectors[1]);
        Assert.AreEqual(sectors[0], _chosen);

        var both = Render(_map.Arrakeen, sectors[0], sectors[1]);
        both.Find(".map-pick-button").Click();
        Tap(sectors[1]);
        Assert.AreEqual(sectors[1], _chosen);
    }

    [TestMethod]
    public async Task StopsWaitingWhenTheChoiceIsGone()
    {
        var list = Render(_map.Arrakeen, _map.Carthag);
        list.Find(".map-pick-button").Click();

        await _context.DisposeComponentsAsync();

        Assert.IsNull(_client.MapPick);
    }

    [TestMethod]
    public void IsNotOfferedForOtherLists()
    {
        var list = _context.Render<SelectComponent<string>>(p => p.Add(x => x.ButtonHint, ClickHintButton.Lmb).Add(x => x.Values, ["a", "b"]));

        Assert.IsEmpty(list.FindAll(".map-pick-button"));
    }

    [TestMethod]
    public void IsNotOfferedWhenNothingToChooseIsOnThePlanet()
    {
        var homeworlds = _map.Locations(true).Where(l => l.Territory.IsHomeworld).ToArray();

        Assert.IsNotEmpty(homeworlds);
        Assert.IsEmpty(Render(homeworlds).FindAll(".map-pick-button"));
        Assert.HasCount(1, Render([.. homeworlds, _map.Arrakeen]).FindAll(".map-pick-button"));
    }

    private void Tap(Location location) => _context.Renderer.Dispatcher.InvokeAsync(() => _client.LocationClick(new LocationEventArgs { Location = location })).GetAwaiter().GetResult();

    private IRenderedComponent<SelectComponent<Location>> Render(params Location[] values) => _context.Render<SelectComponent<Location>>(p => p
        .Add(x => x.ButtonHint, ClickHintButton.Lmb)
        .Add(x => x.Values, values)
        .Add(x => x.ValueChanged, (Location l) => _chosen = l));
}
