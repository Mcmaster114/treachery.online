using System.Diagnostics;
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
    private bool _opening;
    private readonly BotTeam _localBots = new((game, player) => new StrongerBot(game, player, BotParameters.GetDefaultParameters(player.Faction)));
    private readonly GameStateWriter _localSave = new();

    /// <summary>True until the saved games have first been read from the device, so the lobby does not report "no games" meanwhile.</summary>
    public bool OwnGamesLoading { get; private set; }

    private async Task StartLocal()
    {
        // Nobody collects these on the phone, and each would hold a copy of the whole game.
        BasicBot.CaptureGameStateOnInvalidDecision = false;
        Game.StandardBotName = "Bot";
        LoginInfo = new LoginInfo { UserId = LocalUser, PlayerName = "Player", UserName = "player" };
        ServerInfo = new ServerInfo { SoloPlayer = LoginInfo };
        OwnGamesLoading = true;
        await ListLocalGames();
    }

    private async Task ListLocalGames()
    {
        _localRevision++;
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
        if (_opening) return null;
        _opening = true;
        // Bots of a game that is still open have to wait, or they would play on while the other one loads.
        var revision = ++_localRevision;
        try
        {
            var error = await ReplaceLocal(name, state, skin, id, participation);
            if (error != null && revision == _localRevision) LetBotsPlay(revision);
            return error;
        }
        finally
        {
            _opening = false;
            await Browser.HideSoloProgress();
        }
    }

    private async Task<string?> ReplaceLocal(string name, string? state, string? skin, string? id, Participation? participation)
    {
        var game = new Game();
        if (!string.IsNullOrEmpty(state))
        {
            try
            {
                (var error, game) = await ReplayLocal(state, participation ?? new Participation());
                if (error != null || game == null) return error?.ToString(CurrentSkin) ?? "Invalid game file.";
            }
            catch (Exception) { return "Could not read this game file."; }
        }
        if (participation == null)
        {
            game.AddPlayer(LocalUser, "Player", game.Players.FirstOrDefault()?.Seat ?? -1);
            game.SetOrUnsetHost(LocalUser);
        }

        Game = game;
        GameId = id ?? Guid.NewGuid().ToString();
        if (id != null) _localSave.SetSaved(game);
        GameName = name;
        SoloSetup = true;
        ReseatRequested = false;
        if (!string.IsNullOrEmpty(skin)) await HandleSetSkin(skin);
        return await ChangeLocal(PerformPostEventTasks());
    }

    /// <summary>
    /// Opening a game replays all of its moves, which takes a phone seconds. A pause now and then lets the screen show how far it is.
    /// </summary>
    private async Task<(Message? Error, Game? Game)> ReplayLocal(string state, Participation participation)
    {
        await Browser.ShowSoloProgress(0);
        await Task.Delay(30);
        var saved = GameState.Load(state);
        var total = saved.Events.Count();
        var sincePause = Stopwatch.StartNew();
        return await Game.TryLoadInSteps(saved, participation, false, false, async done =>
        {
            if (sincePause.ElapsedMilliseconds < 50) return;
            await Browser.ShowSoloProgress(100 * done / total);
            await Task.Delay(1);
            sincePause.Restart();
        });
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
            await SaveLocal(game, new GameInitInfo { GameId = GameId, GameName = summary.Name, Participation = game.Participation }, summary);
        }
        await update;
        if (revision == _localRevision) LetBotsPlay(revision);
        return null;
    }

    private async Task SaveLocal(Game game, GameInitInfo info, GameInfo summary)
    {
        var (from, moves) = _localSave.GetChanges(game);
        try
        {
            try { await Browser.SaveSoloGame(info, summary, game.Version, from, moves); }
            catch (Exception) when (from > 0)
            {
                // Storage does not have the earlier moves this one adds to: an earlier version of the app saved this game as a whole, or an earlier save failed.
                _localSave.SetNothingSaved();
                (from, moves) = _localSave.GetChanges(game);
                await Browser.SaveSoloGame(info, summary, game.Version, from, moves);
            }
        }
        catch (Exception)
        {
            _localSave.SetNothingSaved();
            await WarnAboutStorage();
        }
    }

    private void LetBotsPlay(int revision)
    {
        if (InGame && Player != null && Game.Participation.BotsSpeed > 0) _ = PlayLocalBot(Game, revision);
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

    internal GameEvent? NextLocalAction(Game game) => _localBots.NextAction(game);
}
