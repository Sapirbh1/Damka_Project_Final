// Program.cs - the starting point of the server. The program runs from top to bottom:
//   Part 1 prepares the server, Part 2 sets up how requests are handled,
//   Part 3 defines the addresses (endpoints) the browser can call, Part 4 starts it.

using System.Text.Json.Serialization;
using CheckersProject.Data;
using CheckersProject.Game;
using CheckersProject.Models;
using Microsoft.Data.SqlClient;

// ==================== Part 1: prepare the server ====================

// The builder reads the settings (appsettings.json) and collects everything the server needs.
var builder = WebApplication.CreateBuilder(args);

// Register our two services. "Singleton" = create one object and share it with everyone.
// From now on, any endpoint that asks for a GameRepository or a ComputerPlayer receives it
// automatically. This is called Dependency Injection.
builder.Services.AddSingleton<GameRepository>();
builder.Services.AddSingleton<ComputerPlayer>();

// In JSON, write enum values as words ("PlayerWon") and not as numbers (1).
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// Build the actual web server.
var app = builder.Build();

// Create the database and its tables if this is the first run.
try
{
    await app.Services.GetRequiredService<GameRepository>().InitializeDatabaseAsync();
}
catch (SqlException ex)
{
    app.Logger.LogError(ex, "Could not prepare the database. Check the connection string in appsettings.json.");
}

// ==================== Part 2: middleware ====================
// Middleware = stations that every request passes through, in this order.

// Station 1: a safety net. If anything fails further on, the browser gets a clear JSON message.
app.Use(async (context, next) =>
{
    try
    {
        await next();                                  // continue to the next station
    }
    catch (BadHttpRequestException)
    {
        context.Response.StatusCode = 400;             // 400 = the request itself is wrong
        await context.Response.WriteAsJsonAsync(new { error = "The request was not valid." });
    }
    catch (SqlException ex)
    {
        app.Logger.LogError(ex, "Database error");
        context.Response.StatusCode = 500;             // 500 = something failed on the server
        await context.Response.WriteAsJsonAsync(new { error = "The database is not available. Restart the server and try again." });
    }
});

// Station 2: when the browser asks for "/", serve index.html.
app.UseDefaultFiles();

// Station 3: serve the files inside wwwroot (index.html, style.css, game.js).
app.UseStaticFiles();

// ==================== Part 3: endpoints ====================
// MapGet = the browser asks for data. MapPost = the browser sends data.

// The difficulty levels, for the start screen.
app.MapGet("/api/difficulties", async (GameRepository repository) =>
{
    return await repository.GetDifficultiesAsync();
});

// Start a new game.
app.MapPost("/api/games", async (NewGameRequest request, GameRepository repository) =>
{
    string name = (request.PlayerName ?? "").Trim();
    if (name.Length < 1 || name.Length > 30)
        return Results.BadRequest(new { error = "Please enter a name of 1 to 30 characters." });

    List<DifficultyLevel> levels = await repository.GetDifficultiesAsync();
    if (!levels.Any(level => level.Id == request.DifficultyId))
        return Results.BadRequest(new { error = "Please choose a difficulty level." });

    int gameId = await repository.CreateGameAsync(name, request.DifficultyId, Board.CreateStart());
    GameInfo game = (await repository.GetGameAsync(gameId))!;
    return Results.Ok(BuildState(game, await repository.GetHistoryAsync(gameId)));
});

// Load a game, to continue one that was not finished. {id} is taken from the address.
app.MapGet("/api/games/{id}", async (int id, GameRepository repository) =>
{
    GameInfo? game = await repository.GetGameAsync(id);
    if (game == null) return Results.NotFound(new { error = "Game not found." });
    return Results.Ok(BuildState(game, await repository.GetHistoryAsync(id)));
});

// The heart of the game: the player makes a move, and the computer answers.
app.MapPost("/api/moves", async (MoveRequest request, GameRepository repository, ComputerPlayer computer) =>
{
    // 1. Load the game from the database and make sure it can continue.
    GameInfo? game = await repository.GetGameAsync(request.GameId);
    if (game == null) return Results.NotFound(new { error = "Game not found." });
    if (game.Result != GameResult.InProgress) return Results.BadRequest(new { error = "This game is already over." });

    List<HistoryStep> history = await repository.GetHistoryAsync(request.GameId);
    int savedSteps = history.Count;

    // 2. Check the move. The server never trusts the browser, so it checks by itself.
    Board board = history[history.Count - 1].Board;
    Move? playerMove = CheckersRules.FindLegalMove(board, Side.Player, request.Path ?? []);
    if (playerMove == null) return Results.BadRequest(new { error = "This move is not legal." });

    // 3. Carry out the player's move and check whether it ended the game.
    AddStep(history, Side.Player, playerMove);
    game.Result = CheckersRules.GetResult(history, Side.Computer);

    // 4. If the game goes on, the computer thinks and answers.
    if (game.Result == GameResult.InProgress)
    {
        board = history[history.Count - 1].Board;
        Move computerMove = await computer.ChooseMoveAsync(board, game.Difficulty);
        AddStep(history, Side.Computer, computerMove);
        game.Result = CheckersRules.GetResult(history, Side.Player);
    }

    // 5. Save only the new steps (one or two) together.
    try
    {
        await repository.SaveTurnAsync(game.Id, history.Skip(savedSteps).ToList(), game.Result);
    }
    catch (SqlException ex) when (ex.Number == 2627)    // 2627 = breaks a UNIQUE rule
    {
        // The same turn was already saved, for example from a second browser tab.
        return Results.Conflict(new { error = "This turn was already played. Reload the game." });
    }

    // 6. Return the new board and the computer's move.
    return Results.Ok(BuildState(game, history));
});

// The player gives up: the computer wins.
app.MapPost("/api/games/{id}/resign", async (int id, GameRepository repository) =>
{
    GameInfo? game = await repository.GetGameAsync(id);
    if (game == null) return Results.NotFound(new { error = "Game not found." });
    if (game.Result != GameResult.InProgress) return Results.BadRequest(new { error = "This game is already over." });

    game.Result = GameResult.ComputerWon;
    await repository.SaveTurnAsync(id, [], game.Result);       // no new moves, only the result
    return Results.Ok(BuildState(game, await repository.GetHistoryAsync(id)));
});

// Every step of a finished game, for the step-by-step replay.
app.MapGet("/api/games/{id}/history", async (int id, GameRepository repository) =>
{
    GameInfo? game = await repository.GetGameAsync(id);
    if (game == null) return Results.NotFound(new { error = "Game not found." });
    if (game.Result == GameResult.InProgress) return Results.BadRequest(new { error = "The replay opens when the game is over." });

    List<HistoryStep> history = await repository.GetHistoryAsync(id);
    return Results.Ok(history.Select(step => new ReplayStep
    {
        MoveNumber = step.MoveNumber,
        PlayedBy = step.PlayedBy,
        Move = step.Move,
        Board = step.Board.ToNumbers()
    }));
});

// All the games of one player. The name arrives after "?", as in /api/games?player=Oz
app.MapGet("/api/games", async (string player, GameRepository repository) =>
{
    return await repository.GetGamesOfPlayerAsync(player.Trim());
});

// ==================== Part 4: start ====================

// Turn the server on. It keeps running and waiting for requests until we stop it.
app.Run();

// ==================== Helper functions ====================

// Carries out a move and adds it to the end of the history.
static void AddStep(List<HistoryStep> history, Side side, Move move)
{
    Board before = history[history.Count - 1].Board;
    history.Add(new HistoryStep
    {
        MoveNumber = history.Count,                    // step 0 is the opening position
        PlayedBy = side,
        Move = move,
        MovedKing = before[move.From.Row, move.From.Col]!.IsKing,
        Board = before.ApplyMove(move)
    });
}

// Collects everything the page needs into one object, which becomes JSON.
static GameState BuildState(GameInfo game, List<HistoryStep> history)
{
    HistoryStep last = history[history.Count - 1];
    bool playing = game.Result == GameResult.InProgress;
    return new GameState
    {
        GameId = game.Id,
        PlayerName = game.PlayerName,
        Difficulty = game.Difficulty.Name,
        Result = game.Result,
        MoveCount = last.MoveNumber,
        Board = last.Board.ToNumbers(),
        LegalMoves = playing ? CheckersRules.GetLegalMoves(last.Board, Side.Player) : [],
        ComputerMove = last.PlayedBy == Side.Computer ? last.Move : null
    };
}
