using Bunit;
using NSubstitute;
using Treachery.Client.GameEventComponents;
using Treachery.Shared;

namespace Treachery.Test;

[TestClass]
[DoNotParallelize]
public sealed class EstablishPlayersComponentTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CurrentVersionSettingsSubmitTheSelectedHouseRule(bool drawLast)
    {
        using var test = new ComponentTestContext(faction: Faction.None);
        EstablishPlayers? submitted = null;
        test.Client.RequestGameEvent(Arg.Do<EstablishPlayers>(value => submitted = value))
            .Returns(Task.FromResult<string?>(null));

        var component = test.RenderContext.Render<EstablishPlayersComponent>();
        if (drawLast)
        {
            var advancedOptions = component.FindAll("label")
                .Single(label => label.TextContent.Trim() == "Change advanced options");
            component.Find($"input[id='{advancedOptions.GetAttribute("for")}']").Change(true);

            var houseRule = component.FindAll("label")
                .Single(label => label.TextContent.Contains("draw their initial traitors after the other factions choose"));
            component.Find($"input[id='{houseRule.GetAttribute("for")}']").Change(true);
        }
        component.FindAll("button").Single(button => button.TextContent.Trim() == "Start game").Click();

        Assert.IsNotNull(submitted);
        Assert.AreEqual(Game.LatestVersion, submitted.Game.Version);
        Assert.AreEqual(Faction.None, submitted.Initiator);
        Assert.AreEqual(6, submitted.Settings.NumberOfPlayers);
        Assert.AreEqual(10, submitted.Settings.MaximumTurns);
        Assert.IsGreaterThanOrEqualTo(6, submitted.Settings.AllowedFactionsInPlay.Count);
        Assert.AreEqual(drawLast, submitted.Settings.InitialRules.Contains(Rule.HarkonnenDrawsTraitorsLast));
        Assert.IsNull(submitted.Validate());
    }

    [TestMethod]
    public void ChoosingARulesetSelectsItsFactions()
    {
        using var test = new ComponentTestContext(faction: Faction.None);
        EstablishPlayers? submitted = null;
        test.Client.RequestGameEvent(Arg.Do<EstablishPlayers>(value => submitted = value)).Returns(Task.FromResult<string?>(null));
        Faction[] original = [Faction.Green, Faction.Black, Faction.Yellow, Faction.Red, Faction.Orange, Faction.Blue];
        var component = test.RenderContext.Render<EstablishPlayersComponent>();

        Start();
        CollectionAssert.AreEquivalent(original, submitted!.Settings.AllowedFactionsInPlay);
        Choose("All Expansions - Advanced");
        CollectionAssert.AreEquivalent(EstablishPlayers.AvailableFactions().ToList(), submitted.Settings.AllowedFactionsInPlay);
        submitted.Settings.NumberOfPlayers = 10;
        Choose("Ixians & Tleilaxu Expansion - Basic");
        CollectionAssert.AreEquivalent(original.Concat([Faction.Grey, Faction.Purple]).ToList(), submitted.Settings.AllowedFactionsInPlay);
        Assert.AreEqual(8, submitted.Settings.NumberOfPlayers);
        Choose("Standard Dune - Basic");
        CollectionAssert.AreEquivalent(original, submitted.Settings.AllowedFactionsInPlay);
        Assert.IsNull(submitted.Validate());

        void Start() => component.FindAll("button").Single(button => button.TextContent.Trim() == "Start game").Click();

        void Choose(string ruleset)
        {
            var option = component.FindAll(".setup-ruleset option").Single(o => o.TextContent.Trim() == ruleset);
            component.Find(".setup-ruleset select").Change(option.GetAttribute("value"));
            Start();
        }
    }
}
