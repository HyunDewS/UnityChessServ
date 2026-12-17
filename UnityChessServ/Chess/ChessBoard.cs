using System;

/// <summary>
/// 8x8 체스 보드의 상태(기물 배치, 캐슬링 권한, 앙파상 타겟 등)를 관리.
/// 규칙 판단(MoveGenerator)과 완전히 분리되어 있어 상태 저장/복제/직렬화에만 집중한다.
/// </summary>
public class ChessBoard
{
    private readonly ChessPiece[,] _squares = new ChessPiece[8, 8]; // [file, rank]

    public bool WhiteCanCastleKingSide;
    public bool WhiteCanCastleQueenSide;
    public bool BlackCanCastleKingSide;
    public bool BlackCanCastleQueenSide;

    /// <summary>
    /// 직전 수가 폰 2칸 전진이었다면, 그 뒤에 놓인 앙파상 캡처 가능 좌표. 없으면 null.
    /// </summary>
    public Position? EnPassantTarget;

    public int HalfmoveClock; // 폰 이동/캡처 없이 지난 하프무브 수 (50수 규칙용)
    public int FullmoveNumber = 1;

    public ChessPiece GetPiece(Position pos) => _squares[pos.File, pos.Rank];
    public void SetPiece(Position pos, ChessPiece piece) => _squares[pos.File, pos.Rank] = piece;
    public bool IsEmpty(Position pos) => GetPiece(pos).IsEmpty;

    /// <summary>
    /// 표준 시작 배치로 보드를 초기화
    /// </summary>
    public void SetupStartPosition()
    {
        Array.Clear(_squares, 0, _squares.Length);

        PieceType[] backRank =
        {
            PieceType.Rook, PieceType.Knight, PieceType.Bishop, PieceType.Queen,
            PieceType.King, PieceType.Bishop, PieceType.Knight, PieceType.Rook
        };

        for (int file = 0; file < 8; file++)
        {
            SetPiece(new Position(file, 0), new ChessPiece(PieceColor.White, backRank[file]));
            SetPiece(new Position(file, 1), new ChessPiece(PieceColor.White, PieceType.Pawn));
            SetPiece(new Position(file, 6), new ChessPiece(PieceColor.Black, PieceType.Pawn));
            SetPiece(new Position(file, 7), new ChessPiece(PieceColor.Black, backRank[file]));
        }

        WhiteCanCastleKingSide = WhiteCanCastleQueenSide = true;
        BlackCanCastleKingSide = BlackCanCastleQueenSide = true;
        EnPassantTarget = null;
        HalfmoveClock = 0;
        FullmoveNumber = 1;
    }

    /// <summary>
    /// 현재 보드의 깊은 복사본 생성 (합법수 필터링 시 가상 이동에 사용)
    /// </summary>
    public ChessBoard Clone()
    {
        var clone = new ChessBoard();
        Array.Copy(_squares, clone._squares, _squares.Length);
        clone.WhiteCanCastleKingSide = WhiteCanCastleKingSide;
        clone.WhiteCanCastleQueenSide = WhiteCanCastleQueenSide;
        clone.BlackCanCastleKingSide = BlackCanCastleKingSide;
        clone.BlackCanCastleQueenSide = BlackCanCastleQueenSide;
        clone.EnPassantTarget = EnPassantTarget;
        clone.HalfmoveClock = HalfmoveClock;
        clone.FullmoveNumber = FullmoveNumber;
        return clone;
    }

    /// <summary>
    /// 주어진 색의 킹 위치를 찾는다.
    /// </summary>
    public Position FindKing(PieceColor color)
    {
        for (int f = 0; f < 8; f++)
        for (int r = 0; r < 8; r++)
        {
            var p = _squares[f, r];
            if (p.Type == PieceType.King && p.Color == color)
                return new Position(f, r);
        }
        throw new InvalidOperationException($"{color} 킹이 보드에 없습니다.");
    }

    /// <summary>
    /// Move를 실제로 보드에 적용 (캐슬링의 룩 이동, 앙파상 캡처, 프로모션, 캐슬링 권한/앙파상 타겟 갱신까지 처리).
    /// 합법성 검증은 하지 않으므로, 반드시 MoveGenerator가 생성한 Move만 넘겨야 한다.
    /// </summary>
    public void ApplyMove(Move move)
    {
        SetPiece(move.From, ChessPiece.Empty);

        ChessPiece pieceToPlace = move.Flag == MoveFlag.Promotion
            ? new ChessPiece(move.MovedPiece.Color, move.PromotionType)
            : move.MovedPiece;

        SetPiece(move.To, pieceToPlace);

        // 앙파상: 실제로 잡히는 폰은 To 칸이 아니라 옆 칸에 있음
        if (move.Flag == MoveFlag.EnPassant)
        {
            var capturedPawnPos = new Position(move.To.File, move.From.Rank);
            SetPiece(capturedPawnPos, ChessPiece.Empty);
        }

        // 캐슬링: 룩도 함께 옮겨준다
        if (move.Flag == MoveFlag.CastleKingSide)
        {
            int rank = move.From.Rank;
            var rookFrom = new Position(7, rank);
            var rookTo = new Position(5, rank);
            SetPiece(rookTo, GetPiece(rookFrom));
            SetPiece(rookFrom, ChessPiece.Empty);
        }
        else if (move.Flag == MoveFlag.CastleQueenSide)
        {
            int rank = move.From.Rank;
            var rookFrom = new Position(0, rank);
            var rookTo = new Position(3, rank);
            SetPiece(rookTo, GetPiece(rookFrom));
            SetPiece(rookFrom, ChessPiece.Empty);
        }

        UpdateCastlingRights(move);

        // 다음 앙파상 타겟 갱신
        EnPassantTarget = move.Flag == MoveFlag.DoublePawnPush
            ? new Position(move.From.File, (move.From.Rank + move.To.Rank) / 2)
            : (Position?)null;

        // 50수 규칙 카운터
        if (move.MovedPiece.Type == PieceType.Pawn || move.IsCapture)
            HalfmoveClock = 0;
        else
            HalfmoveClock++;

        if (move.MovedPiece.Color == PieceColor.Black)
            FullmoveNumber++;
    }

    private void UpdateCastlingRights(Move move)
    {
        // 킹이 움직이면 양쪽 캐슬링 권한 상실
        if (move.MovedPiece.Type == PieceType.King)
        {
            if (move.MovedPiece.Color == PieceColor.White)
                WhiteCanCastleKingSide = WhiteCanCastleQueenSide = false;
            else
                BlackCanCastleKingSide = BlackCanCastleQueenSide = false;
        }

        // 룩이 처음 자리에서 움직이거나 잡히면 해당 권한 상실
        void CheckRookSquare(Position pos)
        {
            if (pos == new Position(0, 0)) WhiteCanCastleQueenSide = false;
            if (pos == new Position(7, 0)) WhiteCanCastleKingSide = false;
            if (pos == new Position(0, 7)) BlackCanCastleQueenSide = false;
            if (pos == new Position(7, 7)) BlackCanCastleKingSide = false;
        }

        CheckRookSquare(move.From);
        CheckRookSquare(move.To);
    }

    /// <summary>
    /// FEN 문자열의 앞 4필드(배치, 턴, 캐슬링, 앙파상)와 선택적으로 5~6필드(하프무브, 풀무브)를 읽어 보드를 채운다.
    /// 반환값은 FEN에 적힌 차례(턴) 색상. 네트워크 재접속 시 보드 동기화, 테스트용 포지션 구성에 사용.
    /// </summary>
    public PieceColor LoadFen(string fen)
    {
        if (string.IsNullOrWhiteSpace(fen)) throw new ArgumentException("FEN이 비어 있습니다.");
        string[] parts = fen.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 4) throw new ArgumentException($"FEN 필드가 부족합니다: {fen}");

        Array.Clear(_squares, 0, _squares.Length);

        string[] ranks = parts[0].Split('/');
        if (ranks.Length != 8) throw new ArgumentException($"FEN 랭크 수가 8이 아닙니다: {fen}");

        for (int i = 0; i < 8; i++)
        {
            int rank = 7 - i;
            int file = 0;
            foreach (char c in ranks[i])
            {
                if (char.IsDigit(c))
                {
                    file += c - '0';
                    continue;
                }
                if (file > 7) throw new ArgumentException($"FEN 랭크 길이가 8을 넘습니다: {ranks[i]}");
                SetPiece(new Position(file, rank), ChessPiece.FromFenChar(c));
                file++;
            }
            if (file != 8) throw new ArgumentException($"FEN 랭크 길이가 8이 아닙니다: {ranks[i]}");
        }

        PieceColor side = parts[1] == "b" ? PieceColor.Black : PieceColor.White;

        string castling = parts[2];
        WhiteCanCastleKingSide = castling.Contains("K");
        WhiteCanCastleQueenSide = castling.Contains("Q");
        BlackCanCastleKingSide = castling.Contains("k");
        BlackCanCastleQueenSide = castling.Contains("q");

        EnPassantTarget = parts[3] == "-" ? (Position?)null : Position.FromAlgebraic(parts[3]);

        HalfmoveClock = parts.Length > 4 && int.TryParse(parts[4], out int half) ? half : 0;
        FullmoveNumber = parts.Length > 5 && int.TryParse(parts[5], out int full) ? full : 1;
        return side;
    }

    /// <summary>
    /// 현재 보드를 FEN 문자열로 변환 (턴 정보는 보드가 갖고 있지 않으므로 인자로 받는다)
    /// </summary>
    public string ToFen(PieceColor sideToMove)
    {
        return $"{PositionKey(sideToMove)} {HalfmoveClock} {FullmoveNumber}";
    }

    /// <summary>
    /// 반복 판정용 키: 배치 + 턴 + 캐슬링 + 앙파상 (FEN 앞 4필드와 동일)
    /// </summary>
    public string PositionKey(PieceColor sideToMove)
    {
        var sb = new System.Text.StringBuilder(80);
        for (int rank = 7; rank >= 0; rank--)
        {
            int empty = 0;
            for (int file = 0; file < 8; file++)
            {
                var p = _squares[file, rank];
                if (p.IsEmpty) { empty++; continue; }
                if (empty > 0) { sb.Append(empty); empty = 0; }
                sb.Append(p.ToFenChar());
            }
            if (empty > 0) sb.Append(empty);
            if (rank > 0) sb.Append('/');
        }

        sb.Append(sideToMove == PieceColor.Black ? " b " : " w ");

        string castling = (WhiteCanCastleKingSide ? "K" : "") + (WhiteCanCastleQueenSide ? "Q" : "") +
                          (BlackCanCastleKingSide ? "k" : "") + (BlackCanCastleQueenSide ? "q" : "");
        sb.Append(castling.Length > 0 ? castling : "-");
        sb.Append(' ');
        sb.Append(EnPassantTarget.HasValue ? EnPassantTarget.Value.ToString() : "-");
        return sb.ToString();
    }

    /// <summary>
    /// 디버깅용: 콘솔에 보드를 그려서 출력하기 위한 문자열
    /// </summary>
    public override string ToString()
    {
        var sb = new System.Text.StringBuilder();
        for (int rank = 7; rank >= 0; rank--)
        {
            for (int file = 0; file < 8; file++)
                sb.Append(GetPiece(new Position(file, rank)).ToFenChar()).Append(' ');
            sb.Append('\n');
        }
        return sb.ToString();
    }
}
