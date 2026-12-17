using System;
using System.Collections.Generic;

/// <summary>
/// 게임 진행 상태
/// </summary>
public enum GameState
{
    Playing,
    Check,
    Checkmate,
    Stalemate,
    DrawByFiftyMoveRule,
    DrawByInsufficientMaterial,
    DrawByRepetition,
    DrawByAgreement,
    Resigned,
    TimeForfeit,                          // 시간 초과 패배
    DrawByTimeoutVsInsufficientMaterial   // 시간 초과지만 상대가 체크메이트할 기물이 없어 무승부
}

/// <summary>
/// 체스 한 판을 관리하는 최상위 클래스. Unity의 MonoBehaviour와는 독립적이라
/// UI/네트워크 어디에서든 이 클래스를 통해 게임을 조작하면 된다.
/// (같은 파일을 서버에도 넣으면 서버가 클라이언트와 같은 규칙으로 수를 검증할 수 있다.)
///
/// 사용 예:
///   var game = new ChessGame();
///   var legalMoves = game.GetLegalMovesFrom(Position.FromAlgebraic("e2"));
///   game.TryMakeMove(Position.FromAlgebraic("e2"), Position.FromAlgebraic("e4"));
/// </summary>
public class ChessGame
{
    public const string StartFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

    public ChessBoard Board { get; private set; }
    public PieceColor SideToMove { get; private set; }
    public GameState State { get; private set; }
    public List<Move> MoveHistory { get; } = new List<Move>();

    /// <summary>
    /// 기보 표기(SAN, 예: "Nf3", "exd5", "O-O", "e8=Q#"). MoveHistory와 인덱스가 같다.
    /// </summary>
    public List<string> SanHistory { get; } = new List<string>();

    /// <summary>
    /// 승리한 색상 (체크메이트/기권 시에만 유효, 그 외 None)
    /// </summary>
    public PieceColor Winner { get; private set; } = PieceColor.None;

    public bool IsGameOver =>
        State != GameState.Playing && State != GameState.Check;

    public bool IsDraw =>
        State == GameState.Stalemate || State == GameState.DrawByFiftyMoveRule ||
        State == GameState.DrawByInsufficientMaterial || State == GameState.DrawByRepetition ||
        State == GameState.DrawByAgreement || State == GameState.DrawByTimeoutVsInsufficientMaterial;

    /// <summary>
    /// 무르기(Undo)를 위해 각 수를 두기 직전의 상태를 저장
    /// </summary>
    private readonly Stack<Snapshot> _undoStack = new Stack<Snapshot>();

    /// <summary>
    /// 3회 반복 판정용: 지금까지 나온 포지션 키 (시작 포지션 포함)
    /// </summary>
    private readonly List<string> _positionKeys = new List<string>();

    private class Snapshot
    {
        public ChessBoard Board;
        public PieceColor SideToMove;
        public GameState State;
        public PieceColor Winner;
    }

    public ChessGame() : this(StartFen) { }

    public ChessGame(string fen)
    {
        Board = new ChessBoard();
        SideToMove = Board.LoadFen(fen);
        _positionKeys.Add(Board.PositionKey(SideToMove));
        UpdateGameState();
    }

    /// <summary>
    /// 특정 칸에 있는 기물이 지금 둘 수 있는 합법수 목록 (UI 하이라이트용)
    /// </summary>
    public List<Move> GetLegalMovesFrom(Position from)
    {
        var piece = Board.GetPiece(from);
        if (piece.IsEmpty || piece.Color != SideToMove || IsGameOver)
            return new List<Move>();

        return MoveGenerator.GenerateLegalMovesFrom(Board, from);
    }

    /// <summary>
    /// 현재 턴 플레이어가 둘 수 있는 모든 합법수
    /// </summary>
    public List<Move> GetAllLegalMoves() =>
        IsGameOver ? new List<Move>() : MoveGenerator.GenerateLegalMoves(Board, SideToMove);

    /// <summary>
    /// from -> to로 이동을 시도한다. 프로모션인 경우 promotionType 지정 (기본 Queen).
    /// 성공하면 true를 반환하고 보드/턴/게임 상태를 갱신한다.
    /// </summary>
    public bool TryMakeMove(Position from, Position to, PieceType promotionType = PieceType.Queen)
    {
        return TryMakeMove(from, to, promotionType, out _);
    }

    /// <summary>
    /// TryMakeMove와 같지만 실제로 적용된 Move(캐슬링/앙파상 플래그 포함)를 돌려준다. 보드 연출에 사용.
    /// </summary>
    public bool TryMakeMove(Position from, Position to, PieceType promotionType, out Move made)
    {
        made = default;
        if (IsGameOver) return false;

        var candidates = GetLegalMovesFrom(from);
        Move? match = null;
        foreach (var m in candidates)
        {
            if (m.To == to && (m.Flag != MoveFlag.Promotion || m.PromotionType == promotionType))
            {
                match = m;
                break;
            }
        }

        if (match == null) return false;

        made = match.Value;
        ApplyMove(made);
        return true;
    }

    /// <summary>
    /// 기보 표기(SAN, 예: "Nf3", "exd5", "O-O", "e8=Q+")로 수를 둔다. 저장된 기보를 다시 볼 때 사용.
    /// 체크/메이트 기호(+, #)와 "0-0" 같은 숫자 0 캐슬링 표기도 받아 준다.
    /// </summary>
    public bool TryMakeSanMove(string san)
    {
        if (IsGameOver || string.IsNullOrWhiteSpace(san)) return false;

        string wanted = san.Trim().TrimEnd('+', '#', '!', '?').Replace("0-0-0", "O-O-O").Replace("0-0", "O-O");
        foreach (var move in GetAllLegalMoves())
        {
            if (BuildSanWithoutSuffix(move) == wanted)
            {
                ApplyMove(move);
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// from -> to 이동이 프로모션인지 (UI에서 승격 기물 선택 창을 띄울지 판단)
    /// </summary>
    public bool IsPromotionMove(Position from, Position to)
    {
        foreach (var m in GetLegalMovesFrom(from))
            if (m.To == to && m.Flag == MoveFlag.Promotion) return true;
        return false;
    }

    private void ApplyMove(Move move)
    {
        // SAN은 "두기 전" 보드 기준으로 모호성을 판단해야 하므로 먼저 계산
        string san = BuildSanWithoutSuffix(move);

        _undoStack.Push(new Snapshot
        {
            Board = Board.Clone(),
            SideToMove = SideToMove,
            State = State,
            Winner = Winner
        });

        Board.ApplyMove(move);
        MoveHistory.Add(move);
        SideToMove = SideToMove.Opposite();
        _positionKeys.Add(Board.PositionKey(SideToMove));
        UpdateGameState();

        if (State == GameState.Checkmate) san += "#";
        else if (MoveGenerator.IsKingInCheck(Board, SideToMove)) san += "+";
        SanHistory.Add(san);
    }

    /// <summary>
    /// 마지막 한 수를 되돌린다 (로컬 대국 전용. 온라인에서는 서버가 허용하지 않음)
    /// </summary>
    public bool Undo()
    {
        if (_undoStack.Count == 0) return false;

        var snap = _undoStack.Pop();
        Board = snap.Board;
        SideToMove = snap.SideToMove;
        State = snap.State;
        Winner = snap.Winner;

        MoveHistory.RemoveAt(MoveHistory.Count - 1);
        SanHistory.RemoveAt(SanHistory.Count - 1);
        _positionKeys.RemoveAt(_positionKeys.Count - 1);
        return true;
    }

    public bool CanUndo => _undoStack.Count > 0;

    /// <summary>
    /// 기권. color 쪽이 진다.
    /// </summary>
    public void Resign(PieceColor color)
    {
        if (IsGameOver) return;
        State = GameState.Resigned;
        Winner = color.Opposite();
    }

    /// <summary>
    /// 시간 초과. FIDE 규칙: 이긴 쪽에 체크메이트할 수 있는 기물이 없으면 패배가 아니라 무승부.
    /// </summary>
    public void TimeOut(PieceColor loser)
    {
        if (IsGameOver) return;
        PieceColor winner = loser.Opposite();
        if (HasMatingMaterial(Board, winner))
        {
            State = GameState.TimeForfeit;
            Winner = winner;
        }
        else
        {
            State = GameState.DrawByTimeoutVsInsufficientMaterial;
            Winner = PieceColor.None;
        }
    }

    /// <summary>
    /// color 쪽이 (상대의 도움을 받아서라도) 체크메이트를 만들 수 있는 기물이 있는지.
    /// 폰·룩·퀸이 하나라도 있거나 마이너 기물이 2개 이상이면 가능, 킹만 있거나 킹+마이너 1개면 불가능.
    /// </summary>
    public static bool HasMatingMaterial(ChessBoard board, PieceColor color)
    {
        int minors = 0;
        for (int f = 0; f < 8; f++)
        for (int r = 0; r < 8; r++)
        {
            var p = board.GetPiece(new Position(f, r));
            if (p.Color != color) continue;
            switch (p.Type)
            {
                case PieceType.Pawn:
                case PieceType.Rook:
                case PieceType.Queen:
                    return true;
                case PieceType.Knight:
                case PieceType.Bishop:
                    minors++;
                    break;
            }
        }
        return minors >= 2;
    }

    /// <summary>
    /// 합의 무승부
    /// </summary>
    public void AgreeDraw()
    {
        if (IsGameOver) return;
        State = GameState.DrawByAgreement;
        Winner = PieceColor.None;
    }

    private void UpdateGameState()
    {
        Winner = PieceColor.None;
        bool inCheck = MoveGenerator.IsKingInCheck(Board, SideToMove);
        bool hasLegalMoves = MoveGenerator.GenerateLegalMoves(Board, SideToMove).Count > 0;

        if (inCheck && !hasLegalMoves)
        {
            State = GameState.Checkmate;
            Winner = SideToMove.Opposite();
        }
        else if (!inCheck && !hasLegalMoves)
        {
            State = GameState.Stalemate;
        }
        else if (IsInsufficientMaterial(Board))
        {
            State = GameState.DrawByInsufficientMaterial;
        }
        else if (Board.HalfmoveClock >= 100) // 50수 규칙 = 하프무브 100
        {
            State = GameState.DrawByFiftyMoveRule;
        }
        else if (CountCurrentPositionRepeats() >= 3)
        {
            State = GameState.DrawByRepetition;
        }
        else if (inCheck)
        {
            State = GameState.Check;
        }
        else
        {
            State = GameState.Playing;
        }
    }

    private int CountCurrentPositionRepeats()
    {
        string current = _positionKeys[_positionKeys.Count - 1];
        int count = 0;
        foreach (var key in _positionKeys)
            if (key == current) count++;
        return count;
    }

    /// <summary>
    /// 어느 쪽도 체크메이트를 만들 수 없는 기물 구성인지
    /// (킹 vs 킹, 킹+마이너 1개 vs 킹, 킹+비숍 vs 킹+비숍인데 비숍이 모두 같은 색 칸)
    /// </summary>
    public static bool IsInsufficientMaterial(ChessBoard board)
    {
        int minorCount = 0;
        int knightCount = 0;
        int lightBishops = 0, darkBishops = 0;

        for (int f = 0; f < 8; f++)
        for (int r = 0; r < 8; r++)
        {
            var p = board.GetPiece(new Position(f, r));
            switch (p.Type)
            {
                case PieceType.None:
                case PieceType.King:
                    break;
                case PieceType.Pawn:
                case PieceType.Rook:
                case PieceType.Queen:
                    return false;
                case PieceType.Knight:
                    knightCount++;
                    minorCount++;
                    break;
                case PieceType.Bishop:
                    minorCount++;
                    if ((f + r) % 2 == 0) darkBishops++; else lightBishops++;
                    break;
            }
        }

        if (minorCount <= 1) return true;
        // 나이트 없이 비숍만 있고, 전부 같은 색 칸 위
        return knightCount == 0 && (lightBishops == 0 || darkBishops == 0);
    }

    /// <summary>
    /// 체크/메이트 기호를 뺀 SAN 문자열. 두기 직전 보드 기준으로 계산한다.
    /// </summary>
    private string BuildSanWithoutSuffix(Move move)
    {
        if (move.Flag == MoveFlag.CastleKingSide) return "O-O";
        if (move.Flag == MoveFlag.CastleQueenSide) return "O-O-O";

        var sb = new System.Text.StringBuilder(8);
        PieceType type = move.MovedPiece.Type;

        if (type == PieceType.Pawn)
        {
            if (move.IsCapture)
                sb.Append((char)('a' + move.From.File));
        }
        else
        {
            sb.Append(PieceLetter(type));

            // 같은 종류의 다른 기물도 같은 칸으로 갈 수 있으면 출발 칸 정보로 구분
            bool ambiguous = false, sameFile = false, sameRank = false;
            foreach (var other in MoveGenerator.GenerateLegalMoves(Board, SideToMove))
            {
                if (other.MovedPiece.Type != type || other.To != move.To || other.From == move.From) continue;
                ambiguous = true;
                if (other.From.File == move.From.File) sameFile = true;
                if (other.From.Rank == move.From.Rank) sameRank = true;
            }

            if (ambiguous)
            {
                if (!sameFile) sb.Append((char)('a' + move.From.File));
                else if (!sameRank) sb.Append((char)('1' + move.From.Rank));
                else sb.Append(move.From.ToString());
            }
        }

        if (move.IsCapture) sb.Append('x');
        sb.Append(move.To.ToString());

        if (move.Flag == MoveFlag.Promotion)
            sb.Append('=').Append(PieceLetter(move.PromotionType));

        return sb.ToString();
    }

    private static char PieceLetter(PieceType type) => type switch
    {
        PieceType.Knight => 'N',
        PieceType.Bishop => 'B',
        PieceType.Rook => 'R',
        PieceType.Queen => 'Q',
        PieceType.King => 'K',
        _ => '?'
    };

    /// <summary>
    /// 현재 상황을 콘솔에서 확인하기 위한 디버그 출력
    /// </summary>
    public void PrintDebug()
    {
        Console.WriteLine(Board.ToString());
        Console.WriteLine($"턴: {SideToMove}, 상태: {State}");
    }
}
