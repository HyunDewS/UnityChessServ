/// <summary>
/// 보드 위의 기물 한 개를 표현. 값 타입(struct)이라 배열에 저장/복사가 가볍다.
/// </summary>
public readonly struct ChessPiece
{
    public readonly PieceColor Color;
    public readonly PieceType Type;

    public static readonly ChessPiece Empty = new ChessPiece(PieceColor.None, PieceType.None);

    public ChessPiece(PieceColor color, PieceType type)
    {
        Color = color;
        Type = type;
    }

    public bool IsEmpty => Type == PieceType.None;

    public bool IsSameColor(PieceColor color) => !IsEmpty && Color == color;
    public bool IsEnemyOf(PieceColor color) => !IsEmpty && Color != color;

    /// <summary>
    /// FEN 표기용 문자 (백=대문자, 흑=소문자)
    /// </summary>
    public char ToFenChar()
    {
        if (IsEmpty) return '.';

        char c = Type switch
        {
            PieceType.Pawn => 'p',
            PieceType.Knight => 'n',
            PieceType.Bishop => 'b',
            PieceType.Rook => 'r',
            PieceType.Queen => 'q',
            PieceType.King => 'k',
            _ => '.'
        };
        return Color == PieceColor.White ? char.ToUpper(c) : c;
    }

    /// <summary>
    /// FEN 문자 → 기물 (대문자=백, 소문자=흑)
    /// </summary>
    public static ChessPiece FromFenChar(char c)
    {
        PieceColor color = char.IsUpper(c) ? PieceColor.White : PieceColor.Black;
        PieceType type = char.ToLower(c) switch
        {
            'p' => PieceType.Pawn,
            'n' => PieceType.Knight,
            'b' => PieceType.Bishop,
            'r' => PieceType.Rook,
            'q' => PieceType.Queen,
            'k' => PieceType.King,
            _ => throw new System.ArgumentException($"알 수 없는 FEN 기물 문자: {c}")
        };
        return new ChessPiece(color, type);
    }

    public override string ToString() => IsEmpty ? "--" : $"{Color}{Type}";
}
