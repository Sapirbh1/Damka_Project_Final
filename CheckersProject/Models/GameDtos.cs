// GameDtos.cs - small classes that only carry data. They have no logic.
// DTO = "Data Transfer Object": an envelope for moving data from place to place.
// ASP.NET turns them into JSON, and JSON into them, automatically.

namespace CheckersProject.Models;

// ---------- What the browser SENDS to the server ----------

// Sent when the player starts a game.
public class NewGameRequest
{
    public string PlayerName { get; set; } = "";
    public int DifficultyId { get; set; }
}

// Sent when the player makes a move: which game, and the squares the piece went through.
public class MoveRequest
{
    public int GameId { get; set; }
    public List<Position> Path { get; set; } = new List<Position>();
}

// ---------- What the server RETURNS to the browser ----------

// Everything the page needs in order to draw the current game.
public class GameState
{
    public int GameId { get; set; }
    public string PlayerName { get; set; } = "";
    public string Difficulty { get; set; } = "";
    public GameResult Result { get; set; }
    public int MoveCount { get; set; }
    public int[][] Board { get; set; } = [];
    public List<Move> LegalMoves { get; set; } = new List<Move>();   // what the player may do now
    public Move? ComputerMove { get; set; }                          // painted in the special color
}

// One step of the replay: the board after a move, and the move that led to it.
public class ReplayStep
{
    public int MoveNumber { get; set; }
    public Side? PlayedBy { get; set; }      // null for step 0, the opening position
    public Move? Move { get; set; }
    public int[][] Board { get; set; } = [];
}

// One line in the "My games" list.
public class GameSummary
{
    public int GameId { get; set; }
    public string Difficulty { get; set; } = "";
    public DateTime StartedAt { get; set; }
    public GameResult Result { get; set; }
    public int MoveCount { get; set; }
}

// ---------- What travels between the DATABASE and the server ----------

// How a game stands. Saved in the Games table by name, for example "PlayerWon".
public enum GameResult
{
    InProgress,
    PlayerWon,
    ComputerWon,
    Draw
}

// One row of the DifficultyLevels table: the settings of the computer player.
public class DifficultyLevel
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public int SearchDepth { get; set; }              // how many moves ahead the computer looks
    public int RandomMovePercent { get; set; }        // chance (0-100) of playing a random move
    public bool UseAlphaBeta { get; set; }            // skip lines that cannot matter?
    public bool UseAdvancedEvaluation { get; set; }   // judge position too, not only pieces?
}

// One row of the Games table, together with the player's name and the difficulty.
public class GameInfo
{
    public int Id { get; set; }
    public string PlayerName { get; set; } = "";
    public DifficultyLevel Difficulty { get; set; } = new DifficultyLevel();
    public GameResult Result { get; set; }
}

// One saved step of a game: a row of BoardSnapshots joined with its row in Moves.
public class HistoryStep
{
    public int MoveNumber { get; set; }
    public Side? PlayedBy { get; set; }      // null for step 0, the opening position
    public Move? Move { get; set; }
    public bool MovedKing { get; set; }      // was the moving piece already a king?
    public Board Board { get; set; } = new Board();
}
