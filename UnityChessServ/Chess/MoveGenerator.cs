using System.Collections.Generic;
using System.Linq;

/// <summary>
/// 기물별 이동 규칙에 따라 수를 생성하고, 자신의 킹이 체크에 노출되는 수를 걸러내
/// 최종 "합법수"만 반환한다. 순수 함수 모음(정적 클래스)으로 설계해 상태를 갖지 않는다.
/// </summary>
public static class MoveGenerator
{
    private static readonly (int df, int dr)[] KnightOffsets =
    {
        (1, 2), (2, 1), (2, -1), (1, -2), (-1, -2), (-2, -1), (-2, 1), (-1, 2)
    };

    private static readonly (int df, int dr)[] BishopDirections = { (1, 1), (1, -1), (-1, 1), (-1, -1) };
    private static readonly (int df, int dr)[] RookDirections = { (1, 0), (-1, 0), (0, 1), (0, -1) };
    private static readonly (int df, int dr)[] KingOffsets =
    {
        (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1)
    };

    /// <summary>
    /// 지정한 색이 둘 수 있는 "합법수" 전체 목록 (체크 필터링 완료)
    /// </summary>
    public static List<Move> GenerateLegalMoves(ChessBoard board, PieceColor color)
    {
        var pseudoMoves = GeneratePseudoLegalMoves(board, color);
        var legalMoves = new List<Move>();

        foreach (var move in pseudoMoves)
        {
            var simulated = board.Clone();
            simulated.ApplyMove(move);

            if (!IsKingInCheck(simulated, color))
                legalMoves.Add(move);
        }

        return legalMoves;
    }

    /// <summary>
    /// 특정 칸에서 출발하는 합법수만 필터링 (UI에서 기물 클릭 시 하이라이트용)
    /// </summary>
    public static List<Move> GenerateLegalMovesFrom(ChessBoard board, Position from)
    {
        var piece = board.GetPiece(from);
        if (piece.IsEmpty) return new List<Move>();

        return GenerateLegalMoves(board, piece.Color).Where(m => m.From == from).ToList();
    }

    /// <summary>
    /// 체크 여부만 확인 (상대가 내 킹을 공격하고 있는가)
    /// </summary>
    public static bool IsKingInCheck(ChessBoard board, PieceColor color)
    {
        Position kingPos = board.FindKing(color);
        return IsSquareAttacked(board, kingPos, color.Opposite());
    }

    /// <summary>
    /// attackerColor 쪽이 target 칸을 공격하고 있는지 여부 (캐슬링 경유 칸 검사, 체크 판정에 사용)
    /// </summary>
    public static bool IsSquareAttacked(ChessBoard board, Position target, PieceColor attackerColor)
    {
        // 폰 공격 (공격 방향은 attackerColor 기준)
        int pawnDir = attackerColor == PieceColor.White ? 1 : -1;
        foreach (int df in new[] { -1, 1 })
        {
            var from = target.Offset(df, -pawnDir);
            if (from.IsValid)
            {
                var p = board.GetPiece(from);
                if (p.Type == PieceType.Pawn && p.Color == attackerColor) return true;
            }
        }

        // 나이트 공격
        foreach (var (df, dr) in KnightOffsets)
        {
            var from = target.Offset(df, dr);
            if (from.IsValid)
            {
                var p = board.GetPiece(from);
                if (p.Type == PieceType.Knight && p.Color == attackerColor) return true;
            }
        }

        // 슬라이딩 기물 (비숍/룩/퀸) 공격
        if (IsAttackedBySliding(board, target, attackerColor, BishopDirections, PieceType.Bishop)) return true;
        if (IsAttackedBySliding(board, target, attackerColor, RookDirections, PieceType.Rook)) return true;

        // 킹 공격 (인접 칸)
        foreach (var (df, dr) in KingOffsets)
        {
            var from = target.Offset(df, dr);
            if (from.IsValid)
            {
                var p = board.GetPiece(from);
                if (p.Type == PieceType.King && p.Color == attackerColor) return true;
            }
        }

        return false;
    }

    private static bool IsAttackedBySliding(ChessBoard board, Position target, PieceColor attackerColor,
        (int df, int dr)[] directions, PieceType matchingType)
    {
        foreach (var (df, dr) in directions)
        {
            var cur = target.Offset(df, dr);
            while (cur.IsValid)
            {
                var p = board.GetPiece(cur);
                if (!p.IsEmpty)
                {
                    if (p.Color == attackerColor && (p.Type == matchingType || p.Type == PieceType.Queen))
                        return true;
                    break; // 다른 기물에 막힘
                }
                cur = cur.Offset(df, dr);
            }
        }
        return false;
    }

    /// <summary>
    /// 체크 필터링 이전의 "규칙상 가능한" 수 전체 (자신의 킹이 체크에 노출되는 수도 포함될 수 있음)
    /// </summary>
    public static List<Move> GeneratePseudoLegalMoves(ChessBoard board, PieceColor color)
    {
        var moves = new List<Move>();

        for (int file = 0; file < 8; file++)
        for (int rank = 0; rank < 8; rank++)
        {
            var from = new Position(file, rank);
            var piece = board.GetPiece(from);
            if (piece.IsEmpty || piece.Color != color) continue;

            switch (piece.Type)
            {
                case PieceType.Pawn:
                    AddPawnMoves(board, from, piece, moves);
                    break;
                case PieceType.Knight:
                    AddOffsetMoves(board, from, piece, KnightOffsets, moves);
                    break;
                case PieceType.Bishop:
                    AddSlidingMoves(board, from, piece, BishopDirections, moves);
                    break;
                case PieceType.Rook:
                    AddSlidingMoves(board, from, piece, RookDirections, moves);
                    break;
                case PieceType.Queen:
                    AddSlidingMoves(board, from, piece, BishopDirections, moves);
                    AddSlidingMoves(board, from, piece, RookDirections, moves);
                    break;
                case PieceType.King:
                    AddOffsetMoves(board, from, piece, KingOffsets, moves);
                    AddCastlingMoves(board, from, piece, moves);
                    break;
            }
        }

        return moves;
    }

    private static void AddPawnMoves(ChessBoard board, Position from, ChessPiece piece, List<Move> moves)
    {
        int dir = piece.Color == PieceColor.White ? 1 : -1;
        int startRank = piece.Color == PieceColor.White ? 1 : 6;
        int promotionRank = piece.Color == PieceColor.White ? 7 : 0;

        // 한 칸 전진
        var oneStep = from.Offset(0, dir);
        if (oneStep.IsValid && board.IsEmpty(oneStep))
        {
            AddPawnMoveOrPromotion(from, oneStep, piece, ChessPiece.Empty, promotionRank, moves);

            // 두 칸 전진 (시작 위치에서만)
            var twoStep = from.Offset(0, dir * 2);
            if (from.Rank == startRank && twoStep.IsValid && board.IsEmpty(twoStep))
                moves.Add(new Move(from, twoStep, piece, ChessPiece.Empty, MoveFlag.DoublePawnPush));
        }

        // 대각선 캡처
        foreach (int df in new[] { -1, 1 })
        {
            var target = from.Offset(df, dir);
            if (!target.IsValid) continue;

            var targetPiece = board.GetPiece(target);
            if (targetPiece.IsEnemyOf(piece.Color))
            {
                AddPawnMoveOrPromotion(from, target, piece, targetPiece, promotionRank, moves);
            }
            else if (board.EnPassantTarget.HasValue && board.EnPassantTarget.Value == target)
            {
                var capturedPawnPos = new Position(target.File, from.Rank);
                moves.Add(new Move(from, target, piece, board.GetPiece(capturedPawnPos), MoveFlag.EnPassant));
            }
        }
    }

    private static void AddPawnMoveOrPromotion(Position from, Position to, ChessPiece piece,
        ChessPiece captured, int promotionRank, List<Move> moves)
    {
        if (to.Rank == promotionRank)
        {
            // 프로모션 시 승격 가능한 4종류(퀸/룩/비숍/나이트) 각각을 별도 수로 생성
            foreach (var promo in new[] { PieceType.Queen, PieceType.Rook, PieceType.Bishop, PieceType.Knight })
                moves.Add(new Move(from, to, piece, captured, MoveFlag.Promotion, promo));
        }
        else
        {
            moves.Add(new Move(from, to, piece, captured));
        }
    }

    private static void AddOffsetMoves(ChessBoard board, Position from, ChessPiece piece,
        (int df, int dr)[] offsets, List<Move> moves)
    {
        foreach (var (df, dr) in offsets)
        {
            var to = from.Offset(df, dr);
            if (!to.IsValid) continue;

            var targetPiece = board.GetPiece(to);
            if (targetPiece.IsSameColor(piece.Color)) continue;

            moves.Add(new Move(from, to, piece, targetPiece));
        }
    }

    private static void AddSlidingMoves(ChessBoard board, Position from, ChessPiece piece,
        (int df, int dr)[] directions, List<Move> moves)
    {
        foreach (var (df, dr) in directions)
        {
            var to = from.Offset(df, dr);
            while (to.IsValid)
            {
                var targetPiece = board.GetPiece(to);
                if (targetPiece.IsEmpty)
                {
                    moves.Add(new Move(from, to, piece, ChessPiece.Empty));
                }
                else
                {
                    if (targetPiece.IsEnemyOf(piece.Color))
                        moves.Add(new Move(from, to, piece, targetPiece));
                    break; // 기물에 막히면 그 이후는 진행 불가
                }
                to = to.Offset(df, dr);
            }
        }
    }

    private static void AddCastlingMoves(ChessBoard board, Position from, ChessPiece king, List<Move> moves)
    {
        PieceColor color = king.Color;
        int rank = color == PieceColor.White ? 0 : 7;
        PieceColor enemy = color.Opposite();

        // 캐슬링 도중 킹이 지나가는 칸이 공격받고 있으면 불가 (현재 칸 포함)
        if (IsSquareAttacked(board, from, enemy)) return;

        bool kingSideRight = color == PieceColor.White ? board.WhiteCanCastleKingSide : board.BlackCanCastleKingSide;
        bool queenSideRight = color == PieceColor.White ? board.WhiteCanCastleQueenSide : board.BlackCanCastleQueenSide;

        if (kingSideRight)
        {
            var f1 = new Position(5, rank);
            var f2 = new Position(6, rank);
            if (board.IsEmpty(f1) && board.IsEmpty(f2) &&
                !IsSquareAttacked(board, f1, enemy) && !IsSquareAttacked(board, f2, enemy))
            {
                moves.Add(new Move(from, f2, king, ChessPiece.Empty, MoveFlag.CastleKingSide));
            }
        }

        if (queenSideRight)
        {
            var d1 = new Position(3, rank);
            var d2 = new Position(2, rank);
            var d3 = new Position(1, rank); // 룩이 지나가지만 킹은 지나지 않음 (공격 여부 검사 불필요)
            if (board.IsEmpty(d1) && board.IsEmpty(d2) && board.IsEmpty(d3) &&
                !IsSquareAttacked(board, d1, enemy) && !IsSquareAttacked(board, d2, enemy))
            {
                moves.Add(new Move(from, d2, king, ChessPiece.Empty, MoveFlag.CastleQueenSide));
            }
        }
    }
}
