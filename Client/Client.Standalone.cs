using System.Linq;
using Treachery.Bots;

namespace Treachery.Client;

public partial class Client
{
#if STANDALONE_SOLO
    internal bool Standalone { get; init; } = true;
#else
    internal bool Standalone { get; init; }
#endif
    private const int LocalUser = 1;
    private int _localRevision;
    private bool _saveWarningShown;
    private readonly Dictionary<Player, BasicBot> _localBots = [];

    /// <summary>True until the saved games have first been read from the device, so the lobby does not report "no games" meanwhile.</summary>
    public bool OwnGamesLoading { get; private set; }

    private async Task StartLocal()
    {
        LoginInfo = new LoginInfo { UserId = LocalUser, PlayerName = "Player", UserName = "player" };
        ServerInfo = new ServerInfo { SoloPlayer = LoginInfo };
        OwnGamesLoading = true;
        await ListLocalGames();
    }

    private async Task ListLocalGames()
    {
        _localRevision++;
        _localBots.Clear();
        try { OwnGames = await Browser.ListSoloGames() ?? []; }
        catch (Exception) { await WarnAboutStorage(); }
        OwnGamesLoading = false;
        Refresh(nameof(ListLocalGames));
    }

    private async Task WarnAboutStorage()
    {
        if (_saveWarningShown) return;
        _saveWarningShown = true;
        await Browser.ShowSoloError("Device storage is unavailable. Use the File menu to save a copy before leaving the game.");
    }

    private async Task<string?> DeleteLocal(string id)
    {
        try { await Browser.RemoveSoloGame(id); }
        catch (Exception) { await WarnAboutStorage(); return "Could not delete game."; }
        await ListLocalGames();
        Refresh();
        return null;
    }

    private async Task<string?> ResumeLocal(string id)
    {
        GameInitInfo? saved;
        try { saved = await Browser.ReadSoloGame(id); }
        catch (Exception) { await WarnAboutStorage(); return "Could not read game."; }
        var error = saved == null ? "Save unavailable." :
            await OpenLocal(saved.GameName, saved.GameState, null, id, saved.Participation);
        if (error != null) await Browser.ShowSoloError(error);
        return error;
    }

    private async Task<string?> OpenLocal(string name, string? state, string? skin,
        string? id = null, Participation? participation = null)
    {
        var game = new Game();
        if (!string.IsNullOrEmpty(state))
        {
            try
            {
                var error = Game.TryLoad(GameState.Load(state), participation ?? new Participation(), false, false, out game);
                if (error != null || game == null) return error?.ToString(CurrentSkin) ?? "Invalid game file.";
            }
            catch (Exception) { return "Could not read this game file."; }
        }
        if (participation == null)
        {
            game.AddPlayer(LocalUser, "Player", game.Players.FirstOrDefault()?.Seat ?? -1);
            game.SetOrUnsetHost(LocalUser);
        }

        _localBots.Clear();
        Game = game;
        GameId = id ?? Guid.NewGuid().ToString();
        GameName = name;
        SoloSetup = true;
        ReseatRequested = false;
        if (!string.IsNullOrEmpty(skin)) await HandleSetSkin(skin);
        return await ChangeLocal(PerformPostEventTasks());
    }

    private async Task<string?> SubmitLocal(GameEvent action, bool host)
    {
        // The player's moves come from a tap. Let Blazor finish redrawing the tapped panel against the current game
        // first, as it does when a server applies the move: drawn against the next state, the panel's choices are gone.
        if (host) await Task.Yield();
        if (!InGame) return "Not in game";
        action.Initialize(Game);
        action.Time = DateTimeOffset.Now;
        var error = action.Execute(true, host);
        if (error != null) return error.ToString(CurrentSkin);
        if (action is EstablishPlayers)
            Game.Participation.SeatedPlayers[LocalUser] = Game.Players.First().Seat;
        return await ChangeLocal(PerformPostEventTasks());
    }

    private async Task<string?> ChangeLocal(Task update)
    {
        int revision = ++_localRevision;
        if (InGame && Game.EventCount > 0)
        {
            var game = Game;
            var info = GameInfo.FromGame(game);
            var summary = new GameInfo
            {
                GameId = GameId, Name = GameName ?? "Solo", LastActivity = DateTimeOffset.Now,
                HasDetails = true, Turn = info.Turn, MainPhase = info.MainPhase, Ruleset = info.Ruleset,
                SeatedPlayers = info.SeatedPlayers, FactionsInPlay = info.FactionsInPlay
            };
            var snapshot = new GameInitInfo
            {
                GameId = GameId, GameName = summary.Name, Participation = game.Participation,
                GameState = GameState.GetStateAsString(game)
            };
            try { await Browser.SaveSoloGame(snapshot, summary); }
            catch (Exception) { await WarnAboutStorage(); }
        }
        await update;
        if (revision == _localRevision && InGame && Player != null && Game.Participation.BotsSpeed > 0)
            _ = PlayLocalBot(Game, revision);
        return null;
    }

    private async Task PlayLocalBot(Game game, int revision)
    {
        // Yield between turns so the phone can repaint. A player action, undo, pause or exit
        // invalidates any previously scheduled bot decision.
        await Task.Delay(Math.Max(100, 1200 / game.Participation.BotsSpeed));
        if (revision != _localRevision || Game != game || PlayersNeedSeating) return;
        try
        {
            var action = NextLocalAction(game);
            if (action == null) return;
            var error = await SubmitLocal(action, false);
            if (error != null) await Browser.ShowSoloError(error);
        }
        catch (Exception ex)
        {
            Support.Log(ex.ToString());
            await Browser.ShowSoloError("A bot stopped. Resume the game to retry.");
        }
    }

    internal GameEvent? NextLocalAction(Game game)
    {
        var players = Deck<Player>.Randomize(game.Players.Where(game.IsBot)).ToArray();
        var actions = players.ToDictionary(p => p, p => game.GetApplicableEvents(p, false));
        foreach (var select in new Func<BasicBot, List<Type>, GameEvent?>[]
        {
            (b, a) => b.DetermineHighestPriorityInPhaseAction(a),
            (b, a) => b.DetermineHighPriorityInPhaseAction(a),
            (b, a) => b.DetermineMiddlePriorityInPhaseAction(a),
            (b, a) => b.DetermineLowPriorityInPhaseAction(a)
        })
        foreach (var player in players)
        {
            if (!_localBots.TryGetValue(player, out var bot))
                _localBots[player] = bot = new StrongerBot(game, player, BotParameters.GetDefaultParameters(player.Faction));
            if (select(bot, actions[player]) is { } action) return action;
        }
        return null;
    }
}
