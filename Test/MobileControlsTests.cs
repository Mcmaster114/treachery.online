namespace Treachery.Test;

[TestClass]
[DoNotParallelize]
public sealed class MobileControlsTests
{
    [TestMethod]
    public void SoloSetupFillsRemainingSeatsWithoutOpeningThemToHumans()
    {
        using var test = new ComponentTestContext(faction: Faction.None);
        test.Client.SoloSetup.Returns(true);
        EstablishPlayers? submitted = null;
        test.Client.RequestGameEvent(Arg.Do<EstablishPlayers>(value => submitted = value))
            .Returns(Task.FromResult<string?>(null));

        var setup = test.RenderContext.Render<EstablishPlayersComponent>();
        setup.FindAll(".setup-basics .arrow-down")[1].Click();
        StringAssert.Contains(setup.Find(".setup-players").TextContent, "You and 4 bots");
        setup.FindAll("button").Single(b => b.TextContent.Trim() == "Start game").Click();

        Assert.IsNotNull(submitted);
        Assert.AreEqual(5, submitted.Settings.NumberOfPlayers);
        Assert.IsFalse(submitted.Settings.AutoOpenEmptySeats);
        Assert.IsNull(submitted.Validate());
    }

    [TestMethod]
    public void PickerKeepsThreeDigitValuesWithinBounds()
    {
        using var test = new ComponentTestContext();
        var changes = new List<int>();
        var picker = test.RenderContext.Render<NumberPickerComponent>(p => p
            .Add(c => c.Min, 90).Add(c => c.Max, 105).Add(c => c.Value, 100)
            .Add(c => c.StepUp, 10).Add(c => c.StepDown, 10)
            .Add(c => c.OnChanged, changes.Add));

        picker.Find("button.arrow-up").Click();
        Assert.IsTrue(picker.Find(".arrow-up").HasAttribute("disabled"));
        Assert.AreEqual("105", picker.Find(".token-value").TextContent);
        picker.Find(".arrow-down").Click();
        picker.Find(".arrow-down").Click();
        Assert.IsTrue(picker.Find(".arrow-down").HasAttribute("disabled"));
        CollectionAssert.AreEqual(new[] { 105, 95, 90 }, changes);
    }

    [TestMethod]
    public void PhoneMenuClosesItsSubmenuWhenDismissed()
    {
        using var test = new ComponentTestContext();
        test.Client.InGame.Returns(true);
        var menu = test.RenderContext.Render<MenuComponent>();
        menu.Find(".phone-menu-toggle").Click();
        menu.Find("[aria-controls='menu-help-dropdown']").Click();
        Assert.IsNotNull(menu.Find("#menu-help-dropdown"));
        menu.Find(".phone-menu-toggle").Click();
        Assert.IsEmpty(menu.FindAll(".menu-dropdown:not([hidden])"));
        Assert.AreEqual("false", menu.Find(".phone-menu-toggle").GetAttribute("aria-expanded"));
    }
}
