// GameRepository.cs - the only file that talks to the database.
// All the other files ask this class to save or load, and never write SQL themselves.
//
// We use ADO.NET, .NET's basic way to work with a database. Every action has three parts:
//   1. SqlConnection - the "phone line" to the database.
//   2. SqlCommand    - the SQL sentence we say on that line.
//   3. The answer    - a SqlDataReader for reading rows, a single value, or nothing.
//
// Every call here is asynchronous (OpenAsync, ExecuteReaderAsync, ExecuteNonQueryAsync,
// ExecuteScalarAsync). While the database works, "await" frees the thread to serve others.
//
// "await using" closes the connection automatically at the end of the method, even after an error.
//
// SQL INJECTION: values never go straight into the SQL text. We send them as parameters
// (@name), so text typed by a user is always treated as data and never as a command.

using System.Data;
using CheckersProject.Models;
using Microsoft.Data.SqlClient;

namespace CheckersProject.Data;

public class GameRepository
{
    private readonly string connectionString;

    // ASP.NET passes in the configuration, which holds the contents of appsettings.json.
    public GameRepository(IConfiguration configuration)
    {
        connectionString = configuration.GetConnectionString("CheckersDb")
            ?? throw new InvalidOperationException("The CheckersDb connection string is missing in appsettings.json.");
    }

    // ==================== Creating the database ====================

    // Runs once, when the server starts. Creates the database and the five tables if they
    // do not exist yet. On later runs everything exists already, so nothing changes.
    public async Task InitializeDatabaseAsync()
    {
        // Our database may not exist yet, so we first connect to "master",
        // a database that every SQL Server has.
        var masterSettings = new SqlConnectionStringBuilder(connectionString);
        string databaseName = masterSettings.InitialCatalog;
        masterSettings.InitialCatalog = "master";

        await using (var master = new SqlConnection(masterSettings.ConnectionString))
        {
            await master.OpenAsync();
            await using var create = new SqlCommand(
                $"IF DB_ID(@name) IS NULL CREATE DATABASE [{databaseName}];", master);
            create.Parameters.AddWithValue("@name", databaseName);
            await create.ExecuteNonQueryAsync();
        }

        await using SqlConnection connection = await OpenConnectionAsync();
        await using var command = new SqlCommand(CreateTablesSql, connection);
        await command.ExecuteNonQueryAsync();
    }

    // PRIMARY KEY = the column that identifies a row.
    // IDENTITY    = the database gives the numbers 1, 2, 3... by itself.
    // REFERENCES  = a foreign key: the value must exist in the other table.
    // UNIQUE      = the same value (or combination of values) cannot appear twice.
    private const string CreateTablesSql = """
        IF OBJECT_ID('Players') IS NULL
        CREATE TABLE Players (
            Id        INT IDENTITY PRIMARY KEY,
            Username  NVARCHAR(30) NOT NULL UNIQUE
        );

        IF OBJECT_ID('DifficultyLevels') IS NULL
        BEGIN
            CREATE TABLE DifficultyLevels (
                Id                     INT PRIMARY KEY,
                Name                   NVARCHAR(20)  NOT NULL UNIQUE,
                Description            NVARCHAR(200) NOT NULL,
                SearchDepth            INT NOT NULL,
                RandomMovePercent      INT NOT NULL,
                UseAlphaBeta           BIT NOT NULL,
                UseAdvancedEvaluation  BIT NOT NULL
            );

            INSERT INTO DifficultyLevels VALUES
                (1, 'Easy',   'Looks 2 moves ahead and sometimes plays a random move.', 2, 25, 0, 0),
                (2, 'Medium', 'Looks 4 moves ahead.',                                   4,  0, 1, 0),
                (3, 'Hard',   'Looks 8 moves ahead and also judges the position.',      8,  0, 1, 1);
        END;

        IF OBJECT_ID('Games') IS NULL
        CREATE TABLE Games (
            Id            INT IDENTITY PRIMARY KEY,
            PlayerId      INT NOT NULL REFERENCES Players(Id),
            DifficultyId  INT NOT NULL REFERENCES DifficultyLevels(Id),
            StartedAt     DATETIME2 NOT NULL DEFAULT SYSDATETIME(),
            EndedAt       DATETIME2 NULL,
            Result        NVARCHAR(20) NOT NULL DEFAULT 'InProgress'
        );

        IF OBJECT_ID('Moves') IS NULL
        CREATE TABLE Moves (
            Id               INT IDENTITY PRIMARY KEY,
            GameId           INT NOT NULL REFERENCES Games(Id),
            MoveNumber       INT NOT NULL,
            PlayedBy         NVARCHAR(10) NOT NULL,
            FromRow          INT NOT NULL,
            FromCol          INT NOT NULL,
            ToRow            INT NOT NULL,
            ToCol            INT NOT NULL,
            Path             VARCHAR(100) NOT NULL,
            CapturedSquares  VARCHAR(100) NOT NULL,
            MovedKing        BIT NOT NULL,
            UNIQUE (GameId, MoveNumber)
        );

        IF OBJECT_ID('BoardSnapshots') IS NULL
        CREATE TABLE BoardSnapshots (
            Id          INT IDENTITY PRIMARY KEY,
            GameId      INT NOT NULL REFERENCES Games(Id),
            MoveNumber  INT NOT NULL,
            BoardState  CHAR(64) NOT NULL,
            UNIQUE (GameId, MoveNumber)
        );
        """;

    // ==================== Reading ====================

    // The rows of DifficultyLevels, for the start screen.
    public async Task<List<DifficultyLevel>> GetDifficultiesAsync()
    {
        await using SqlConnection connection = await OpenConnectionAsync();
        await using var command = new SqlCommand("SELECT * FROM DifficultyLevels ORDER BY Id;", connection);
        await using SqlDataReader reader = await command.ExecuteReaderAsync();

        var levels = new List<DifficultyLevel>();
        while (await reader.ReadAsync())             // moves to the next row, false when there are no more
            levels.Add(ReadDifficulty(reader, "Id"));
        return levels;
    }

    // One game with its player and difficulty. Returns null if there is no such game.
    public async Task<GameInfo?> GetGameAsync(int gameId)
    {
        // JOIN connects each game to its row in Players and to its row in DifficultyLevels.
        const string sql = """
            SELECT g.Id AS GameId, g.Result, p.Username, d.Id AS DifficultyId, d.Name, d.Description,
                   d.SearchDepth, d.RandomMovePercent, d.UseAlphaBeta, d.UseAdvancedEvaluation
            FROM Games g
            JOIN Players p ON p.Id = g.PlayerId
            JOIN DifficultyLevels d ON d.Id = g.DifficultyId
            WHERE g.Id = @gameId;
            """;
        await using SqlConnection connection = await OpenConnectionAsync();
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@gameId", gameId);
        await using SqlDataReader reader = await command.ExecuteReaderAsync();

        if (!await reader.ReadAsync()) return null;
        return new GameInfo
        {
            Id = reader.GetInt32("GameId"),
            PlayerName = reader.GetString("Username"),
            Result = Enum.Parse<GameResult>(reader.GetString("Result")),   // text back to enum
            Difficulty = ReadDifficulty(reader, "DifficultyId")
        };
    }

    // All the steps of one game, in order. Step 0 is the opening position.
    public async Task<List<HistoryStep>> GetHistoryAsync(int gameId)
    {
        // LEFT JOIN keeps step 0 too, which has a board but no move.
        const string sql = """
            SELECT b.MoveNumber, b.BoardState, m.PlayedBy, m.Path, m.CapturedSquares, m.MovedKing
            FROM BoardSnapshots b
            LEFT JOIN Moves m ON m.GameId = b.GameId AND m.MoveNumber = b.MoveNumber
            WHERE b.GameId = @gameId
            ORDER BY b.MoveNumber;
            """;
        await using SqlConnection connection = await OpenConnectionAsync();
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@gameId", gameId);
        await using SqlDataReader reader = await command.ExecuteReaderAsync();

        var history = new List<HistoryStep>();
        while (await reader.ReadAsync())
        {
            var step = new HistoryStep
            {
                MoveNumber = reader.GetInt32("MoveNumber"),
                Board = Board.FromText(reader.GetString("BoardState"))
            };
            if (!reader.IsDBNull("PlayedBy"))        // false only for step 0
            {
                step.PlayedBy = Enum.Parse<Side>(reader.GetString("PlayedBy"));
                step.Move = new Move(
                    TextToSquares(reader.GetString("Path")),
                    TextToSquares(reader.GetString("CapturedSquares")));
                step.MovedKing = reader.GetBoolean("MovedKing");
            }
            history.Add(step);
        }
        return history;
    }

    // All the games of one player, newest first.
    public async Task<List<GameSummary>> GetGamesOfPlayerAsync(string username)
    {
        const string sql = """
            SELECT g.Id, d.Name, g.StartedAt, g.Result,
                   (SELECT COUNT(*) FROM Moves m WHERE m.GameId = g.Id) AS MoveCount
            FROM Games g
            JOIN Players p ON p.Id = g.PlayerId
            JOIN DifficultyLevels d ON d.Id = g.DifficultyId
            WHERE p.Username = @username
            ORDER BY g.Id DESC;
            """;
        await using SqlConnection connection = await OpenConnectionAsync();
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@username", username);
        await using SqlDataReader reader = await command.ExecuteReaderAsync();

        var games = new List<GameSummary>();
        while (await reader.ReadAsync())
        {
            games.Add(new GameSummary
            {
                GameId = reader.GetInt32("Id"),
                Difficulty = reader.GetString("Name"),
                StartedAt = reader.GetDateTime("StartedAt"),
                Result = Enum.Parse<GameResult>(reader.GetString("Result")),
                MoveCount = reader.GetInt32("MoveCount")
            });
        }
        return games;
    }

    // ==================== Writing ====================

    // Creates a game (and the player, if the name is new) and returns the new game's number.
    public async Task<int> CreateGameAsync(string username, int difficultyId, Board startBoard)
    {
        // OUTPUT INSERTED.Id returns the number that IDENTITY gave to the new row.
        const string sql = """
            IF NOT EXISTS (SELECT * FROM Players WHERE Username = @username)
                INSERT INTO Players (Username) VALUES (@username);

            INSERT INTO Games (PlayerId, DifficultyId)
            OUTPUT INSERTED.Id
            SELECT Id, @difficultyId FROM Players WHERE Username = @username;
            """;
        await using SqlConnection connection = await OpenConnectionAsync();

        // A TRANSACTION means "all or nothing". If something fails before CommitAsync,
        // the database cancels every change, so we never get a game without a board.
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();

        await using var command = new SqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("@username", username);
        command.Parameters.AddWithValue("@difficultyId", difficultyId);
        int gameId = (int)(await command.ExecuteScalarAsync())!;      // Scalar = a single value

        await InsertSnapshotAsync(connection, transaction, gameId, 0, startBoard);
        await transaction.CommitAsync();
        return gameId;
    }

    // Saves the new moves of one turn (the player's, and usually the computer's answer)
    // together with the state of the game. Again all or nothing, in one transaction.
    public async Task SaveTurnAsync(int gameId, List<HistoryStep> newSteps, GameResult result)
    {
        await using SqlConnection connection = await OpenConnectionAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();

        foreach (HistoryStep step in newSteps)
        {
            await InsertMoveAsync(connection, transaction, gameId, step);
            await InsertSnapshotAsync(connection, transaction, gameId, step.MoveNumber, step.Board);
        }
        await UpdateResultAsync(connection, transaction, gameId, result);
        await transaction.CommitAsync();
    }

    private static async Task InsertMoveAsync(SqlConnection connection, SqlTransaction transaction,
        int gameId, HistoryStep step)
    {
        const string sql = """
            INSERT INTO Moves (GameId, MoveNumber, PlayedBy, FromRow, FromCol, ToRow, ToCol,
                               Path, CapturedSquares, MovedKing)
            VALUES (@gameId, @moveNumber, @playedBy, @fromRow, @fromCol, @toRow, @toCol,
                    @path, @captured, @movedKing);
            """;
        Move move = step.Move!;
        await using var command = new SqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("@gameId", gameId);
        command.Parameters.AddWithValue("@moveNumber", step.MoveNumber);
        command.Parameters.AddWithValue("@playedBy", step.PlayedBy!.Value.ToString());
        command.Parameters.AddWithValue("@fromRow", move.From.Row);
        command.Parameters.AddWithValue("@fromCol", move.From.Col);
        command.Parameters.AddWithValue("@toRow", move.To.Row);
        command.Parameters.AddWithValue("@toCol", move.To.Col);
        command.Parameters.AddWithValue("@path", SquaresToText(move.Path));
        command.Parameters.AddWithValue("@captured", SquaresToText(move.Captured));
        command.Parameters.AddWithValue("@movedKing", step.MovedKing);
        await command.ExecuteNonQueryAsync();        // NonQuery = a command that returns no rows
    }

    private static async Task InsertSnapshotAsync(SqlConnection connection, SqlTransaction transaction,
        int gameId, int moveNumber, Board board)
    {
        await using var command = new SqlCommand(
            "INSERT INTO BoardSnapshots (GameId, MoveNumber, BoardState) VALUES (@gameId, @moveNumber, @board);",
            connection, transaction);
        command.Parameters.AddWithValue("@gameId", gameId);
        command.Parameters.AddWithValue("@moveNumber", moveNumber);
        command.Parameters.AddWithValue("@board", board.ToText());
        await command.ExecuteNonQueryAsync();
    }

    // Updates the result, and fills in the end time if the game is over.
    private static async Task UpdateResultAsync(SqlConnection connection, SqlTransaction transaction,
        int gameId, GameResult result)
    {
        const string sql = """
            UPDATE Games
            SET Result = @result,
                EndedAt = CASE WHEN @result = 'InProgress' THEN NULL ELSE SYSDATETIME() END
            WHERE Id = @gameId;
            """;
        await using var command = new SqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("@result", result.ToString());
        command.Parameters.AddWithValue("@gameId", gameId);
        await command.ExecuteNonQueryAsync();
    }

    // ==================== Small helpers ====================

    private async Task<SqlConnection> OpenConnectionAsync()
    {
        var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        return connection;
    }

    // Builds a DifficultyLevel from the current row. The id column has a different name
    // in each query, so the caller tells us which one to read.
    private static DifficultyLevel ReadDifficulty(SqlDataReader reader, string idColumn)
    {
        return new DifficultyLevel
        {
            Id = reader.GetInt32(idColumn),
            Name = reader.GetString("Name"),
            Description = reader.GetString("Description"),
            SearchDepth = reader.GetInt32("SearchDepth"),
            RandomMovePercent = reader.GetInt32("RandomMovePercent"),
            UseAlphaBeta = reader.GetBoolean("UseAlphaBeta"),
            UseAdvancedEvaluation = reader.GetBoolean("UseAdvancedEvaluation")
        };
    }

    // Squares are saved as short text. Example: (5,2) then (3,4) becomes "5,2 3,4".
    private static string SquaresToText(List<Position> squares)
    {
        return string.Join(" ", squares.Select(p => $"{p.Row},{p.Col}"));
    }

    // The opposite: "5,2 3,4" becomes a list of two positions.
    private static List<Position> TextToSquares(string text)
    {
        var squares = new List<Position>();
        foreach (string part in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] numbers = part.Split(',');
            squares.Add(new Position(int.Parse(numbers[0]), int.Parse(numbers[1])));
        }
        return squares;
    }
}
