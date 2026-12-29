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

2026-12-28  Miai Scouter の集計・検討・ドリルを、Unity（C#）用に書き直したもの
*/
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

// Miai Scouter と同じ集計。検討結果と牌譜から、状況別・期間別の数字を作る
//   状況の分け方、悪手・大悪手の数え方、良化・悪化の判定は Miai Scouter v0.12.1 に合わせている
public static class Scout
{
    public class Round
    {
        public int index, kyoku, honba, outcome, delta, rank, reaches; // reaches: リーチした相手の数
        public bool oya, allLast, reached, furo;
        public Game game;
    }

    public class Fact
    {
        public Game game;
        public Round round;
        public ReviewDecision d;
        public int category, state, threat; // それぞれ Groups の並びの番号
    }

    public class Game
    {
        public string file;
        public DateTime played;
        public bool hanchan, sanma;
        public int Seats { get { return sanma ? 3 : 4; } }
        public int rank, score; // 途中で抜けた対局は rank が0
        public string RankText { get { return rank == 0 ? "途中" : rank + "位"; } }
        public readonly List<Round> rounds = new List<Round>();
        public readonly List<Fact> facts = new List<Fact>();
    }

    public class Situation
    {
        public string label;
        public Func<Fact, bool> match;
        public Situation(string label, Func<Fact, bool> match) { this.label = label; this.match = match; }
    }

    public class Group
    {
        public string title;
        public Situation[] items;
    }

    public const int TsumoWin = 0, RonWin = 1, DealIn = 2, TsumoLost = 3, Yoko = 4, Draw = 5;
    public static readonly string[] Outcomes = { "ツモ和了", "ロン和了", "放銃", "被ツモ", "横移動", "流局" };

    private static Group Pick(string title, Func<Fact, int> value, params string[] labels)
    {
        return new Group { title = title, items = labels.Select((label, i) => new Situation(label, f => value(f) == i)).ToArray() };
    }

    public static readonly Group[] Groups =
    {
        Pick("判断の種類", f => f.category, "通常の打牌", "リーチ判断", "鳴き判断（鳴き/スルー）", "カン判断", "和了判断"),
        Pick("相手の脅威・押し引き", f => f.threat, "相手のリーチ・副露なし", "相手の副露あり（リーチなし）", "1人からリーチ", "2人以上からリーチ"),
        Pick("自分の手", f => f.state, "門前（リーチ前）", "副露している", "リーチ中（宣言牌を含む）"),
        Pick("巡目", f => f.d.turn <= 6 ? 0 : f.d.turn <= 12 ? 1 : 2, "序盤（1〜6巡）", "中盤（7〜12巡）", "終盤（13巡〜）"),
        Pick("親・子", f => f.round.oya ? 0 : 1, "親番", "子番"),
        new Group
        {
            title = "局の結果・順位など（重複あり）",
            items = new[]
            {
                new Situation("リーチを受けた場面ぜんぶ", f => f.d.threats > 0),
                new Situation("オーラス", f => f.round.allLast),
                new Situation("放銃した局", f => f.round.outcome == DealIn),
                new Situation("自分が和了した局", f => f.round.outcome == TsumoWin || f.round.outcome == RonWin),
                new Situation("横移動・被ツモの局", f => f.round.outcome == TsumoLost || f.round.outcome == Yoko),
                new Situation("流局した局", f => f.round.outcome == Draw),
                new Situation("1位で始まった局", f => f.round.rank == 1),
                new Situation("2位で始まった局", f => f.round.rank == 2),
                new Situation("3位で始まった局", f => f.round.rank == 3),
                new Situation("4位で始まった局", f => f.round.rank == 4)
            }
        }
    };

    public static readonly Situation[] All = Groups.SelectMany(g => g.items).ToArray();

    // Groups の順番で数えた番号（All の中の位置）
    public const int Dahai = 0, Riichi = 1, Furo = 2, OwnFuro = 10, Early = 12, Mid = 13, Late = 14, Oya = 15, Ko = 16, VsReach = 17, AllLast = 18, DealInRound = 19;

    // ---- 対局1つぶん ----
    public static Game Read(string file, PaifuGame paifu, ReviewData review)
    {
        var game = new Game
        {
            file = file, hanchan = paifu.hanchan, sanma = paifu.sanma, score = paifu.finalScores[0],
            rank = paifu.finished ? paifu.MyRank() : 0,
            played = PlayedAt(file, paifu.date)
        };
        var firstCall = new List<int>(); // 相手が最初に鳴いたのは何手目か
        for (int i = 0; i < paifu.rounds.Count; i++)
        {
            PaifuRound r = paifu.rounds[i];
            game.rounds.Add(ReadRound(r, i, game));
            int call = r.events.FindIndex(e => e.seat != 0 && IsCall(e));
            firstCall.Add(call < 0 ? int.MaxValue : call);
        }
        foreach (ReviewDecision d in review.decisions)
        {
            if (!d.Judged || d.round >= game.rounds.Count) continue;
            game.facts.Add(new Fact
            {
                game = game, d = d, round = game.rounds[d.round], category = Category(d),
                state = d.options[0].type == "reach_dahai" ? 2 : d.state == 1 ? 1 : d.state == 2 ? 2 : 0,
                threat = d.threats >= 2 ? 3 : d.threats == 1 ? 2 : d.step > firstCall[d.round] ? 1 : 0
            });
        }
        return game;
    }

    private static bool IsCall(PaifuEvent e) { return e.type == "chi" || e.type == "pon" || e.type == "kan"; }

    private static DateTime PlayedAt(string file, string date)
    {
        DateTime t;
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(file), "yyyyMMdd_HHmmss", culture, System.Globalization.DateTimeStyles.None, out t)) return t;
        return DateTime.TryParseExact(date, "yyyy/MM/dd HH:mm", culture, System.Globalization.DateTimeStyles.None, out t) ? t : DateTime.MinValue;
    }

    private static Round ReadRound(PaifuRound r, int index, Game game)
    {
        var round = new Round
        {
            game = game, index = index, kyoku = r.kyoku, honba = r.honba, oya = (r.kyoku + r.first) % game.Seats == 0,
            allLast = r.kyoku >= (game.hanchan ? 2 : 1) * game.Seats - 1,
            rank = 1 + Enumerable.Range(1, r.scores.Length - 1).Count(i => r.scores[i] > r.scores[0]),
            reached = r.events.Any(e => e.type == "discard" && e.flag && e.seat == 0),
            furo = r.events.Any(e => e.seat == 0 && IsCall(e)),
            reaches = r.events.Where(e => e.type == "discard" && e.flag && e.seat != 0).Select(e => e.seat).Distinct().Count(),
            delta = r.delta[0] - (r.events.Any(e => e.type == "riichi" && e.seat == 0) ? 1000 : 0)
        };
        var wins = r.events.Where(e => e.type == "hora").ToList(); // from が負ならツモ
        PaifuEvent mine = wins.FirstOrDefault(e => e.seat == 0);
        round.outcome = wins.Count == 0 ? Draw
            : mine != null ? (mine.from < 0 ? TsumoWin : RonWin)
            : wins.Any(e => e.from == 0) ? DealIn
            : wins.Any(e => e.from < 0) ? TsumoLost : Yoko;
        return round;
    }

    private static int Category(ReviewDecision d)
    {
        Func<string, bool> has = t => d.options.Any(o => o.type == t);
        if (has("hora")) return 4;
        if (has("reach")) return 1;
        if (has("chi") || has("pon") || has("daiminkan")) return 2;
        return has("kakan") || has("ankan") ? 3 : 0;
    }

    // ---- 合計 ----
    public class Tally
    {
        public int n, bad, major, miss;
        public float loss, majorLoss, close; // loss は悪手の損の合計（pt）
        public float all;                    // 悪手でない損も入れた合計。評価に使う

        public Tally(IEnumerable<Fact> facts)
        {
            foreach (Fact f in facts)
            {
                n++;
                close += f.d.Closeness;
                all += f.d.Loss;
                if (!f.d.Matched) miss++;
                if (!f.d.Bad) continue;
                bad++;
                loss += f.d.Loss;
                if (!f.d.Major) continue;
                major++;
                majorLoss += f.d.Loss;
            }
        }

        public float BadRate { get { return 100f * bad / Mathf.Max(1, n); } }
        public float MajorRate { get { return 100f * major / Mathf.Max(1, n); } }
        public float MissRate { get { return 100f * miss / Mathf.Max(1, n); } }
        public float Agreement { get { return 100f * close / Mathf.Max(1, n); } }
        public float Average { get { return all / Mathf.Max(1, n); } }
        public float LossPer100 { get { return 100f * loss / Mathf.Max(1, n); } }
    }

    // ---- 成長 ----
    public class Metric
    {
        public string label, unit, format;
        public int sign;                 // 大きいほど良ければ1、小さいほど良ければ-1
        public Func<Game, Tally, float> value;
    }

    public static readonly Metric[] Metrics =
    {
        new Metric { label = "一致度", unit = "%", format = "0.0", sign = 1, value = (g, t) => t.Agreement },
        new Metric { label = "悪手率", unit = "%", format = "0.0", sign = -1, value = (g, t) => t.BadRate },
        new Metric { label = "大悪手率", unit = "%", format = "0.00", sign = -1, value = (g, t) => t.MajorRate },
        new Metric { label = "損失pt/100手", unit = "", format = "0.00", sign = -1, value = (g, t) => t.LossPer100 },
        new Metric { label = "平均着順", unit = "位", format = "0.00", sign = -1, value = (g, t) => g.rank }
    };

    public struct Cell
    {
        public bool has;        // 値があるか
        public float value;
        public float error;     // ばらつきの大きさ（2乗）。数が足りなければ負
        public int bad, n;
    }

    // 対局の集まりの数字。ばらつきは1戦ごとの差から出す
    public static Cell Measure(Metric m, List<Game> games)
    {
        var played = games.Where(g => g.facts.Count > 0 && (m.unit != "位" || g.rank > 0)).ToList();
        if (played.Count == 0) return new Cell { error = -1f };
        List<float> each = played.Select(g => m.value(g, new Tally(g.facts))).ToList();
        var cell = new Cell { has = true, error = -1f, n = played.Count };
        cell.value = m.unit == "位" ? each.Average() : m.value(null, new Tally(played.SelectMany(g => g.facts)));
        if (each.Count >= 3)
        {
            float mean = each.Average();
            cell.error = each.Sum(v => (v - mean) * (v - mean)) / (each.Count - 1) / each.Count;
        }
        return cell;
    }

    // 場面ごとの悪手率。30回未満は参考
    public static Cell Measure(Situation s, List<Game> games)
    {
        var t = new Tally(games.SelectMany(g => g.facts).Where(s.match));
        if (t.n == 0) return new Cell { error = -1f };
        float p = t.bad / (float)t.n;
        return new Cell { has = true, value = 100f * p, bad = t.bad, n = t.n, error = t.n >= 30 ? 10000f * Mathf.Max(p * (1f - p), 1f / t.n) / t.n : -1f };
    }

    public const int Unknown = 0, Good = 1, Worse = 2, Flat = 3;

    // ばらつきの範囲に収まる差は「横ばい」にする
    public static int Judge(Cell now, Cell before, int sign, out float diff)
    {
        diff = now.value - before.value;
        if (!now.has || !before.has || now.error < 0f || before.error < 0f) return Unknown;
        if (Mathf.Abs(diff) < 1e-6f || diff * diff < now.error + before.error) return Flat;
        return diff * sign > 0f ? Good : Worse;
    }
}
