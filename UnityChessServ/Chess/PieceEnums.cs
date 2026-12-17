/// <summary>
/// 기물의 색상
/// </summary>
public enum PieceColor
{
    None = 0,
    White = 1,
    Black = 2
}

/// <summary>
/// 기물의 종류
/// </summary>
public enum PieceType
{
    None = 0,
    Pawn = 1,
    Knight = 2,
    Bishop = 3,
    Rook = 4,
    Queen = 5,
    King = 6
}

public static class PieceColorExtensions
{
    /// <summary>
    /// 반대 색상을 반환 (턴 넘길 때 사용)
    /// </summary>
    public static PieceColor Opposite(this PieceColor color)
    {
        if (color == PieceColor.White) return PieceColor.Black;
        if (color == PieceColor.Black) return PieceColor.White;
        return PieceColor.None;
    }
}
