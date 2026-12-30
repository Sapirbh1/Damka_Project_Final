// Piece.cs - describes ONE checkers piece.
// It answers two questions: who owns the piece, and is it a king?

namespace CheckersProject.Models;

// An "enum" is a closed list of named options. A side can only be one of these two.
public enum Side
{
    Player,     // the human, who starts at the bottom of the board and moves up
    Computer    // the computer, which starts at the top of the board and moves down
}

public class Piece
{
    // "get" without "set" means the value is fixed when the piece is created.
    // A piece that never changes can safely be shared between copies of the board,
    // and the computer makes many thousands of copies while it thinks.
    public Side Owner { get; }
    public bool IsKing { get; }

    public Piece(Side owner, bool isKing)
    {
        Owner = owner;
        IsKing = isKing;
    }
}
