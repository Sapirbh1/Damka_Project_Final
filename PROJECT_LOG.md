# Project log: Checkers vs. Computer

This file explains every folder and file in the project, records our decisions, and shows the current status.

## Status

| Step | What | Status |
|---|---|---|
| 1 | Empty project that shows Hello World! | Done |
| 2 | Models: piece, board, move | Done |
| 3 | Full checkers rules | Done |
| 4 | Computer player with three levels | Done |
| 5 | Database with five tables | Done |
| 6 | Web page: start, game, highlighted computer move | Done |
| 7 | Step-by-step replay | Done |
| 8 | First run with LocalDB on the student's computer | **To do** |

## How the course requirements are met

| Requirement | Where |
|---|---|
| Client-Server, not a Windows application | Browser (`wwwroot`) and server (all the C# files) talk over HTTP |
| Asynchronous client | `game.js`, function `callServer` (`fetch` with `await`) |
| Asynchronous server | `Program.cs`, every endpoint is `async` |
| Asynchronous database access | `GameRepository.cs` (`OpenAsync`, `ExecuteReaderAsync`, `ExecuteNonQueryAsync`, `ExecuteScalarAsync`) |
| 4-5 tables | Five: Players, DifficultyLevels, Games, Moves, BoardSnapshots |
| Step-by-step replay after the game | `/api/games/{id}/history` and the replay screen |
| Computer's last move in a special color | Orange. Class `computer-move` in `style.css` |

## The big picture

```
Browser (client)                  Server (C#)                              Database
index.html  what is on screen     Program.cs         receives requests     Players
style.css   how it looks    --->  CheckersRules.cs   checks the move  ---> DifficultyLevels
game.js     what it does    JSON  ComputerPlayer.cs  chooses an answer     Games
                            <---  GameRepository.cs  saves and loads  <--- Moves
                                  Models             shared data types     BoardSnapshots
```

**What happens in one turn:**

1. You click a piece and then a square. `game.js` collects the squares into a path.
2. `game.js` sends the path to `/api/moves` as JSON, without reloading the page.
3. `Program.cs` loads the game from the database through `GameRepository`.
4. `CheckersRules` checks that the move is legal. If not, the server answers with error 400.
5. `ComputerPlayer` chooses an answer with Min-Max.
6. `GameRepository` saves both moves and both boards in one transaction.
7. The server returns the new board as JSON. `game.js` draws it and paints the computer's move orange.

## Files

### Outside the project folder

**`CheckersProject.sln`** - the solution file, which Visual Studio opens. It points to the project.

**`README.md`** - a short introduction, shown on the GitHub page.

**`.gitignore`** - a list of files Git should not save, such as the `bin` and `obj` folders that every build creates again.

### `CheckersProject` folder - the project itself

**`Program.cs`** - the entry point of the server.
- *Why:* every request from the browser arrives here. It connects the other files, but the rules, the thinking and the SQL are elsewhere.
- *Inside:* registering the services, creating the database on the first run, middleware (a safety net for errors, then the files of the page), the endpoints, and two helpers: `AddStep` (carries out a move and adds it to the history) and `BuildState` (collects what the page needs).
- *Connects to:* everything. It uses `CheckersRules`, `ComputerPlayer`, `GameRepository` and the models.

| Endpoint | What it does |
|---|---|
| GET `/api/difficulties` | Lists the difficulty levels |
| POST `/api/games` | Starts a game |
| GET `/api/games?player=name` | Lists one player's games |
| GET `/api/games/{id}` | Loads a game, to continue it |
| POST `/api/moves` | Plays a move and returns the computer's answer |
| POST `/api/games/{id}/resign` | Gives up |
| GET `/api/games/{id}/history` | Returns every step of a finished game |

**`appsettings.json`** - settings of the server. The important one is the connection string `CheckersDb`, which says where the database is. `GameRepository` reads it.

**`appsettings.Development.json`** - extra settings used only while developing.

**`CheckersProject.csproj`** - the project's settings: .NET 9.0, and the package `Microsoft.Data.SqlClient`, which lets C# talk to SQL Server. Visual Studio downloads the package by itself on the first build.

**`Properties/launchSettings.json`** - tells Visual Studio to open `http://localhost:5261`, without HTTPS.

### `Models` folder - the data types

These classes describe *things*. All the other parts of the server use them, so they share one language.

**`Piece.cs`** - one piece.
- *Inside:* the enum `Side` (Player or Computer) and the class `Piece` (`Owner`, `IsKing`).
- *Connects to:* `Board` holds pieces, and `CheckersRules` asks each piece who owns it and whether it is a king.

**`Move.cs`** - one full move.
- *Inside:* `Position` (a row and a column) and `Move` (`Path` = the squares it passes through, `Captured` = the pieces it takes).
- *Why a path:* a multi-jump passes through several squares, so start and end alone are not enough.
- *Connects to:* created by `CheckersRules`, carried out by `Board`, saved by `GameRepository`, drawn by `game.js`.

**`Board.cs`** - the 8x8 board.
- *Inside:* `CreateStart` (opening position), `Clone` (copy), `ApplyMove` (returns a new board after a move), `ToText` and `FromText` (for the database), `ToNumbers` (for the browser).
- *Connects to:* `CheckersRules` reads it, and `ComputerPlayer` calls `ApplyMove` many thousands of times while thinking.

**`GameDtos.cs`** - envelopes that carry data and have no logic.
- *Inside:* what the browser sends (`NewGameRequest`, `MoveRequest`), what the server returns (`GameState`, `ReplayStep`, `GameSummary`), and what comes from the database (`GameResult`, `DifficultyLevel`, `GameInfo`, `HistoryStep`).
- *Connects to:* `Program.cs`, `GameRepository` and, as JSON, `game.js`.

### `Game` folder - the logic

**`CheckersRules.cs`** - the referee.
- *Why:* the rules live in one place, on the server, so changing the JavaScript cannot help anyone cheat.
- *Inside:* `GetLegalMoves` (all legal moves, with mandatory capture), `AddCaptures` (finds multi-jumps by recursion), `FindLegalMove` (checks the player's move), `GetResult` (win, loss or draw).
- *Connects to:* used by `Program.cs` to check moves and by `ComputerPlayer` to know what is possible.

**`ComputerPlayer.cs`** - the computer's brain.
- *Inside:* `ChooseMoveAsync` (the entry), `ChooseMove` (compares its own moves), `MinMax` (looks ahead, with Alpha-Beta pruning), `Evaluate` and `PositionBonus` (give a board a score).
- *Connects to:* receives its settings from the DifficultyLevels table, and uses `CheckersRules` and `Board`.

| Level | Moves ahead | Random moves | Alpha-Beta | Judges |
|---|---|---|---|---|
| Easy | 2 | 25% | No | Pieces and kings |
| Medium | 4 | None | Yes | Pieces and kings |
| Hard | 8 | None | Yes | Pieces, kings and position |

### `Data` folder - the database

**`GameRepository.cs`** - the only file that contains SQL.
- *Why:* if the database changes one day, only this file changes.
- *Inside:* `InitializeDatabaseAsync` (creates the database and tables on the first run), reading (`GetDifficultiesAsync`, `GetGameAsync`, `GetHistoryAsync`, `GetGamesOfPlayerAsync`) and writing (`CreateGameAsync`, `SaveTurnAsync`).
- *Connects to:* called by `Program.cs`, and reads the connection string from `appsettings.json`.

| Table | One row is | Linked to |
|---|---|---|
| Players | A player's name | |
| DifficultyLevels | The computer's settings for one level | |
| Games | A game: who, which level, when, result | Players, DifficultyLevels |
| Moves | One move in a game | Games |
| BoardSnapshots | The whole board after one move, as 64 characters | Games |

### `wwwroot` folder - the client

The files here are sent to the browser as they are. The C# files outside it never leave the server.

**`index.html`** - the structure of the page: three screens (start, game, replay), one shown at a time.

**`style.css`** - the look: colors, sizes and layout. The computer's special color is the variable `--computer-move`.

**`game.js`** - the behavior.
- *Inside:* `callServer` (every request goes through it), `drawBoard` (used by the game and the replay), `clickSquare` and `sendMove` (the player's turn), `openReplay` and `showStep` (the replay).
- *Connects to:* changes the elements of `index.html`, uses the class names of `style.css`, and calls the endpoints of `Program.cs`.

## Decisions

| Date | Decision | Why |
|---|---|---|
| 29.12.2026 | ASP.NET Core Minimal API | Taught in Lesson 7, short code, naturally asynchronous |
| 29.12.2026 | DifficultyLevels table instead of Statistics | A level can be changed in the database without touching the code |
| 30.12.2026 | Work directly on `main` | One Git > Pull brings every update |
| 30.12.2026 | American rules: kings move one square, regular pieces capture forward only | A clear, well-known standard. The rules are in one file, so they can be changed |
| 30.12.2026 | Draw after 40 king moves in a row without a capture (both sides together), or when a position appears 3 times | Prevents endless games |
| 30.12.2026 | Save the player's and the computer's moves together, after the computer answers | If something fails in the middle, no half turn is left in the database |
| 30.12.2026 | The database is created by the code | No manual setup, and it works on any computer with LocalDB |
| 30.12.2026 | The replay opens only after the game ends | This is what the guidelines ask for. "Give up" ends a game early |

## Tests so far

These ran on Linux with SQL Server 2022 and Chrome. The first run with LocalDB on Windows is still to be done.

- The number of possible positions 1 to 8 moves ahead matches the published numbers for American checkers (845,931 at 8 moves).
- Alpha-Beta gave the same score as plain Min-Max in all 830 comparisons.
- Computer against computer: Medium won 19 of 20 games against Easy, with 1 draw. Hard won 4 of 6 against Medium, with 2 draws.
- Full games in Chrome at every level, a four-piece jump, becoming a king, a draw, giving up, continuing a game, and a full replay.
- Wrong requests get a clear error, and sending the same turn twice saves it only once.
