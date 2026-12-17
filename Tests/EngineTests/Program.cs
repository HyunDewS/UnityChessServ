using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// 체스 규칙 엔진 테스트.
/// 1) perft: 알려진 포지션에서 깊이별 합법수 개수가 표준값과 같은지 (수 생성 전체 검증)
/// 2) 규칙: 기보(SAN) 표기, 체크메이트, 캐슬링, 앙파상, 프로모션, 3회 반복, 기물 부족, 기권, 시간 초과
/// 3) 기보 재생: 무작위 대국 200판을 SAN으로 다시 두었을 때 같은 결과가 나오는지 (다시 보기 기능의 근거)
/// 실패가 하나라도 있으면 종료 코드 1.
/// </summary>
static class EngineTests
{
    static int fails = 0;

    static long Perft(ChessBoard b, PieceColor c, int d)
    {
        if (d == 0) return 1;
        long n = 0;
        foreach (var m in MoveGenerator.GenerateLegalMoves(b, c))
        {
            if (d == 1) { n++; continue; }
            var x = b.Clone(); x.ApplyMove(m);
            n += Perft(x, c.Opposite(), d - 1);
        }
        return n;
    }

    static void Check(string name, object got, object exp)
    {
        bool ok = got.ToString() == exp.ToString();
        if (!ok) fails++;
        Console.WriteLine($"{(ok ? "OK  " : "FAIL")} {name}: {got}{(ok ? "" : $" (기대값 {exp})")}");
    }

    static ChessBoard LB(string f) { var b = new ChessBoard(); b.LoadFen(f); return b; }

    static int Main()
    {

    var cases = new (string fen, long[] exp)[]{
      (ChessGame.StartFen, new long[]{20,400,8902,197281}),
      ("r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1", new long[]{48,2039,97862}),
      ("8/2p5/3p4/KP5r/1R3p1k/8/4P1P1/8 w - - 0 1", new long[]{14,191,2812,43238}),
      ("r3k2r/Pppp1ppp/1b3nbN/nP6/BBP1P3/q4N2/Pp1P2PP/R2Q1RK1 w kq - 0 1", new long[]{6,264,9467}),
      ("rnbq1k1r/pp1Pbppp/2p5/8/2B5/8/PPP1NnPP/RNBQK2R w KQ - 1 8", new long[]{44,1486,62379}),
    };
    foreach(var (fen,exp) in cases){ var b=new ChessBoard(); var s=b.LoadFen(fen); Check("fen roundtrip", b.ToFen(s), fen);
      for(int d=1; d<=exp.Length; d++) Check($"perft {d} {fen.Substring(0,12)}", Perft(b,s,d), exp[d-1]); }
    // SAN + scholar's mate
    var g=new ChessGame();
    foreach(var mv in new[]{"e2e4","e7e5","f1c4","b8c6","d1h5","g8f6","h5f7"}) g.TryMakeMove(Position.FromAlgebraic(mv.Substring(0,2)),Position.FromAlgebraic(mv.Substring(2,2)));
    Check("san", string.Join(" ",g.SanHistory), "e4 e5 Bc4 Nc6 Qh5 Nf6 Qxf7#");
    Check("mate", g.State+"/"+g.Winner, "Checkmate/White");
    Check("move after mate", g.TryMakeMove(Position.FromAlgebraic("a7"),Position.FromAlgebraic("a6")), false);
    g.Undo(); Check("undo", g.State+"/"+g.SideToMove+"/"+g.SanHistory.Count, "Playing/White/6");
    // disambiguation + castle + promotion
    var g2=new ChessGame("r3k2r/8/8/8/8/8/1P6/R3K2R w KQkq - 0 1");
    g2.TryMakeMove(Position.FromAlgebraic("e1"),Position.FromAlgebraic("g1")); Check("castle san", g2.SanHistory[0], "O-O");
    g2.TryMakeMove(Position.FromAlgebraic("e8"),Position.FromAlgebraic("c8")); Check("castle q san", g2.SanHistory[1], "O-O-O");
    var g3=new ChessGame("4k3/8/8/8/8/8/4K3/R6R w - - 0 1"); g3.TryMakeMove(Position.FromAlgebraic("a1"),Position.FromAlgebraic("d1")); Check("disamb file", g3.SanHistory[0], "Rad1");
    var g4=new ChessGame("4k3/P7/8/8/8/8/8/4K3 w - - 0 1"); Check("isPromo", g4.IsPromotionMove(Position.FromAlgebraic("a7"),Position.FromAlgebraic("a8")), true);
    g4.TryMakeMove(Position.FromAlgebraic("a7"),Position.FromAlgebraic("a8"),PieceType.Knight); Check("promo san", g4.SanHistory[0], "a8=N");
    var g5=new ChessGame("6k1/5ppp/8/8/8/8/8/R3K3 w - - 0 1"); g5.TryMakeMove(Position.FromAlgebraic("a1"),Position.FromAlgebraic("a8")); Check("mate rooks", g5.SanHistory[0]+" "+g5.State, "Ra8# Checkmate");
    // repetition
    var g6=new ChessGame(); string[] rep={"g1f3","g8f6","f3g1","f6g8","g1f3","g8f6","f3g1","f6g8"};
    foreach(var mv in rep) g6.TryMakeMove(Position.FromAlgebraic(mv.Substring(0,2)),Position.FromAlgebraic(mv.Substring(2,2)));
    Check("repetition", g6.State, "DrawByRepetition"); g6.Undo(); Check("undo rep", g6.State, "Playing");
    // insufficient
    var g7=new ChessGame("4k3/8/8/8/8/8/3q4/4K3 w - - 0 1"); g7.TryMakeMove(Position.FromAlgebraic("e1"),Position.FromAlgebraic("d2")); Check("K vs K", g7.State, "DrawByInsufficientMaterial");
    Check("KB vs KB same", ChessGame.IsInsufficientMaterial(LB("4k3/8/8/8/8/8/2b5/B3K3 w - - 0 1")), false);
    Check("KB vs KB diff", ChessGame.IsInsufficientMaterial(LB("4k3/8/8/8/8/8/1b6/B3K3 w - - 0 1")), true);
    Check("KNN", ChessGame.IsInsufficientMaterial(LB("4k3/8/8/8/8/8/8/NN2K3 w - - 0 1")), false);
    // en passant san
    var g8=new ChessGame("4k3/8/8/3pP3/8/8/8/4K3 w - d6 0 1"); g8.TryMakeMove(Position.FromAlgebraic("e5"),Position.FromAlgebraic("d6"),PieceType.Queen,out var em); Check("ep", g8.SanHistory[0]+" "+em.Flag, "exd6 EnPassant");
    var g9=new ChessGame(); g9.Resign(PieceColor.White); Check("resign", g9.State+"/"+g9.Winner+"/"+g9.IsGameOver, "Resigned/Black/True");
    // 시간 초과
    var t1=new ChessGame(); t1.TryMakeMove(Position.FromAlgebraic("e2"),Position.FromAlgebraic("e4")); t1.TimeOut(PieceColor.Black);
    Check("timeout loss", t1.State+"/"+t1.Winner+"/"+t1.IsGameOver+"/"+t1.IsDraw, "TimeForfeit/White/True/False");
    var t2=new ChessGame("4k3/8/8/8/8/8/4P3/2B1K3 w - - 0 1"); t2.TimeOut(PieceColor.White);
    Check("timeout vs lone king = draw", t2.State+"/"+t2.Winner+"/"+t2.IsDraw, "DrawByTimeoutVsInsufficientMaterial/None/True");
    var t3=new ChessGame("4k1n1/8/8/8/8/8/4P3/4K3 w - - 0 1"); t3.TimeOut(PieceColor.White);
    Check("timeout vs K+N = draw", t3.State+"", "DrawByTimeoutVsInsufficientMaterial");
    var t4=new ChessGame("4kbn1/8/8/8/8/8/4P3/4K3 w - - 0 1"); t4.TimeOut(PieceColor.White);
    Check("timeout vs K+B+N = loss", t4.State+"/"+t4.Winner, "TimeForfeit/Black");
    var t5=new ChessGame("4k3/8/8/8/8/8/4p3/4K3 w - - 0 1"); t5.TimeOut(PieceColor.White);
    Check("timeout vs K+P = loss", t5.State+"", "TimeForfeit");
    t1.TimeOut(PieceColor.White); Check("timeout after game over ignored", t1.State+"/"+t1.Winner, "TimeForfeit/White");
    // SAN 재생: 실제로 둔 대국의 SAN을 새 게임에서 그대로 재생하면 같은 기보/상태가 나와야 함
    var src=new ChessGame(); var rnd=new Random(7);
    for(int i=0;i<120 && !src.IsGameOver;i++){ var ms=src.GetAllLegalMoves(); var m=ms[rnd.Next(ms.Count)]; src.TryMakeMove(m.From,m.To,m.Flag==MoveFlag.Promotion?m.PromotionType:PieceType.Queen); }
    var rp=new ChessGame(); bool allOk=true; foreach(var sn in src.SanHistory) allOk&=rp.TryMakeSanMove(sn);
    Check("SAN replay random game", allOk && string.Join(" ",rp.SanHistory)==string.Join(" ",src.SanHistory) && rp.Board.ToFen(rp.SideToMove)==src.Board.ToFen(src.SideToMove), "True");
    int games=0, ok2=0; for(int seed=0;seed<200;seed++){ var g1=new ChessGame(); var r2=new Random(seed); for(int i=0;i<200&&!g1.IsGameOver;i++){var ms=g1.GetAllLegalMoves(); var m=ms[r2.Next(ms.Count)]; g1.TryMakeMove(m.From,m.To,m.Flag==MoveFlag.Promotion?m.PromotionType:PieceType.Queen);} var gg=new ChessGame(); bool ok3=true; foreach(var sn in g1.SanHistory) ok3&=gg.TryMakeSanMove(sn); games++; if(ok3 && gg.Board.ToFen(gg.SideToMove)==g1.Board.ToFen(g1.SideToMove) && gg.State==g1.State) ok2++; }
    Check("SAN replay 200 random games", ok2+"/"+games, "200/200");
    var gz=new ChessGame("r3k2r/8/8/8/8/8/8/R3K2R w KQkq - 0 1"); Check("SAN 0-0 alias", gz.TryMakeSanMove("0-0+"), true);
    Check("SAN illegal", new ChessGame().TryMakeSanMove("e5"), false);
    Console.WriteLine(fails == 0 ? "\n모두 통과" : $"\n{fails}개 실패");
    return fails == 0 ? 0 : 1;
  }
}
