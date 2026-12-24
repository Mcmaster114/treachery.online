// Plays bot-only games with a candidate bot in some seats and BasicBot in the rest, and reports how the candidate fares.
// Each seat's share of a win is 1 / number of winners; with k of n seats the candidate's expected share is k / n.
// Usage: dotnet run -c Release --project Bots/BotArena -- [games] [ruleset] [turns] [candidateSeats] [players] [seed]

using System.Diagnostics;
using Treachery.Bots;
using Treachery.Shared;
using Treachery.Shared.Model;

var games = args.Length > 0 ? int.Parse(args[0]) : 200;
var ruleset = args.Length > 1 ? Enum.Parse<Ruleset>(args[1]) : Ruleset.AllExpansionsAdvancedGame;
var turns = args.Length > 2 ? int.Parse(args[2]) : 10;
var candidateSeats = args.Length > 3 ? int.Parse(args[3]) : 3;
var players = args.Length > 4 ? int.Parse(args[4]) : 6;
var seed = args.Length > 5 ? int.Parse(args[5]) : 7919;
// Games come in groups with the same seed and factions, in which the candidate gets every seat equally often: with 3 of 6 seats a
// group is two games with the seats swapped. That cancels how strong the factions are, so groups are what the error bars are based on.
var groupSize = players / (int)System.Numerics.BigInteger.GreatestCommonDivisor(players, candidateSeats);
games = (games + groupSize - 1) / groupSize * groupSize;

// ARENA_CANDIDATE / ARENA_BASELINE: "basic", or "stronger" with an optional ":feature,feature" list (default: StrongerBot's defaults),
// optionally followed by "|Parameter=+n;Parameter=*x" changes to the bot parameters of every faction.
var candidateSpec = Environment.GetEnvironmentVariable("ARENA_CANDIDATE") ?? "stronger";
var baselineSpec = Environment.GetEnvironmentVariable("ARENA_BASELINE") ?? "basic";
Console.WriteLine($"Candidate: {candidateSpec}; baseline: {baselineSpec}");

BasicBot.LogErrorsToConsole = false;
var traces = new System.Collections.Concurrent.ConcurrentDictionary<string, int>();
StrongerBot.Trace = note => traces.AddOrUpdate(note.Length > 160 ? note[..160] : note, 1, (_, n) => n + 1);
BasicBot.CaptureGameStateOnInvalidDecision = false;
Message.DefaultDescriber = DefaultSkin.Default;

var rules = Game.RulesetDefinition[ruleset].ToList();
rules.Add(Rule.FillWithBots);
var factions = EstablishPlayers.AvailableFactions(rules).ToList();

var lockObj = new object();
double candidateShare = 0, expectedShare = 0;
int played = 0, aborted = 0, candidateInvalid = 0, basicInvalid = 0, candidateErrors = 0, basicErrors = 0;
var byFaction = new Dictionary<Faction, (double Share, int Seats)>();
var byFactionBasic = new Dictionary<Faction, (double Share, int Seats)>();
var methods = new Dictionary<WinMethod, int>();
var endTurns = new Dictionary<int, int>();
var winnerCounts = new Dictionary<int, int>();
var gameShares = Enumerable.Repeat(double.NaN, games).ToArray();
var stopwatch = Stopwatch.StartNew();

Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, i =>
{
    var random = new Random(HashCode.Combine(i / groupSize, seed));
    var game = new Game();
    new EstablishPlayers(game, Faction.None)
    {
        Players = [],
        Seed = random.Next(),
        Time = DateTime.Now,
        Settings = new GameSettings
        {
            InitialRules = rules.ToList(),
            AllowedFactionsInPlay = factions.OrderBy(_ => random.Next()).Take(players).ToList(),
            MaximumTurns = turns,
            NumberOfPlayers = players
        }
    }.Execute(false, true);

    var shuffled = game.Players.OrderBy(_ => random.Next()).ToList();
    var candidates = Enumerable.Range(0, candidateSeats).Select(c => shuffled[(i % groupSize * candidateSeats + c) % players]).ToHashSet();
    var bots = game.Players.ToDictionary(p => p, p => candidates.Contains(p) ? CreateBot(game, p, candidateSpec) : CreateBot(game, p, baselineSpec));

    var maxEvents = 60 * players * (turns + 2);
    while (game.CurrentPhase != Phase.GameEnded && game.History.Count < maxEvents)
        if (!PerformBotEvent(game, bots)) break;

    lock (lockObj)
    {
        foreach (var (p, bot) in bots)
        {
            var invalid = bot.DrainInvalidDecisions().Count;
            if (candidates.Contains(p)) { candidateInvalid += invalid; candidateErrors += bot.ExceptionCount; }
            else { basicInvalid += invalid; basicErrors += bot.ExceptionCount; }
        }

        if (game.CurrentPhase != Phase.GameEnded || game.Winners.Count == 0)
        {
            if (aborted++ == 0 && Environment.GetEnvironmentVariable("ARENA_DUMP") is { } dump)
                File.WriteAllLines(dump, bots.Values.SelectMany(b => b.DrainInvalidDecisions()).Select(d => d with { GameState = "" }).Select(d => d.ToString()).Concat(game.History.TakeLast(40).Select(e => $"{e.GetType().Name} {e.Initiator} {e.GetMessage()?.ToString(DefaultSkin.Default)}")
                    .Prepend($"Phase {game.CurrentPhase}, turn {game.CurrentTurn}, events {game.History.Count}")));
            return;
        }
        played++;
        gameShares[i] = game.Players.Where(candidates.Contains).Sum(p => game.Winners.Contains(p) ? 1.0 / game.Winners.Count : 0);
        expectedShare += (double)candidateSeats / players;
        methods[game.WinMethod] = methods.GetValueOrDefault(game.WinMethod) + 1;
        endTurns[game.CurrentTurn] = endTurns.GetValueOrDefault(game.CurrentTurn) + 1;
        winnerCounts[game.Winners.Count] = winnerCounts.GetValueOrDefault(game.Winners.Count) + 1;
        foreach (var p in game.Players)
        {
            var share = game.Winners.Contains(p) ? 1.0 / game.Winners.Count : 0;
            var table = candidates.Contains(p) ? byFaction : byFactionBasic;
            var (s, n) = table.GetValueOrDefault(p.Faction);
            table[p.Faction] = (s + share, n + 1);
            if (candidates.Contains(p)) candidateShare += share;
        }
    }
});

var seconds = stopwatch.Elapsed.TotalSeconds;
var perSeatCandidate = candidateShare / Math.Max(1, played * candidateSeats);
var perSeatBasic = (played - candidateShare) / Math.Max(1, played * (players - candidateSeats));
// Standard error of the candidate's win rate per seat, from the spread between complete groups of games.
var groups = gameShares.Chunk(groupSize).Where(g => !g.Any(double.IsNaN)).Select(g => g.Average() / candidateSeats).ToList();
var mean = groups.DefaultIfEmpty(0).Average();
var sePerSeat = groups.Count < 2 ? double.NaN : Math.Sqrt(groups.Sum(g => (g - mean) * (g - mean)) / (groups.Count - 1) / groups.Count);
// Every point the candidate's seats gain, the other seats lose, so the gap between them moves by this factor.
var gapFactor = 1 + (double)candidateSeats / (players - candidateSeats);
var gap = (perSeatCandidate - perSeatBasic) * 100;
Console.WriteLine($"{ruleset}, {players} players, {turns} turns, {candidateSeats} candidate seats: {played} games ({aborted} aborted) in {seconds:F0}s");
Console.WriteLine($"Win rate per seat: candidate {perSeatCandidate:P2} vs baseline {perSeatBasic:P2}; gap {gap:+0.00;-0.00} ± {200 * sePerSeat * gapFactor:F2} points (2σ), z = {(perSeatCandidate - 1.0 / players) / sePerSeat:+0.0;-0.0}");
Console.WriteLine($"Candidate share of wins: {candidateShare / Math.Max(1, played):P1} (expected {expectedShare / Math.Max(1, played):P1})");
Console.WriteLine($"Invalid decisions: candidate {candidateInvalid}, basic {basicInvalid}; exceptions: candidate {candidateErrors}, basic {basicErrors}");
Console.WriteLine($"Forfeit deals: {DealCheck.Accepted} accepted; battles under them: {DealCheck.Battles}, plans breaking them: {DealCheck.Broken}");
Console.WriteLine("Win methods: " + string.Join(", ", methods.OrderByDescending(m => m.Value).Select(m => $"{m.Key} {m.Value}")));
Console.WriteLine("Game ended on turn: " + string.Join(", ", endTurns.OrderBy(t => t.Key).Select(t => $"{t.Key}: {t.Value}")) +
                  "; winners per game: " + string.Join(", ", winnerCounts.OrderBy(t => t.Key).Select(t => $"{t.Key}: {t.Value}")));
foreach (var (note, count) in traces.OrderByDescending(t => t.Value).Take(8)) Console.WriteLine($"Trace x{count}: {note}");
Console.WriteLine("By faction (candidate vs basic win rate per seat):");
foreach (var f in byFaction.Keys.Union(byFactionBasic.Keys).OrderBy(f => f.ToString()))
{
    var (cs, cn) = byFaction.GetValueOrDefault(f);
    var (bs, bn) = byFactionBasic.GetValueOrDefault(f);
    Console.WriteLine($"  {f,-8} {(cn > 0 ? cs / cn : 0),6:P0} ({cn,4})  vs {(bn > 0 ? bs / bn : 0),6:P0} ({bn,4})");
}

static BasicBot CreateBot(Game game, Player player, string spec)
{
    var parts = spec.Split('|', 2);
    var parameters = BotParameters.GetDefaultParameters(player.Faction);
    if (parts.Length > 1)
        foreach (var change in parts[1].Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var (name, op) = (change.Split('=')[0], change.Split('=')[1]);
            var property = typeof(BotParameters).GetProperty(name) ?? throw new ArgumentException($"No parameter {name}");
            var current = Convert.ToDouble(property.GetValue(parameters));
            var amount = double.Parse(op[1..], System.Globalization.CultureInfo.InvariantCulture);
            var value = op[0] switch { '+' => current + amount, '-' => current - amount, '*' => current * amount, '=' => amount, _ => throw new ArgumentException(op) };
            property.SetValue(parameters, Convert.ChangeType(property.PropertyType == typeof(int) ? Math.Round(value) : value, property.PropertyType));
        }

    var kind = parts[0].Split(':', 2);
    return kind[0] switch
    {
        "basic" => new BasicBot(game, player, parameters),
        "stronger" => new StrongerBot(game, player, parameters, kind.Length > 1 ? kind[1].Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet() : null),
        // Any other bot class in this program, for trying out ideas.
        var name when Type.GetType(name) is { } type && type.IsSubclassOf(typeof(StrongerBot)) => (BasicBot)Activator.CreateInstance(type, game, player, parameters,
            kind.Length > 1 ? kind[1].Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet() : null)!,
        _ => throw new ArgumentException($"Unknown bot {spec}")
    };
}

static bool PerformBotEvent(Game game, Dictionary<Player, BasicBot> bots)
{
    var events = game.Players.ToDictionary(p => p, p => game.GetApplicableEvents(p, true));
    foreach (var stage in new Func<BasicBot, List<Type>, GameEvent?>[]
             {
                 (b, e) => b.DetermineHighestPriorityInPhaseAction(e),
                 (b, e) => b.DetermineHighPriorityInPhaseAction(e),
                 (b, e) => b.DetermineMiddlePriorityInPhaseAction(e),
                 (b, e) => b.DetermineLowPriorityInPhaseAction(e),
                 (b, e) => b.DetermineEndPhaseAction(e)
             })
    {
        foreach (var player in game.Players)
        {
            var evt = stage(bots[player], events[player]);
            if (evt == null) continue;
            evt.Time = DateTime.Now;
            if (evt is Battle plan) DealCheck.Record(game, plan);
            if (evt is DealAccepted { Type: DealType.ForfeitBattle }) Interlocked.Increment(ref DealCheck.Accepted);
            evt.Execute(false, true);
            return true;
        }
    }

    return false;
}

static class DealCheck
{
    public static int Accepted, Battles, Broken;

    public static void Record(Game game, Battle plan)
    {
        var battle = game.CurrentBattle;
        var opponent = battle?.OpponentOf(plan.Initiator);
        if (battle == null || opponent == null) return;
        var deal = game.Deals.FirstOrDefault(d => d.Type == DealType.ForfeitBattle && d.GetParameter1<Territory>(game) == battle.Territory &&
            (d.BoundFaction == plan.Initiator || d.ConsumingFaction == plan.Initiator) &&
            (d.BoundFaction == opponent.Faction || d.ConsumingFaction == opponent.Faction));
        if (deal == null) return;
        Interlocked.Increment(ref Battles);
        var forfeits = deal.ForfeitBattleLoser() == plan.Initiator;
        var broken = plan.Weapon != null || plan.Defense != null ||
                     (forfeits && (plan.Forces + plan.ForcesAtHalfStrength + plan.SpecialForces + plan.SpecialForcesAtHalfStrength > 0 || plan.Messiah));
        if (broken) Interlocked.Increment(ref Broken);
    }
}
