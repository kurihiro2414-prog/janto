/*
The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”);
you may not use this file except in compliance with the License. You may obtain a copy of the License at
https://opensource.org/license/CPAL-1.0. The License is based on the Mozilla Public License Version 1.1 but
Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited
attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either
express or implied. See the License for the specific language governing rights and limitations under the License.
The Original Code is Miai Riichi Viewer.
The Initial Developer of the Original Code is nanomena.
All portions of the code written by nanomena are Copyright (c) 2026 nanomena. All Rights Reserved.
Contributor: Hiroyuki (Miai Scouter, Janto).
This file is derived, directly or indirectly, from Original Code provided by nanomena. It is unofficial.

EXHIBIT B. Attribution Information
Attribution Phrase (not exceeding 10 words): Miai Mahjong
Attribution URL: https://riichi.miai.moe/
Display of Attribution Information is not required in Larger Works which are defined in the CPAL as a work which
combines Covered Code or portions thereof with code not governed by the terms of the CPAL.

2027-01-01  仮説検証の計算を追加した
2027-01-02  形だけ変える例、手の形の比較、点数と局を自分で決める条件
*/
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// 仮説検証：条件を1か所だけ変えた局を作り、Miaiで計算し直す。画面には触らないので別スレッドで動かす
public static class Probe
{
    private const string Unreadable = "条件を読み取れません";
    public const string Failed = "計算できませんでした";
    private const string NoChoice = "この条件では、選ぶ場面になりません";

    // 条件を調べる。よければ ""、だめなら理由
    public static string Check(PaifuGame game, ReviewDecision d, AskTest test)
    {
        try
        {
            PaifuRound round;
            return Prepare(game, d, test, out round);
        }
        catch (Exception e)
        {
            Debug.LogWarning("検証の条件を調べられませんでした: " + e.Message);
            return Failed;
        }
    }

    public static ProbeResult Run(PaifuGame game, ReviewDecision d, AskTest test, string bot)
    {
        try
        {
            PaifuRound round;
            string error = Prepare(game, d, test, out round);
            return error != "" ? new ProbeResult { error = error } : Evaluate(game, d, round, bot);
        }
        catch (Exception e)
        {
            Debug.LogWarning("検証を計算できませんでした: " + e.Message);
            return new ProbeResult { error = Failed };
        }
    }

    // 「5筒」と書いてあっても手の中に赤5筒しかなければ、替えるのは赤5筒。画面に正しく出るように、条件の方を直す
    public static void NameRed(PaifuGame game, ReviewDecision d, AskTest test)
    {
        try
        {
            int kind;
            bool red;
            if (test.kind != "hand" || !game.red || !Read(test.from, out kind, out red) || red || kind >= 27 || kind % 9 != 4) return;
            var same = Hand(Copy(game, d)).Where(h => h.Key / 4 == kind).ToList();
            if (same.Count > 0 && same.All(h => IsRedId(h.Key))) test.from += "r";
        }
        catch (Exception e) { Debug.LogWarning("赤を調べられませんでした: " + e.Message); }
    }

    // 用意した局の最後の場面を計算する。渡し方は Reviewer と同じで、全部を1回で渡す
    internal static ProbeResult Evaluate(PaifuGame game, ReviewDecision d, PaifuRound round, string bot)
    {
        bool before = YakuBook.ReviewThread;
        YakuBook.ReviewThread = true;
        try
        {
            if (bot != MiaiEngine.TopBot) bot = MiaiEngine.Bot;
            TableRule table = game.Table;
            var feeder = new MjaiFeeder(round, 0, game.red, table.start - TableRule.Standard(game.sanma).start, table.kanDora == 1);
            var events = new List<string> { "{\"type\":\"start_game\"}", feeder.Start() };
            foreach (PaifuEvent e in round.events) feeder.Add(e, events);

            var result = new ProbeResult();
            using (var session = new MiaiEngine.Session(PaifuGame.FromFirst(0, round.first, game.finalScores.Length), !game.hanchan, game.sanma, bot))
            {
                MiaiReply reply = session.Feed(events, true);
                if (reply.acted && reply.top_k.Count > 0)
                {
                    float unit = Reviewer.Unit(reply, game.sanma, bot);
                    bool declare = d.options.Count > 0 && d.options[0].type == "reach_dahai"; // 宣言牌選び
                    result.options = declare ? Reviewer.DeclareOptions(reply, unit) : Reviewer.MainOptions(reply, unit);
                }
            }
            if (result.options.Count <= 1) return new ProbeResult { error = NoChoice };
            return result;
        }
        catch (Exception e)
        {
            Debug.LogWarning("検証を計算できませんでした: " + e.Message);
            return new ProbeResult { error = Failed };
        }
        finally { YakuBook.ReviewThread = before; }
    }

    // その場面までの局の写し。元の牌譜には書かない
    internal static PaifuRound Copy(PaifuGame game, ReviewDecision d)
    {
        PaifuRound round = JsonUtility.FromJson<PaifuRound>(JsonUtility.ToJson(game.rounds[d.round]));
        round.events.RemoveRange(d.step, round.events.Count - d.step);
        return round;
    }

    // 条件どおりに書き換えた局を作る。だめなら理由を返す
    internal static string Prepare(PaifuGame game, ReviewDecision d, AskTest test, out PaifuRound round)
    {
        round = null;
        if (game == null || d == null || d.round < 0 || d.round >= game.rounds.Count || d.step < 0 || d.step > game.rounds[d.round].events.Count)
            return "場面が見つかりません";
        if (test == null) return Unreadable;
        round = Copy(game, d);
        switch (test.kind)
        {
            case "hand": return ChangeHand(game, round, test.from, test.to);
            case "dora": return ChangeDora(game, round, test.to);
            case "score": return ChangeScores(game, round, test.delta);
            case "table": return ChangeTable(game, round, test);
        }
        return Unreadable;
    }

    // MJAIの牌の名前を読む。読めなければ false
    private static bool Read(string pai, out int kind, out bool red)
    {
        kind = -1;
        red = false;
        if (string.IsNullOrEmpty(pai)) return false;
        if (pai.Length == 1)
        {
            int honor = "ESWNPFC".IndexOf(pai[0]);
            if (honor >= 0) kind = 27 + honor;
            return kind >= 0;
        }
        red = pai.Length == 3 && pai[2] == 'r' && pai[0] == '5';
        if (pai.Length != 2 && !red) return false;
        int suit = "mps".IndexOf(pai[1]);
        if (suit < 0 || pai[0] < '1' || pai[0] > '9') return false;
        kind = suit * 9 + pai[0] - '1';
        return true;
    }

    private static bool IsRedId(int id) { return id == 16 || id == 52 || id == 88; }

    // 変更後の牌が、このルールで使えるか
    private static string ReadNew(PaifuGame game, string pai, out int kind, out bool red)
    {
        if (!Read(pai, out kind, out red)) return "牌の指定を読み取れません";
        if (game.sanma && kind >= 1 && kind <= 7) return "三麻では2〜8萬は使いません";
        if (red && !game.red) return "このルールに赤ドラはありません";
        return "";
    }

    // seen（見えている牌）にない牌を1枚選ぶ。もう出せなければ理由を返す
    private static string Take(PaifuGame game, int kind, bool red, HashSet<int> seen, out int id)
    {
        id = -1;
        if (seen.Count(t => t / 4 == kind) >= 4) return "その牌は4枚とも見えています";
        for (int t = kind * 4; t < kind * 4 + 4; t++)
        {
            if (seen.Contains(t) || game.red && IsRedId(t) != red) continue;
            id = t;
            return "";
        }
        return red ? "赤ドラはもう見えています" : "赤でない5は残っていません";
    }

    // 自分の手の中の牌と、それが入ってきた場所（-1：配牌、0以上：ツモのイベント）。入ってきた順
    private static List<KeyValuePair<int, int>> Hand(PaifuRound round)
    {
        var hand = round.hands.GetRange(0, 13).Select(t => new KeyValuePair<int, int>(t, -1)).ToList();
        for (int i = 0; i < round.events.Count; i++)
        {
            PaifuEvent e = round.events[i];
            if (e.seat != 0) continue;
            if (e.type == "draw" || e.type == "rinshan" || e.type == "kitadraw") hand.Add(new KeyValuePair<int, int>(e.tile, i));
            if (e.type == "discard" || e.type == "kakan" || e.type == "kita" || e.type == "flower" && !e.flag) hand.RemoveAll(h => h.Key == e.tile);
            if (e.type == "chi" || e.type == "pon" || e.type == "kan" || e.type == "ankan") hand.RemoveAll(h => e.tiles.Contains(h.Key));
        }
        return hand;
    }

    // 見えているドラ表示牌の数（めくれたカンドラ含む）
    private static int DoraShown(PaifuGame game, PaifuRound round)
    {
        int kans = game.Table.kanDora == 1 ? round.events.Count(e => e.type == "rinshan") : 0;
        return Math.Min(round.dora.Count, 1 + kans);
    }

    // 自分から見えている牌。鳴かれた河の牌は同じ番号なので、二重には数えない
    private static HashSet<int> Seen(PaifuGame game, PaifuRound round)
    {
        var seen = new HashSet<int>(Hand(round).Select(h => h.Key));
        foreach (PaifuEvent e in round.events)
        {
            if (e.type == "discard" || e.type == "kakan" || e.type == "kita") seen.Add(e.tile);
            if (e.type == "chi" || e.type == "pon" || e.type == "kan") seen.Add(e.tile);
            if (e.type == "chi" || e.type == "pon" || e.type == "kan" || e.type == "ankan") seen.UnionWith(e.tiles);
        }
        seen.UnionWith(round.dora.Take(DoraShown(game, round)));
        return seen;
    }

    // 手牌1枚の差し替え
    private static string ChangeHand(PaifuGame game, PaifuRound round, string from, string to)
    {
        if (round.events.Any(e => e.seat == 0 && (e.type == "riichi" || e.type == "discard" && e.flag)))
            return "リーチ後は手牌を変えられません";

        int fromKind, toKind;
        bool fromRed, toRed;
        if (!Read(from, out fromKind, out fromRed)) return "牌の指定を読み取れません";
        string error = ReadNew(game, to, out toKind, out toRed);
        if (error != "") return error;

        // 赤を指定したら赤だけ。ただの5は赤でない方が先。同じ中では、あとに入ってきた牌を替える
        var same = Hand(round).Where(h => h.Key / 4 == fromKind && (!fromRed || game.red && IsRedId(h.Key))).ToList();
        if (same.Count == 0) return "その牌は手牌にありません";
        var plain = same.Where(h => !(game.red && IsRedId(h.Key))).ToList();
        KeyValuePair<int, int> old = !fromRed && plain.Count > 0 ? plain.Last() : same.Last();
        if (toKind == fromKind && toRed == (game.red && IsRedId(old.Key))) return "同じ牌への差し替えです";

        HashSet<int> seen = Seen(game, round);
        seen.Remove(old.Key);
        int id;
        error = Take(game, toKind, toRed, seen, out id);
        if (error != "") return error;

        if (old.Value >= 0) round.events[old.Value].tile = id;
        else round.hands[round.hands.IndexOf(old.Key)] = id;
        return "";
    }

    // ---- 手の形（一番の手を切ったあとのシャンテン数と受け入れ） ----
    public class Shape { public int shanten, tiles; }
    public class ShapeChange { public string from, to; public int before, after; }

    // 条件で手の形がどう変わるか。手牌の条件でない、切る場面でない、などなら null
    public static Shape[] Shapes(PaifuGame game, ReviewDecision d, AskTest test)
    {
        try
        {
            PaifuRound round;
            if (test.kind != "hand" || Prepare(game, d, test, out round) != "") return null;
            Shape before = ShapeOf(game, d, Copy(game, d)), after = ShapeOf(game, d, round);
            return before == null || after == null ? null : new[] { before, after };
        }
        catch (Exception e)
        {
            Debug.LogWarning("手の形を調べられませんでした: " + e.Message);
            return null;
        }
    }

    // 一番の手で切る牌の種類。切る手でなければ -1
    private static int BestCut(ReviewDecision d)
    {
        int kind;
        bool red;
        ReviewOption o = d.options.Count > 0 ? d.options[0] : null;
        return o != null && (o.type == "dahai" || o.type == "reach_dahai" || o.type == "reach") && Read(o.pai, out kind, out red) ? kind : -1;
    }

    private static Shape ShapeOf(PaifuGame game, ReviewDecision d, PaifuRound round)
    {
        if (round.events.Any(e => e.seat == 0 && (e.type == "riichi" || e.type == "discard" && e.flag))) return null;
        int[] hand = MahjongRules.Counts(Hand(round).Select(h => h.Key));
        int cut = BestCut(d);
        return hand.Sum() % 3 != 2 || cut < 0 || hand[cut] == 0 ? null : Look(hand, cut, Seen34(game, round));
    }

    private static int[] Seen34(PaifuGame game, PaifuRound round)
    {
        int[] seen = MahjongRules.Counts(Seen(game, round));
        for (int k = 1; game.sanma && k <= 7; k++) seen[k] = 4;
        return seen;
    }

    private static Shape Look(int[] hand, int cut, int[] seen)
    {
        int melds = (14 - hand.Sum()) / 3;
        var c = (int[])hand.Clone();
        c[cut]--;
        var shape = new Shape { shanten = MahjongRules.Shanten(c, melds) };
        for (int k = 0; k < 34; k++)
        {
            if (seen[k] >= 4) continue;
            c[k]++;
            if (MahjongRules.Shanten(c, melds) < shape.shanten) shape.tiles += 4 - seen[k];
            c[k]--;
        }
        return shape;
    }

    // シャンテン数を変えずに、形だけが悪くなる（もともと狭ければ、よくなるものも）替え方。ほかの条件が動かないよう、
    // ドラ・現物・切る牌には触らず、中張牌どうし・端の牌どうしで替える
    public static List<ShapeChange> ShapeOnly(PaifuGame game, ReviewDecision d)
    {
        var picks = new List<ShapeChange>();
        try
        {
            PaifuRound round = Copy(game, d);
            Shape now = ShapeOf(game, d, round);
            if (now == null || now.tiles == 0) return picks;
            int cut = BestCut(d), kind;
            bool red;
            int[] seen = Seen34(game, round);
            List<int> mine = Hand(round).Select(h => h.Key).ToList();
            int[] hand = MahjongRules.Counts(mine);
            var keep = new HashSet<int> { cut };
            if (d.played < d.options.Count && Read(d.options[d.played].pai, out kind, out red)) keep.Add(kind);
            foreach (int t in round.dora.Take(DoraShown(game, round)))
                if (Read(AnswerParser.NextDora(MjaiFeeder.Tile(t, false), game.sanma), out kind, out red)) keep.Add(kind);
            foreach (int seat in round.events.Where(e => e.type == "riichi" && e.seat != 0).Select(e => e.seat).Distinct())
                keep.UnionWith(MahjongGameManager.SafeKinds(round, round.events.Count, seat));

            var found = new List<ShapeChange>();
            for (int from = 0; from < 27; from++)
            {
                if (hand[from] == 0 || keep.Contains(from) || mine.Where(t => t / 4 == from).All(t => game.red && IsRedId(t))) continue;
                for (int to = from - 2; to <= from + 2; to++)
                {
                    if (to == from || to < 0 || to / 9 != from / 9 || keep.Contains(to) || seen[to] >= 4) continue;
                    if (MahjongRules.IsYaochu(from) != MahjongRules.IsYaochu(to)) continue;
                    hand[from]--; seen[from]--; hand[to]++; seen[to]++;
                    Shape next = Look(hand, cut, seen);
                    if (next.shanten == now.shanten && next.tiles > 0 && next.tiles != now.tiles)
                    {
                        // ほかの牌を切ればもっと進む形になるなら、形だけの違いではない
                        bool deeper = false;
                        for (int k = 0; k < 34 && !deeper; k++)
                        {
                            if (hand[k] == 0) continue;
                            hand[k]--;
                            deeper = MahjongRules.Shanten(hand, (13 - hand.Sum()) / 3) < now.shanten;
                            hand[k]++;
                        }
                        if (!deeper) found.Add(new ShapeChange { from = MjaiFeeder.Tile(from * 4 + 1, false), to = MjaiFeeder.Tile(to * 4 + 1, false), before = now.tiles, after = next.tiles });
                    }
                    hand[from]++; seen[from]++; hand[to]--; seen[to]--;
                }
            }
            Func<ShapeChange, bool> usable = f => ChangeHand(game, Copy(game, d), f.from, f.to) == ""; // 赤でない5が残っていないときなどは使わない
            // 少し悪くなるものと、はっきり悪くなるものを1つずつ
            foreach (float goal in new[] { 0.7f, 0.4f })
            {
                int most = picks.Count == 0 ? now.tiles : picks[0].after;
                ShapeChange pick = found.Where(f => f.after < most).OrderBy(f => Math.Abs(f.after - goal * now.tiles)).FirstOrDefault(usable);
                if (pick != null) picks.Add(pick);
            }
            ShapeChange good = now.tiles > 8 ? null : found.Where(f => f.after > now.tiles).OrderBy(f => Math.Abs(f.after - 2f * now.tiles)).FirstOrDefault(usable);
            if (good != null) picks.Add(good);
        }
        catch (Exception e) { Debug.LogWarning("形だけ変える例を作れませんでした: " + e.Message); }
        return picks;
    }

    // 1枚目のドラ表示牌の差し替え
    private static string ChangeDora(PaifuGame game, PaifuRound round, string to)
    {
        int kind;
        bool red;
        string error = ReadNew(game, to, out kind, out red);
        if (error != "") return error;
        int old = round.dora[0];
        if (kind == old / 4 && red == (game.red && IsRedId(old))) return "同じドラ表示牌です";

        HashSet<int> seen = Seen(game, round);
        seen.Remove(old);
        int id;
        error = Take(game, kind, red, seen, out id);
        if (error != "") return error;
        round.dora[0] = id;
        return "";
    }

    // ---- 自分で決める条件（点数・局） ----
    private static string ChangeTable(PaifuGame game, PaifuRound round, AskTest test)
    {
        bool moved = false;
        if (test.kyokuTo > 0 && test.kyokuTo - 1 != round.kyoku)
        {
            int seats = round.scores.Length, to = test.kyokuTo - 1;
            if (to >= seats * 4) return "局の指定を読み取れません";
            // 親と席の並びはそのままで、何局目かだけを替える（起家をずらす）
            int dealer = (round.first + round.kyoku) % seats;
            round.first = ((dealer - to) % seats + seats) % seats;
            round.kyoku = to;
            moved = true;
        }
        if (test.delta != null && test.delta.Any(v => v != 0)) return ChangeScores(game, round, test.delta);
        return moved ? "" : "条件が変わっていません";
    }

    // 点数の増減。delta は席の順（0が自分）
    private static string ChangeScores(PaifuGame game, PaifuRound round, int[] delta)
    {
        int seats = round.scores.Length;
        if (delta == null || delta.Length != seats) return "点数の指定を読み取れません";
        if (delta.Any(v => v % 100 != 0)) return "点数は100点単位で指定してください";
        if (delta.Sum(v => (long)v) != 0) return "点数の増減の合計が0ではありません";
        if (delta.All(v => v == 0)) return "点数が変わっていません";
        int deposit = game.Table.deposit;
        for (int i = 0; i < seats; i++)
        {
            long score = (long)round.scores[i] + delta[i];
            long left = score - (round.events.Any(e => e.seat == i && e.type == "riichi") ? deposit : 0);
            if (score < 0 || left < 0) return "持ち点がマイナスになります";
            if (score > 1000000) return "点数が大きすぎます";
        }
        for (int i = 0; i < seats; i++) round.scores[i] += delta[i];
        return "";
    }
}
