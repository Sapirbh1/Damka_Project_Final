// CheckersRules.cs - the referee. It knows which moves are legal and when the game ends.
// The browser, the computer player and Program.cs all rely on this one file,
// so nobody can break the rules, not even someone who edits the JavaScript.
//
// The rules we use (American checkers, also called English draughts):
//   * Pieces move one square diagonally forward. Kings also move backward.
//   * A capture jumps over an enemy piece onto the empty square right behind it.
//   * Capturing is mandatory, and a jump must continue for as long as it can.
//   * A piece that reaches the far row becomes a king, and its turn ends there.
//   * A side that cannot move on its turn loses.

using CheckersProject.Models;

namespace CheckersProject.Game;

public static class CheckersRules
{
    // A draw: this many moves in a row (both sides together) by kings only, with no capture.
    private const int QuietMovesForDraw = 40;

    // A draw: the same position, with the same side to move, appears this many times.
    private const int RepeatsForDraw = 3;

    // Returns every legal move of one side.
    public static List<Move> GetLegalMoves(Board board, Side side)
    {
        var simpleMoves = new List<Move>();
        var captures = new List<Move>();

        // Go over all the squares and look only at this side's pieces.
        for (int row = 0; row < Board.Size; row++)
        {
            for (int col = 0; col < Board.Size; col++)
            {
                Piece? piece = board[row, col];
                if (piece == null || piece.Owner != side) continue;

                var start = new Position(row, col);
                AddCaptures(board, piece, start, [start], [], captures);
                AddSimpleMoves(board, piece, start, simpleMoves);
            }
        }

        // Mandatory capture: if there is any capture, the simple moves are not allowed.
        return captures.Count > 0 ? captures : simpleMoves;
    }

    // Adds the one-step moves of a single piece.
    private static void AddSimpleMoves(Board board, Piece piece, Position from, List<Move> result)
    {
        foreach (int rowStep in RowSteps(piece))
        {
            foreach (int colStep in new[] { -1, 1 })          // left, right
            {
                int row = from.Row + rowStep;
                int col = from.Col + colStep;
                if (Board.IsInside(row, col) && board[row, col] == null)
                    result.Add(new Move([from, new Position(row, col)], []));
            }
        }
    }

    // Finds the captures of a single piece, including jumps over several pieces.
    // This method is RECURSIVE: after each jump it calls itself from the landing square,
    // until no further jump exists. Only then is the whole chain added as one move.
    private static void AddCaptures(Board board, Piece piece, Position current,
        List<Position> path, List<Position> captured, List<Move> result)
    {
        bool foundJump = false;

        foreach (int rowStep in RowSteps(piece))
        {
            foreach (int colStep in new[] { -1, 1 })
            {
                var middle = new Position(current.Row + rowStep, current.Col + colStep);
                var landing = new Position(current.Row + 2 * rowStep, current.Col + 2 * colStep);

                if (!Board.IsInside(landing.Row, landing.Col)) continue;

                // The middle square must hold an enemy that this move has not captured yet.
                Piece? target = board[middle.Row, middle.Col];
                if (target == null || target.Owner == piece.Owner || captured.Contains(middle)) continue;

                // The landing square must be empty. The starting square counts as empty,
                // because the jumping piece has already left it.
                if (board[landing.Row, landing.Col] != null && landing != path[0]) continue;

                foundJump = true;

                // [..path, landing] = a new list: everything in path, and then landing.
                List<Position> longerPath = [.. path, landing];
                List<Position> moreCaptured = [.. captured, middle];

                bool becomesKing = !piece.IsKing && landing.Row == Board.KingRow(piece.Owner);
                if (becomesKing)
                    result.Add(new Move(longerPath, moreCaptured));   // the turn ends here
                else
                    AddCaptures(board, piece, landing, longerPath, moreCaptured, result);
            }
        }

        // No way to continue, and at least one piece was captured: the chain is complete.
        if (!foundJump && captured.Count > 0)
            result.Add(new Move(path, captured));
    }

    // The row directions a piece may move in: -1 is up, +1 is down.
    private static int[] RowSteps(Piece piece)
    {
        if (piece.IsKing) return [-1, 1];
        return piece.Owner == Side.Player ? [-1] : [1];
    }

    // Looks for the legal move that matches the squares sent by the browser.
    // Returns null if there is none, which means the move is illegal.
    public static Move? FindLegalMove(Board board, Side side, List<Position> path)
    {
        foreach (Move move in GetLegalMoves(board, side))
        {
            if (move.Path.SequenceEqual(path)) return move;
        }
        return null;
    }

    // Decides whether the game is over. "history" holds every step so far,
    // and its last step is the current position.
    public static GameResult GetResult(List<HistoryStep> history, Side sideToMove)
    {
        Board board = history[history.Count - 1].Board;

        // No legal move (no pieces left, or all of them blocked) = that side lost.
        if (GetLegalMoves(board, sideToMove).Count == 0)
            return sideToMove == Side.Player ? GameResult.ComputerWon : GameResult.PlayerWon;

        if (CountQuietMoves(history) >= QuietMovesForDraw || CountRepeats(history) >= RepeatsForDraw)
            return GameResult.Draw;

        return GameResult.InProgress;
    }

    // Counts back from the end: how many moves in a row were king moves without a capture?
    private static int CountQuietMoves(List<HistoryStep> history)
    {
        int count = 0;
        for (int i = history.Count - 1; i > 0; i--)
        {
            HistoryStep step = history[i];
            if (!step.MovedKing || step.Move!.IsCapture) break;
            count++;
        }
        return count;
    }

    // Counts how many times the current position has appeared with the same side to move.
    private static int CountRepeats(List<HistoryStep> history)
    {
        string current = history[history.Count - 1].Board.ToText();
        int count = 0;
        // Steps of 2, because the sides take turns: every second step has the same side to move.
        for (int i = history.Count - 1; i >= 0; i -= 2)
        {
            if (history[i].Board.ToText() == current) count++;
        }
        return count;
    }
}
