using System;

/// <summary>
/// 체스 보드 상의 좌표 (0~7 범위)
/// File = 열(a~h -> 0~7), Rank = 행(1~8 -> 0~7)
/// </summary>
public readonly struct Position : IEquatable<Position>
{
    public readonly int File; // 0 = a, 7 = h
    public readonly int Rank; // 0 = 1st rank(백 진영), 7 = 8th rank(흑 진영)

    public Position(int file, int rank)
    {
        File = file;
        Rank = rank;
    }

    public bool IsValid => File >= 0 && File <= 7 && Rank >= 0 && Rank <= 7;

    public Position Offset(int fileDelta, int rankDelta) => new Position(File + fileDelta, Rank + rankDelta);

    /// <summary>
    /// "e4" 같은 대수 기보법 좌표를 Position으로 변환
    /// </summary>
    public static Position FromAlgebraic(string algebraic)
    {
        if (string.IsNullOrEmpty(algebraic) || algebraic.Length != 2)
            throw new ArgumentException($"잘못된 좌표 형식: {algebraic}");

        int file = algebraic[0] - 'a';
        int rank = algebraic[1] - '1';
        return new Position(file, rank);
    }

    /// <summary>
    /// Position을 "e4" 같은 대수 기보법 문자열로 변환
    /// </summary>
    public override string ToString()
    {
        char fileChar = (char)('a' + File);
        char rankChar = (char)('1' + Rank);
        return $"{fileChar}{rankChar}";
    }

    public bool Equals(Position other) => File == other.File && Rank == other.Rank;
    public override bool Equals(object obj) => obj is Position other && Equals(other);
    public override int GetHashCode() => File * 8 + Rank;
    public static bool operator ==(Position a, Position b) => a.Equals(b);
    public static bool operator !=(Position a, Position b) => !a.Equals(b);
}
