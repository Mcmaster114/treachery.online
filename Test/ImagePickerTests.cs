using System.IO;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Treachery.Test;

[TestClass]
[DoNotParallelize]
public sealed class ImagePickerTests
{
    [TestMethod]
    public void OnlyTheChosenImageIsMarkedAndTheOthersAreDimmed()
    {
        var game = new Game();
        using var test = new ComponentTestContext(game, Faction.Grey);
        List<Faction> chosen = [];
        var picker = test.RenderContext.Render<SelectFromImageComponent<Faction>>(p => p
            .Add(c => c.Values, new[] { Faction.Green, Faction.Black, Faction.Yellow })
            .Add(c => c.Selected, chosen));

        AssertMarked(picker, [], dimmed: 0);

        picker.FindAll("img")[1].Click();
        picker.Render();

        Assert.AreEqual(Faction.Black, chosen.Single());
        AssertMarked(picker, [1], dimmed: 2);
    }

    /// <summary>An iPhone can draw an old and a new filter together, so a dimmed image stayed dark after it was selected.</summary>
    [TestMethod]
    public void DimmingAnImageDoesNotChangeItsFilter()
    {
        var css = File.ReadAllText(Path.Combine(ClientFolder(), "GenericComponents", "Image.razor.css"));
        css = Regex.Replace(css, @"/\*.*?\*/", "", RegexOptions.Singleline);
        var rules = Regex.Matches(css, @"\.darkened\s*\{([^}]*)\}");

        Assert.AreEqual(2, rules.Count);
        foreach (Match rule in rules) Assert.IsFalse(Regex.IsMatch(rule.Groups[1].Value, @"\bfilter\s*:"), rule.Value);
    }

    private static void AssertMarked(IRenderedComponent<SelectFromImageComponent<Faction>> picker, int[] selected, int dimmed)
    {
        var images = picker.FindAll("img").ToList();
        Assert.AreEqual(3, images.Count);
        CollectionAssert.AreEqual(selected, Enumerable.Range(0, 3).Where(i => images[i].ClassList.Contains("is-selected")).ToArray());
        Assert.AreEqual(dimmed, images.Count(i => i.ClassList.Contains("darkened")));
        Assert.IsFalse(images.Any(i => i.ClassList.Contains("is-selected") && i.ClassList.Contains("darkened")));
    }

    private static string ClientFolder([CallerFilePath] string thisFile = "") => Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "Client");
}
