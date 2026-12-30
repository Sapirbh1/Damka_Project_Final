// ComputerPlayer.cs - the computer's brain. It gets a board and chooses a move.
//
// The idea is called MIN-MAX. The computer imagines each of its moves, then each of your
// answers, then its own answers, and so on. At the end of each line it gives the board a
// score: high = good for the computer, low = good for the player.
//   * On its own turn the computer picks the HIGHEST score (Max).
//   * On your turn it assumes you pick the LOWEST score (Min).
//
// ALPHA-BETA PRUNING gives an equally good answer faster, by skipping lines that cannot
// change the result. Example: move A is already worth 5. While checking move B, we find an
// answer that brings B down to 3. There is no need to check B any further: A is better.

using CheckersProject.Models;

namespace CheckersProject.Game;

public class ComputerPlayer
{
    // Larger than any normal score, so a certain win always beats a "good position".
    private const int WinScore = 1_000_000;

    // Chooses a move. The search is heavy calculation, so Task.Run moves it to a background
    // thread, and "await" lets the thread that handled the request go free in the meantime.
    public async Task<Move> ChooseMoveAsync(Board board, DifficultyLevel level)
    {
        return await Task.Run(() => ChooseMove(board, level));
    }

    private static Move ChooseMove(Board board, DifficultyLevel level)
    {
        List<Move> moves = CheckersRules.GetLegalMoves(board, Side.Computer);
        if (moves.Count == 1) return moves[0];             // only one option, nothing to think about

        // Mix the order, so the computer does not play the same game every time
        // when several moves are equally good.
        Move[] shuffled = moves.ToArray();
        Random.Shared.Shuffle(shuffled);

        // Easy level: sometimes play any legal move, so that a beginner can win.
        if (Random.Shared.Next(100) < level.RandomMovePercent)
            return shuffled[0];

        // Try every move, and keep the one with the highest score.
        Move bestMove = shuffled[0];
        int bestScore = int.MinValue;
        foreach (Move move in shuffled)
        {
            Board next = board.ApplyMove(move);
            int score = MinMax(next, level.SearchDepth - 1, Side.Player, bestScore, int.MaxValue, level);
            if (score > bestScore)
            {
                bestScore = score;
                bestMove = move;
            }
        }
        return bestMove;
    }

    // Returns the score of a board, assuming both sides play their best from here.
    //   depth = how many more moves to look ahead.
    //   alpha = the best (highest) score the computer is already sure of.
    //   beta  = the best (lowest) score the player is already sure of.
    private static int MinMax(Board board, int depth, Side sideToMove, int alpha, int beta, DifficultyLevel level)
    {
        List<Move> moves = CheckersRules.GetLegalMoves(board, sideToMove);

        // The side that cannot move has lost. Adding the depth makes a quick win
        // worth more than a slow one.
        if (moves.Count == 0)
            return sideToMove == Side.Computer ? -(WinScore + depth) : WinScore + depth;

        // Reached the last level: stop and give the board a score.
        // Exception for Hard: never stop in the middle of an exchange of captures,
        // because the score would be misleading. Keep going until things calm down.
        bool mustContinue = level.UseAdvancedEvaluation && moves[0].IsCapture;
        if (depth <= 0 && !mustContinue)
            return Evaluate(board, level);

        if (sideToMove == Side.Computer)
        {
            // MAX: the computer looks for the highest score.
            int best = int.MinValue;
            foreach (Move move in moves)
            {
                int score = MinMax(board.ApplyMove(move), depth - 1, Side.Player, alpha, beta, level);
                best = Math.Max(best, score);
                alpha = Math.Max(alpha, best);
                if (level.UseAlphaBeta && alpha >= beta) break;    // the player would never allow this
            }
            return best;
        }
        else
        {
            // MIN: the player looks for the lowest score.
            int best = int.MaxValue;
            foreach (Move move in moves)
            {
                int score = MinMax(board.ApplyMove(move), depth - 1, Side.Computer, alpha, beta, level);
                best = Math.Min(best, score);
                beta = Math.Min(beta, best);
                if (level.UseAlphaBeta && alpha >= beta) break;    // the computer has a better move
            }
            return best;
        }
    }

    // Gives the board a score without looking ahead.
    // Computer pieces add to the score, player pieces subtract from it.
    private static int Evaluate(Board board, DifficultyLevel level)
    {
        int score = 0;
        for (int row = 0; row < Board.Size; row++)
        {
            for (int col = 0; col < Board.Size; col++)
            {
                Piece? piece = board[row, col];
                if (piece == null) continue;

                int value = piece.IsKing ? 160 : 100;              // material: a king is worth more
                if (level.UseAdvancedEvaluation)
                    value += PositionBonus(piece, row, col);       // Hard also looks at the position

                score += piece.Owner == Side.Computer ? value : -value;
            }
        }
        return score;
    }

    // Small bonuses for standing in a good place. Used only on Hard.
    private static int PositionBonus(Piece piece, int row, int col)
    {
        int bonus = 0;

        // The center controls more of the board than the sides.
        if (col >= 2 && col <= 5) bonus += 4;

        if (piece.IsKing)
        {
            // A king is stronger in the middle rows, where it can go in every direction.
            if (row >= 2 && row <= 5) bonus += 6;
        }
        else
        {
            // Rows already advanced toward becoming a king (0 to 6).
            int homeRow = piece.Owner == Side.Computer ? 0 : Board.Size - 1;
            int advanced = Math.Abs(row - homeRow);
            bonus += advanced * 3;

            // Pieces that stay on the home row stop the enemy from getting kings.
            if (advanced == 0) bonus += 12;
        }
        return bonus;
    }
}
