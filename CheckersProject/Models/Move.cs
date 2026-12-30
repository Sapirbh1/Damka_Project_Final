// Move.cs - describes one full move: where it started, where it ended,
// and which pieces were captured on the way.

namespace CheckersProject.Models;

// One square on the board. Row 0 is the top row, column 0 is the left column.
// A "record struct" is a tiny data type. Two positions with the same row and
// column are automatically considered equal, so we can compare them with ==.
public record struct Position(int Row, int Col);

public class Move
{
    // Every square the piece stands on, in order. A simple move has 2 squares.
    // A double jump has 3 squares: start, first landing, second landing.
    public List<Position> Path { get; }

    // The squares of the enemy pieces that this move captures (empty for a simple move).
    public List<Position> Captured { get; }

    public Move(List<Position> path, List<Position> captured)
    {
        Path = path;
        Captured = captured;
    }

    // Shortcuts, so other files can write move.From instead of move.Path[0].
    public Position From => Path[0];
    public Position To => Path[Path.Count - 1];
    public bool IsCapture => Captured.Count > 0;
}
