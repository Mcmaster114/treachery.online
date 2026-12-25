using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Treachery.Client.OtherComponents;

namespace Treachery.Client.Test;

[TestClass]
public sealed class RefreshBatchTests
{
    private readonly BunitContext _context = new();
    private Client _client = null!;

    [TestInitialize]
    public void Setup()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _client = new Client(_context.Services.BuildServiceProvider().GetRequiredService<NavigationManager>(), new Browser(_context.JSInterop.JSRuntime));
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
    [DataRow(false, 2, DisplayName = "Without the batch the inner component is drawn twice")]
    [DataRow(true, 1, DisplayName = "With the batch everything is drawn once")]
    public async Task DrawsEachComponentOncePerRefresh(bool batch, int expected)
    {
        if (batch) _context.Render<RefreshBatch>();
        var outer = _context.Render<Outer>();
        var inner = outer.FindComponent<Inner>();
        Assert.AreEqual(1, inner.Instance.Drawn);

        await _context.Renderer.Dispatcher.InvokeAsync(() => _client.Refresh());

        Assert.AreEqual(2, outer.Instance.Drawn);
        Assert.AreEqual(1 + expected, inner.Instance.Drawn);
        Assert.AreEqual("2", inner.Find("i").TextContent, "The inner component must show what the outer one passes now.");
    }

    [TestMethod]
    public async Task StillRefreshesWhenTheBatchIsGone()
    {
        _context.Render<RefreshBatch>();
        await _context.DisposeComponentsAsync();
        var outer = _context.Render<Outer>();

        await _context.Renderer.Dispatcher.InvokeAsync(() => _client.Refresh());

        Assert.AreEqual(2, outer.Instance.Drawn);
    }

    private abstract class Counting : ComponentBase
    {
        [Inject] public IGameService Client { get; set; } = null!;

        public int Drawn { get; private set; }

        protected override void OnInitialized() => Client.RefreshHandler += StateHasChanged;

        protected override void BuildRenderTree(RenderTreeBuilder builder) => Drawn++;
    }

    private sealed class Outer : Counting
    {
        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            base.BuildRenderTree(builder);
            builder.OpenComponent<Inner>(0);
            builder.AddComponentParameter(1, nameof(Inner.Number), Drawn);
            builder.CloseComponent();
        }
    }

    private sealed class Inner : Counting
    {
        [Parameter] public int Number { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            base.BuildRenderTree(builder);
            builder.OpenElement(0, "i");
            builder.AddContent(1, Number);
            builder.CloseElement();
        }
    }
}
