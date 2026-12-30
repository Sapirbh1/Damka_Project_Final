// Board.cs - the 8x8 board. It knows where every piece stands, how to copy itself,
// how to carry out a move, and how to turn itself into text or numbers.
// It does NOT decide whether a move is legal. That is the job of Game/CheckersRules.cs.

using System.Text;

namespace CheckersProject.Models;

public class Board
{
    public const int Size = 8;

    // A two-dimensional array: 8 rows and 8 columns.
    // "Piece?" means a square may hold a piece or null (null = empty square).
    private readonly Piece?[,] squares = new Piece?[Size, Size];

    // An "indexer". It lets other files write board[row, col], like an array.
    public Piece? this[int row, int col]
    {
        get { return squares[row, col]; }
        set { squares[row, col] = value; }
    }

    // Is this square really on the board? Prevents reading outside the array.
    public static bool IsInside(int row, int col)
    {
        return row >= 0 && row < Size && col >= 0 && col < Size;
    }

    // Checkers uses only the dark squares: those where row + column is an odd number.
    public static bool IsDark(int row, int col)
    {
        return (row + col) % 2 == 1;
    }

    // Builds the opening position: 12 computer pieces on top, 12 player pieces below.
    public static Board CreateStart()
    {
        var board = new Board();
        for (int row = 0; row < Size; row++)
        {
            for (int col = 0; col < Size; col++)
            {
                if (!IsDark(row, col)) continue;                                 // light squares stay empty
                if (row <= 2) board[row, col] = new Piece(Side.Computer, false); // rows 0, 1, 2
                if (row >= 5) board[row, col] = new Piece(Side.Player, false);   // rows 5, 6, 7
            }
        }
        return board;
    }

    // Returns a separate copy, so changing the copy does not touch the original.
    public Board Clone()
    {
        var copy = new Board();
        Array.Copy(squares, copy.squares, squares.Length);
        return copy;
    }

    // Returns a NEW board as it looks after the move. The current board stays as it was.
    // This is what lets the computer "imagine" moves without playing them.
    public Board ApplyMove(Move move)
    {
        Board next = Clone();
        Piece piece = next[move.From.Row, move.From.Col]!;   // "!" = we know it is not null

        // 1. Lift the piece from its starting square.
        next[move.From.Row, move.From.Col] = null;

        // 2. Remove every captured enemy piece.
        foreach (Position p in move.Captured)
            next[p.Row, p.Col] = null;

        // 3. A regular piece that ends on the far row becomes a king.
        if (!piece.IsKing && move.To.Row == KingRow(piece.Owner))
            piece = new Piece(piece.Owner, true);

        // 4. Put the piece down on its final square.
        next[move.To.Row, move.To.Col] = piece;
        return next;
    }

    // The row where a side's pieces become kings: the top for the player, the bottom for the computer.
    public static int KingRow(Side side)
    {
        return side == Side.Player ? 0 : Size - 1;
    }

    // Turns the board into 64 characters, row after row, to save it in the database.
    // '.' = empty, 'c' = computer, 'C' = computer king, 'p' = player, 'P' = player king.
    public string ToText()
    {
        var text = new StringBuilder(Size * Size);
        for (int row = 0; row < Size; row++)
        {
            for (int col = 0; col < Size; col++)
            {
                Piece? piece = squares[row, col];
                if (piece == null) text.Append('.');
                else if (piece.Owner == Side.Computer) text.Append(piece.IsKing ? 'C' : 'c');
                else text.Append(piece.IsKing ? 'P' : 'p');
            }
        }
        return text.ToString();
    }

    // The opposite of ToText: rebuilds a board from the 64 characters in the database.
    public static Board FromText(string text)
    {
        var board = new Board();
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '.') continue;
            Side owner = char.ToLower(c) == 'c' ? Side.Computer : Side.Player;
            // Example: character number 10 is row 10 / 8 = 1, column 10 % 8 = 2.
            board[i / Size, i % Size] = new Piece(owner, char.IsUpper(c));
        }
        return board;
    }

    // Turns the board into rows of numbers, which become JSON for the browser.
    // 0 = empty, 1 = computer, 2 = player, 3 = computer king, 4 = player king.
    public int[][] ToNumbers()
    {
        var rows = new int[Size][];
        for (int row = 0; row < Size; row++)
        {
            rows[row] = new int[Size];
            for (int col = 0; col < Size; col++)
            {
                Piece? piece = squares[row, col];
                if (piece == null) continue;                        // stays 0
                int number = piece.Owner == Side.Computer ? 1 : 2;
                if (piece.IsKing) number += 2;
                rows[row][col] = number;
            }
        }
        return rows;
    }
}
