/// <summary>
/// 특수 이동 종류 구분
/// </summary>
public enum MoveFlag
{
    Normal,
    DoublePawnPush,   // 폰 2칸 전진 (앙파상 타겟 설정용)
    EnPassant,        // 앙파상 캡처
    CastleKingSide,   // 킹사이드 캐슬링
    CastleQueenSide,  // 퀸사이드 캐슬링
    Promotion         // 프로모션 (PromotionType 참고)
}

/// <summary>
/// 보드 위에서 한 번의 이동(수)을 표현. 이동 생성 및 적용에 사용.
/// </summary>
public readonly struct Move
{
    public readonly Position From;
    public readonly Position To;
    public readonly ChessPiece MovedPiece;
    public readonly ChessPiece CapturedPiece; // 캡처된 기물 (없으면 Empty)
    public readonly MoveFlag Flag;
    public readonly PieceType PromotionType; // Promotion일 때만 유효 (기본 Queen)

    public Move(Position from, Position to, ChessPiece movedPiece, ChessPiece capturedPiece,
        MoveFlag flag = MoveFlag.Normal, PieceType promotionType = PieceType.None)
    {
        From = from;
        To = to;
        MovedPiece = movedPiece;
        CapturedPiece = capturedPiece;
        Flag = flag;
        PromotionType = promotionType;
    }

    public bool IsCapture => !CapturedPiece.IsEmpty || Flag == MoveFlag.EnPassant;
    public bool IsCastle => Flag == MoveFlag.CastleKingSide || Flag == MoveFlag.CastleQueenSide;

    public override string ToString()
    {
        string promo = Flag == MoveFlag.Promotion ? $"={PromotionType}" : "";
        return $"{MovedPiece.Type} {From}->{To}{promo}";
    }
}
