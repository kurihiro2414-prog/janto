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
2027-01-01  候補の作り方を仮説検証でも使えるように分け、リーチの候補に宣言牌を入れた
2027-01-01  リーチの宣言牌の表示、実際に切った牌の表示、解析し直し、AIの回答がある場面の印
*/
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

// 牌譜をMiaiで検討した結果（JSONで保存する）
[Serializable]
public class ReviewOption
{
    public string type, pai = "", used = ""; // used は鳴きで手から出す牌
    public bool tsumogiri;
    public float p;    // Miaiがこれを選ぶ確率
    public float loss; // 一番の候補と比べた損（pt）。0以下
}

[Serializable]
public class ReviewDecision
{
    public int round, step;     // 何局目の、何手進めた場面か
    public int turn;            // 自分の何巡目か
    public int kind;            // MahjongGameManager.ReviewKinds の番号
    public int state;           // 0:門前 1:副露中 2:リーチ後
    public int threats;         // リーチしている相手の数
    public int played = -1;     // 実際に選んだ候補。-1なら判定しない
    public List<ReviewOption> options = new List<ReviewOption>(); // 確率の高い順

    public bool Judged { get { return played >= 0 && options.Count > 1; } }
    public bool Matched { get { return Judged && options[played].p >= options[0].p; } }
    public bool Bad { get { return Judged && options[played].p < 0.01f; } }      // 悪手：Miaiが1%未満でしか選ばない
    public static float MajorAt = 1f;                                            // 大悪手とみなす損（pt）。レポートの絞り込みで変えられる
    public bool Major { get { return Bad && Loss >= MajorAt - 0.05f; } }         // 0.1pt単位に四捨五入して比べる
    public float Loss { get { return Judged ? Mathf.Max(0f, -options[played].loss) : 0f; } }
    public float Closeness { get { return Judged ? options[played].p / options[0].p : 0f; } }
}

[Serializable]
public class ReviewData
{
    public string date, engine;
    public int skipped; // Miaiが扱えず、途中で止めた局の数
    public List<ReviewDecision> decisions = new List<ReviewDecision>();
}

// 検討の計算。画面には触らないので別スレッドで動かす
public static class Reviewer
{
    public static ReviewData Run(PaifuGame game, Action<int> progress, Func<bool> stop, string bot = MiaiEngine.Bot)
    {
        var data = new ReviewData { date = game.date, engine = MiaiEngine.ModelName(game.sanma) + " " + bot };
        YakuBook.ReviewThread = true;
        try { return RunRounds(game, 0, game.rounds.Count, data, progress, stop); }
        finally { YakuBook.ReviewThread = false; }
    }

    // from局目から to局目の手前までを検討して、data に足す。途中でやめたら null
    public static ReviewData RunRange(PaifuGame game, int from, int to, ReviewData data, Action<int> progress, Func<bool> stop)
    {
        YakuBook.ReviewThread = true;
        try { return RunRounds(game, from, to, data, progress, stop); }
        finally { YakuBook.ReviewThread = false; }
    }

    // どちらのMiaiで採点した結果か
    public static string BotOf(ReviewData data) { return data.engine != null && data.engine.EndsWith(" " + MiaiEngine.TopBot) ? MiaiEngine.TopBot : MiaiEngine.Bot; }

    private static ReviewData RunRounds(PaifuGame game, int from, int to, ReviewData data, Action<int> progress, Func<bool> stop)
    {
        for (int r = from; r < to; r++)
        {
            progress(r);
            // 1局で扱えない場面が出ても、ほかの局には影響しないように局ごとに開く
            using (var session = new MiaiEngine.Session(PaifuGame.FromFirst(0, game.First(), game.finalScores.Length), !game.hanchan, game.sanma, BotOf(data)))
            {
                try { ReviewRound(game, r, session, data, stop); }
                catch (Exception e)
                {
                    data.skipped++;
                    Debug.LogWarning("検討を途中で止めた局があります: " + (r + 1) + "局目 " + e.Message);
                }
            }
            if (stop()) return null;
        }
        return data;
    }

    private static void ReviewRound(PaifuGame game, int index, MiaiEngine.Session session, ReviewData data, Func<bool> stop)
    {
        PaifuRound round = game.rounds[index];
        TableRule table = game.Table; // 持ち点やカンドラを変えたルールは、対局のときと同じ渡し方をする
        var feeder = new MjaiFeeder(round, 0, game.red, table.start - TableRule.Standard(game.sanma).start, table.kanDora == 1);
        var events = new List<string> { "{\"type\":\"start_game\"}", feeder.Start() };
        var hand = round.hands.GetRange(0, 13);
        int turn = 1, calls = 0;
        bool riichi = false;
        var others = new HashSet<int>(); // リーチしている相手

        for (int i = 0; i < round.events.Count; i++)
        {
            if (stop()) return;
            PaifuEvent e = round.events[i];
            feeder.Add(e, events);

            // 自分が選ぶ場面かもしれないところだけ計算する
            bool ask;
            if (e.seat == 0)
            {
                ask = e.type == "draw" || e.type == "rinshan" || e.type == "kitadraw" || e.type == "chi" || e.type == "pon";
                if (e.type == "draw" || e.type == "rinshan" || e.type == "kitadraw") hand.Add(e.tile);
                if (e.type == "discard" || e.type == "kakan" || e.type == "kita") hand.Remove(e.tile);
                if (e.type == "discard") turn++;
                foreach (int t in e.tiles) hand.Remove(t);
                if (e.type == "chi" || e.type == "pon" || e.type == "kan") calls++;
                if (e.type == "riichi") riichi = true;
            }
            else
            {
                if (e.type == "riichi") others.Add(e.seat);
                ask = e.type == "discard" && MightClaim(hand, e.tile, !game.sanma && e.seat == 3) || (e.type == "kakan" || e.type == "kita" || e.type == "ankan") && MahjongRules.Waits(hand).Contains(e.tile / 4);
            }
            if (!ask) continue;

            MiaiReply reply = session.Feed(events, true);
            events.Clear();
            if (!reply.acted || reply.top_k.Count == 0) continue;
            AddDecision(game, index, i, reply, data, new ReviewDecision
            {
                round = index, step = i + 1, turn = turn,
                state = riichi ? 2 : calls > 0 ? 1 : 0, threats = others.Count
            });
        }
    }

    private static bool MightClaim(List<int> hand, int tile, bool fromLeft)
    {
        int k = tile / 4;
        int[] c = MahjongRules.Counts(hand);
        if (c[k] >= 2) return true;
        if (fromLeft && k < 27)
        {
            int n = k % 9;
            if (n >= 2 && c[k - 1] > 0 && c[k - 2] > 0 || n >= 1 && n <= 7 && c[k - 1] > 0 && c[k + 1] > 0 || n <= 6 && c[k + 1] > 0 && c[k + 2] > 0) return true;
        }
        return MahjongRules.Waits(hand).Contains(k);
    }

    // 評価値1あたりのpt
    internal static float Unit(MiaiReply reply, bool sanma, string bot) { return reply.temperature * MiaiEngine.PtPerUnit(sanma, bot); }

    // 返事を候補にする（確率の高い順）。リーチは宣言牌をまとめて1つにする。仮説検証（Probe）でも使う
    internal static List<ReviewOption> MainOptions(MiaiReply reply, float unit)
    {
        var normal = reply.top_k.Where(o => o.mjai.type != "reach_dahai").ToList();
        var declare = reply.top_k.Where(o => o.mjai.type == "reach_dahai").ToList();

        var worth = new List<KeyValuePair<ReviewOption, float>>();
        foreach (MiaiOption o in normal) worth.Add(new KeyValuePair<ReviewOption, float>(ToOption(o, o.mjai.type), unit * o.logit));
        if (declare.Count > 0)
        {
            float top = declare.Max(o => o.logit), sum = 0f, mean = 0f;
            foreach (MiaiOption o in declare)
            {
                float w = Mathf.Exp(o.logit - top);
                sum += w;
                mean += w * o.logit;
            }
            // 宣言牌は、候補の中で一番評価が高いもの
            string pai = declare.First(o => o.logit >= top).mjai.pai ?? "";
            var reach = new ReviewOption { type = "reach", pai = pai, p = declare.Sum(o => o.prob) };
            worth.Add(new KeyValuePair<ReviewOption, float>(reach, unit * mean / sum));
        }
        return Sorted(worth);
    }

    // 宣言牌選びの候補
    internal static List<ReviewOption> DeclareOptions(MiaiReply reply, float unit)
    {
        var declare = reply.top_k.Where(o => o.mjai.type == "reach_dahai").ToList();
        float all = declare.Sum(o => o.prob);
        return Sorted(declare.Select(o =>
        {
            ReviewOption option = ToOption(o, "reach_dahai");
            option.p = all > 0f ? o.prob / all : 0f;
            return new KeyValuePair<ReviewOption, float>(option, unit * o.logit);
        }).ToList());
    }

    // 本家と同じ数え方：リーチは宣言牌をまとめて1つの候補にし、宣言牌選びは別の判断として数える
    private static void AddDecision(PaifuGame game, int index, int at, MiaiReply reply, ReviewData data, ReviewDecision d)
    {
        float unit = Unit(reply, game.sanma, BotOf(data));
        d.options.AddRange(MainOptions(reply, unit));

        List<PaifuEvent> events = game.rounds[index].events;
        PaifuEvent scene = events[at];
        PaifuEvent next = at + 1 < events.Count ? events[at + 1] : null;
        bool own = scene.seat == 0 && scene.type != "discard";
        bool reached = own && next != null && next.type == "discard" && next.flag;

        if (own) d.played = next == null ? -1 : FindOwn(d.options, next, scene, game.red);
        else d.played = FindAnswer(d.options, events, at, game.rounds[index].results, game.red);

        ReviewOption best = d.options[0], made = d.played >= 0 ? d.options[d.played] : best;
        Func<string, bool> either = t => best.type == t || made.type == t;
        d.kind = either("hora") || !own && d.options.Any(o => o.type == "hora") ? 3
               : either("reach") ? 1
               : either("ankan") || either("kakan") ? 4
               : own ? 0 : 2;
        if (d.options.Count > 1) data.decisions.Add(d);

        if (!reached || reply.top_k.Count(o => o.mjai.type == "reach_dahai") < 2) return;
        var pick = new ReviewDecision { round = d.round, step = d.step, turn = d.turn, kind = 0, state = d.state, threats = d.threats };
        pick.options.AddRange(DeclareOptions(reply, unit));
        pick.played = FindDiscard(pick.options, next, scene, game.red);
        data.decisions.Add(pick);
    }

    private static ReviewOption ToOption(MiaiOption o, string type)
    {
        return new ReviewOption
        {
            type = type, pai = o.mjai.pai ?? "", tsumogiri = o.mjai.tsumogiri, p = o.prob,
            used = o.mjai.consumed == null ? "" : string.Join(" ", o.mjai.consumed.OrderBy(t => t))
        };
    }

    // 確率の高い順に並べて、一番の候補と比べた損を入れる
    private static List<ReviewOption> Sorted(List<KeyValuePair<ReviewOption, float>> worth)
    {
        var order = worth.OrderByDescending(o => o.Key.p).ToList();
        foreach (var o in order) o.Key.loss = Mathf.Min(0f, o.Value - order[0].Value);
        return order.Select(o => o.Key).ToList();
    }

    private static int FindDiscard(List<ReviewOption> options, PaifuEvent e, PaifuEvent scene, bool red)
    {
        string pai = MjaiFeeder.Tile(e.tile, red);
        bool tsumogiri = e.tile == scene.tile && (scene.type == "draw" || scene.type == "rinshan" || scene.type == "kitadraw");
        return options.FindIndex(o => (o.type == "dahai" || o.type == "reach_dahai") && o.pai == pai && o.tsumogiri == tsumogiri);
    }

    private static int FindOwn(List<ReviewOption> options, PaifuEvent e, PaifuEvent scene, bool red)
    {
        if (e.seat != 0) return -1;
        if (e.type == "discard") return e.flag ? options.FindIndex(o => o.type == "reach") : FindDiscard(options, e, scene, red);
        if (e.type == "hora") return options.FindIndex(o => o.type == "hora");
        if (e.type == "kita") return options.FindIndex(o => o.type == "kita");
        if (e.type == "kyushu") return options.FindIndex(o => o.type == "ryukyoku");
        if (e.type == "kakan") return options.FindIndex(o => o.type == "kakan" && MjaiFeeder.Kind(o.pai) == e.tile / 4);
        if (e.type == "ankan") return options.FindIndex(o => o.type == "ankan" && MjaiFeeder.Kind(o.used.Split(' ')[0]) == e.tile / 4);
        return -1;
    }

    // ほかの人の打牌への答え。先に別の人が鳴いた・和了したために選べなかったときは判定しない
    private static int FindAnswer(List<ReviewOption> options, List<PaifuEvent> events, int at, List<string> results, bool red)
    {
        int i = at + 1;
        while (i < events.Count && (events[i].type == "riichi" || events[i].type == "flower")) i++;
        int pass = options.FindIndex(o => o.type == "none");
        if (i >= events.Count)
        {
            string result = results.Count > 0 ? results[0] : "";
            return result.StartsWith("流") || result.StartsWith("途中") && !result.Contains("三家和") ? pass : -1;
        }

        for (int j = i; j < events.Count && events[j].type == "hora"; j++)
            if (events[j].seat == 0) return options.FindIndex(o => o.type == "hora");

        PaifuEvent e = events[i];
        if (e.seat == 0 && (e.type == "chi" || e.type == "pon" || e.type == "kan"))
        {
            string type = e.type == "kan" ? "daiminkan" : e.type;
            string used = string.Join(" ", e.tiles.Select(t => MjaiFeeder.Tile(t, red)).OrderBy(t => t));
            return options.FindIndex(o => o.type == type && o.used == used);
        }
        int taken = Priority(e.type);
        return options.Where(o => o.type != "none").All(o => Priority(o.type) >= taken) ? pass : -1;
    }

    private static int Priority(string type)
    {
        return type == "hora" ? 3 : type == "pon" || type == "kan" || type == "daiminkan" ? 2 : type == "chi" ? 1 : 0;
    }
}

// 検討の実行と、牌譜画面への表示
public partial class MahjongGameManager
{
    private const string AutoReviewKey = "autoReview";
    public static readonly string[] ReviewKinds = { "打牌", "リーチ判断", "鳴き判断", "和了判断", "カン判断" };

    private static readonly Color BadColor = new Color(1f, 0.72f, 0.35f, 1f), MajorColor = new Color(1f, 0.42f, 0.38f, 1f);

    private readonly List<string> reviewQueue = new List<string>(); // 検討待ち（先頭が検討中）。ReviewKey の形
    private string replayBot = MiaiEngine.Bot;  // 再生画面で見ている方
    private string wantedBot;                   // 押して、結果を待っている方
    private static readonly Color TopColor = new Color(0.66f, 0.17f, 0.17f, 1f), SafeColor = new Color(0.14f, 0.47f, 0.27f, 1f);
    private readonly Dictionary<string, ReviewData> reviewCache = new Dictionary<string, ReviewData>();
    private volatile string reviewProgress = "";
    private volatile bool reviewStop;
    private bool reviewRunning;
    private string reviewError;

    private ReviewData replayReview;
    private string replayFile;
    private RectTransform reviewPanel, reviewSide; // reviewSide：いま描いている左か右の表
    private readonly List<GameObject> tableToggles = new List<GameObject>();

    private static string ReviewFolder { get { return Path.Combine(DataFolder, "review"); } }
    private static string TopReviewFolder { get { return Path.Combine(DataFolder, "review_a"); } }
    // C（ラス回避）の結果はこれまでの場所、A（トップ取り）は別のフォルダ
    private static string ReviewPath(string paifuFile, string bot = MiaiEngine.Bot)
    {
        return Path.Combine(bot == MiaiEngine.TopBot ? TopReviewFolder : ReviewFolder, Path.GetFileName(paifuFile));
    }
    private static string ReviewKey(string paifuFile, string bot) { return bot == MiaiEngine.TopBot ? paifuFile + "|" + bot : paifuFile; }

    // 検討済みなら結果を返す
    private ReviewData LoadReview(string paifuFile, string bot = MiaiEngine.Bot)
    {
        if (!Reviewable(paifuFile)) return null;
        string path = ReviewPath(paifuFile, bot);
        ReviewData data;
        if (reviewCache.TryGetValue(path, out data)) return data;
        if (!File.Exists(path) || !File.Exists(paifuFile)) return null;
        try { data = JsonUtility.FromJson<ReviewData>(File.ReadAllText(path)); }
        catch (Exception e)
        {
            Debug.LogWarning("検討結果を読めませんでした: " + path + "\n" + e.Message);
            return null;
        }
        reviewCache[path] = data;
        return data;
    }

    private void RequestReview(string paifuFile, string bot = MiaiEngine.Bot)
    {
        string key = ReviewKey(paifuFile, bot);
        if (reviewQueue.Contains(key)) return;
        reviewQueue.Add(key);
        RunNextReview();
    }

    // 画面を止めずに、1つずつ順番に検討する
    private async void RunNextReview()
    {
        if (reviewRunning) return;
        reviewRunning = true;
        bool saved = false;
        try
        {
            while (reviewQueue.Count > 0 && !reviewStop)
            {
                string key = reviewQueue[0];
                int cut = key.IndexOf('|');
                string file = cut < 0 ? key : key.Substring(0, cut), bot = cut < 0 ? MiaiEngine.Bot : key.Substring(cut + 1);
                PaifuGame game = LoadPaifu(file);
                ReviewData data = null;
                if (game != null)
                {
                    Task<bool> loading = UseMiai(game.sanma);
                    if (loading == null || !await loading)
                    {
                        reviewError = "Miaiを読み込めませんでした（" + MiaiEngine.Error + "）";
                        reviewQueue.Clear();
                        break;
                    }
                    int total = game.rounds.Count;
                    Action<int> progress = r => reviewProgress = "検討中 " + (r + 1) + "/" + total + "局";
                    int from = 0;
                    LiveReview live;
                    if (bot == MiaiEngine.Bot && liveReviews.TryGetValue(file, out live)) // 裏の検討は C
                    {
                        // 対局中に済ませた局は、そのまま使う
                        progress(Math.Min(live.queued, total - 1));
                        try
                        {
                            await live.task;
                            if (live.queued <= total) { data = live.data; from = live.queued; }
                        }
                        catch (Exception e) { Debug.LogWarning("裏の検討に失敗したので、最初から検討します: " + e.Message); }
                        liveReviews.Remove(file);
                    }
                    if (data == null) data = await Task.Run(() => Reviewer.Run(game, progress, () => reviewStop, bot));
                    else if (from < total) data = await Task.Run(() => Reviewer.RunRange(game, from, total, data, progress, () => reviewStop));
                }
                if (reviewStop) return;
                if (data != null && File.Exists(file))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(ReviewPath(file, bot)));
                    File.WriteAllText(ReviewPath(file, bot), JsonUtility.ToJson(data));
                    reviewCache[ReviewPath(file, bot)] = data;
                    scoutCache.Remove(file); // 解析し直したときは、レポートも読み直す
                    saved = true;
                }
                reviewQueue.RemoveAt(0);
            }
        }
        catch (Exception e)
        {
            reviewError = "検討できませんでした（" + e.Message + "）";
            Debug.LogWarning(reviewError);
            reviewQueue.Clear();
        }
        finally
        {
            reviewRunning = false;
            reviewProgress = "";
            if (saved) RequestSync();
        }
    }

    private static string Percent(float part, float whole) { return whole <= 0f ? "-" : (100f * part / whole).ToString("0.0") + "%"; }

    // 評価。1打あたりの平均の損（pt）で決める。悪手でない小さな損も入れる
    // 線は、雀豪の東風戦49戦（平均0.074、まん中0.066）とCPU（最強0.115、つよい0.131、よわい0.249）の結果から決めた
    private static readonly string[] GradeNames = { "S+", "S", "S-", "A+", "A", "A-", "B+", "B", "B-", "C+", "C", "C-", "D", "E" };
    private static readonly float[] GradeLines = { 0.020f, 0.030f, 0.040f, 0.050f, 0.062f, 0.075f, 0.090f, 0.105f, 0.120f, 0.140f, 0.165f, 0.200f, 0.280f };

    private static string Grade(float loss, int count, bool sanma)
    {
        if (count < 10) return "-";      // 判断が少なすぎる
        loss = Mathf.Round(loss * 1000f) / 1000f; // 画面に出す数字と食い違わないように
        if (sanma) loss /= 1.5f;         // 三麻は同じ強さでも損が大きく出る
        int i = 0;
        while (i < GradeLines.Length && loss > GradeLines[i]) i++;
        return GradeNames[i];
    }

    private static Color GradeColor(string grade)
    {
        switch (grade[0])
        {
            case 'S': return new Color(1f, 0.84f, 0.36f, 1f);
            case 'A': return new Color(1f, 0.56f, 0.38f, 1f);
            case 'B': return new Color(0.55f, 0.86f, 0.52f, 1f);
            case 'C': return new Color(0.50f, 0.76f, 1f, 1f);
        }
        return new Color(0.72f, 0.74f, 0.80f, 1f);
    }

    private static string ReviewSummary(List<ReviewDecision> decisions)
    {
        var judged = decisions.Where(d => d.Judged).ToList();
        if (judged.Count == 0) return "判断する場面なし";
        return "一致度 " + Percent(judged.Sum(d => d.Closeness), judged.Count) + "　悪手 " + judged.Count(d => d.Bad) + "　大悪手 " + judged.Count(d => d.Major);
    }

    // ---- 検討できる対局 ----
    // どのルール、どの相手の対局でもできる。できないのは、積み込めるデバッグの対局だけ（理由を返す）
    // Miaiは普通のルールの打ち方なので、変えたルールでは目安。扱えない局は飛ばす
    private static string ReviewBlock(PaifuGame g)
    {
        if (g.debug) return "デバッグ";
        return "";
    }

    private readonly Dictionary<string, bool> reviewable = new Dictionary<string, bool>();

    private bool Reviewable(string paifuFile)
    {
        bool ok;
        if (reviewable.TryGetValue(paifuFile, out ok)) return ok;
        PaifuGame game = LoadPaifu(paifuFile);
        return reviewable[paifuFile] = game != null && ReviewBlock(game) == "";
    }

    // ---- 牌の絵まじりの文 ----
    private static string PaiMark(string pai) { return pai == "" ? "" : "<" + pai + ">"; }

    // 候補を短く書く。<3m> のところは牌の絵になる
    private static string OptionMark(ReviewOption o)
    {
        switch (o.type)
        {
            case "dahai": return PaiMark(o.pai);
            case "reach_dahai": return "宣言 " + PaiMark(o.pai);
            case "reach": return o.pai == "" ? "リーチ" : "リーチ " + PaiMark(o.pai);
            case "hora": return "和了";
            case "none": return "見送り";
            case "ryukyoku": return "九種九牌";
            case "kita": return "北抜き";
            case "chi": return "チー " + string.Join("", o.used.Split(' ').Select(PaiMark));
            case "pon": return "ポン " + string.Join("", o.used.Split(' ').Select(PaiMark));
            case "ankan": return "カン " + PaiMark(o.used.Split(' ')[0]);
            default: return "カン " + PaiMark(o.pai);
        }
    }

    // 自分が選んだ手。リーチは、Miaiの宣言牌ではなく実際に切った牌にする
    private static ReviewOption Made(PaifuRound round, ReviewDecision d)
    {
        ReviewOption o = d.options[d.played];
        if (o.type != "reach" || d.step >= round.events.Count) return o;
        PaifuEvent next = round.events[d.step];
        if (next.seat != 0 || next.type != "discard") return o;
        return new ReviewOption { type = o.type, pai = MjaiFeeder.Tile(next.tile, MahjongRules.redFives), p = o.p, loss = o.loss };
    }

    // 狭い一覧用に「8p→1m」の形にする。鳴きの牌は、鳴き方だけが違うときに出す
    private static string ChangeMark(ReviewDecision d)
    {
        ReviewOption made = d.options[d.played], best = d.options[0];
        bool same = made.type == best.type;
        return ShortMark(made, same) + "→" + ShortMark(best, same);
    }

    private static string ShortMark(ReviewOption o, bool sameType)
    {
        switch (o.type)
        {
            case "reach_dahai": return PaiMark(o.pai);
            case "chi": return sameType ? string.Join("", o.used.Split(' ').Select(PaiMark)) : "チー";
            case "pon": return sameType ? string.Join("", o.used.Split(' ').Select(PaiMark)) : "ポン";
            case "ryukyoku": return "九種";
            case "kita": return "北抜";
            case "reach": return "リーチ"; // 一覧は幅がないので、宣言牌は出さない
            case "dahai": case "hora": case "none": return OptionMark(o);
            default: return sameType ? PaiMark(o.type == "ankan" ? o.used.Split(' ')[0] : o.pai) : "カン";
        }
    }

    // <3m> を牌の絵にして1行で描く
    private void Rich(Transform parent, Vector2 position, string line, int fontSize, Color color, TextAnchor anchor = TextAnchor.MiddleCenter)
    {
        float height = Mathf.Round(fontSize * 1.95f), width = Mathf.Round(height * 0.74f);
        string[] parts = line.Split('<', '>'); // 奇数番目が牌
        var items = new List<RectTransform>();
        var widths = new List<float>();
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i] == "") continue;
            if (i % 2 == 1)
            {
                int kind = MjaiFeeder.Kind(parts[i]);
                Sprite sprite = parts[i].EndsWith("r") && redSprites[kind / 9] != null ? redSprites[kind / 9] : tileSprites[kind];
                GameObject tile = PlaceTile(parent, sprite, Vector2.zero, width, height, Color.white);
                tile.GetComponent<Image>().preserveAspect = false;
                AddDepth(tile, 2.5f);
                items.Add(tile.GetComponent<RectTransform>());
                widths.Add(width + 2f);
                continue;
            }
            Text text = NewText(parent, Vector2.zero, new Vector2(10f, height), fontSize);
            ((LangText)text).Fit = false; // 牌と並べるので、文字の幅のまま置く
            text.text = parts[i];
            text.color = color;
            items.Add(text.rectTransform);
            widths.Add(text.preferredWidth);
        }

        float x = position.x - (anchor == TextAnchor.MiddleLeft ? 0f : anchor == TextAnchor.MiddleRight ? widths.Sum() : widths.Sum() / 2f);
        for (int i = 0; i < items.Count; i++)
        {
            items[i].anchoredPosition = new Vector2(x + widths[i] / 2f, position.y);
            x += widths[i];
        }
    }

    private static string LossText(float loss) { return loss > -0.05f ? "0.0" : loss.ToString("0.0"); }

    // ---- 牌譜の再生画面 ----
    private void BuildReviewPanel()
    {
        reviewPanel = NewRect("Review", replayPanel, Vector2.zero, new Vector2(10f, 10f));
    }

    private void DrawReview()
    {
        ClearNow(reviewPanel);
        reviewSide = reviewPanel;
        if (replayReview == null)
        {
            string block = ReviewBlock(replayGame);
            if (block != "")
            {
                Panel(new Vector2(850f, 395f), new Vector2(204f, 74f));
                PanelText("検討なし\n（" + block + "）", new Vector2(850f, 395f), 17, new Color(1f, 1f, 1f, 0.7f));
            }
            else if (MiaiInstalled(replayGame.sanma) && replayFile != null)
            {
                BotButton(reviewPanel, MiaiEngine.TopBot, new Vector2(850f, 402f), new Vector2(200f, 60f), 26);
                BotButton(reviewPanel, MiaiEngine.Bot, new Vector2(850f, 334f), new Vector2(200f, 60f), 26);
            }
            return;
        }

        List<ReviewDecision> round = replayReview.decisions.Where(d => d.round == replayRound).ToList();

        reviewSide = SideGroup(reviewPanel, new Vector2(-850f, 250f), 238f);
        DrawBadList();

        // 右：この場面でのMiaiの候補
        reviewSide = SideGroup(reviewPanel, new Vector2(850f, 160f), -10f, 1.28f);
        if (!Touch) reviewSide.anchoredPosition = new Vector2(0f, -65f); // 右上の「終了」を空ける
        Panel(new Vector2(850f, 160f), new Vector2(204f, 700f));
        // いま見ている方は色つき。もう一方は、押すと解析して切り替わる
        BotButton(reviewSide, MiaiEngine.TopBot, new Vector2(800f, 485f), new Vector2(96f, 42f), 18);
        BotButton(reviewSide, MiaiEngine.Bot, new Vector2(900f, 485f), new Vector2(96f, 42f), 18);
        ReviewDecision now = round.FirstOrDefault(d => d.step == replayStep);
        if (now != null) DrawOptions(reviewSide, now, new Vector2(850f, 440f), 9);
        else PanelText("（判断する場面では\nありません）", new Vector2(850f, 400f), 18, new Color(1f, 1f, 1f, 0.6f));

        var judged = replayReview.decisions.Where(d => d.Judged).ToList();
        string grade = judged.Count == 0 ? "-" : Grade(judged.Average(d => d.Loss), judged.Count, replayGame.sanma);
        if (replayReview.skipped > 0) PanelText(replayReview.skipped + "局は解析できず", new Vector2(850f, -205f), 15, Muted);
        PanelText("この対局", new Vector2(815f, 6f), 19, Color.white, 84f);
        Rich(reviewSide, new Vector2(862f, 8f), grade, 38, GradeColor(grade), TextAnchor.MiddleLeft);
        PanelText(ReviewSummary(replayReview.decisions).Replace("　", "\n"), new Vector2(850f, -46f), 19, Color.white);
        SmallButton("前の悪手", new Vector2(850f, -105f), () => JumpToBad(-1));
        SmallButton("次の悪手", new Vector2(850f, -158f), () => JumpToBad(1));
    }

    // 左：この対局の悪手ぜんぶ。局ごとに分けて並べ、指やホイールで上下に動かせる。押すとその場面へ
    private const float BadTop = 250f, BadView = 500f, BadStep = 42f, BadHead = 34f;
    private RectTransform badContent;
    private string badShown = "";  // どの対局のどの悪手に合わせて表示しているか
    private float badScroll;

    private void DrawBadList()
    {
        var bad = replayReview.decisions.Where(d => d.Bad).OrderBy(d => d.round * 10000 + d.step).ToList();
        float full = bad.GroupBy(d => d.round).Sum(g => BadHead + g.Count() * BadStep), view = Mathf.Min(full, BadView);
        Panel(new Vector2(-850f, BadTop - (50f + view) / 2f), new Vector2(204f, 50f + view));
        PanelText(bad.Count == 0 ? "悪手なし" : "悪手 " + bad.Count + "（全部の局）", new Vector2(-850f, BadTop - 22f), 20, Color.white);
        if (bad.Count == 0) return;

        RectTransform window = NewRect("BadList", reviewSide, new Vector2(-850f, BadTop - 44f - view / 2f), new Vector2(204f, view));
        Image touch = window.gameObject.AddComponent<Image>();
        touch.color = new Color(0f, 0f, 0f, 0.01f); // すき間でも指でつかめるように
        window.gameObject.AddComponent<RectMask2D>();
        RectTransform content = NewRect("Content", window, Vector2.zero, new Vector2(204f, full));

        float y = full / 2f, nowTop = -1f, nowBottom = 0f, roundTop = -1f;
        string now = "";
        foreach (var group in bad.GroupBy(d => d.round))
        {
            bool here = group.Key == replayRound;
            if (here) roundTop = full / 2f - y;
            PaifuRound r = replayGame.rounds[group.Key];
            Rich(content, new Vector2(-94f, y - BadHead / 2f - 2f), RoundName(r.kyoku, r.scores.Length) + (r.honba > 0 ? " " + r.honba + "本場" : ""), 17, here ? HomeGold : Muted, TextAnchor.MiddleLeft);
            y -= BadHead;
            foreach (ReviewDecision d in group)
            {
                bool current = here && d.step == replayStep;
                if (current && now == "")
                {
                    now = d.round + "|" + d.step;
                    nowTop = full / 2f - y;
                    nowBottom = nowTop + BadStep;
                }
                Image row = MenuButton(content, "", new Vector2(0f, y - BadStep / 2f), new Vector2(196f, 39f), current ? MenuOrange : MenuGray, () => { replayRound = d.round; ShowStep(d.step); });
                row.raycastPadding = new Vector4(0f, 0f, 0f, 0f);
                Color color = current ? Color.white : d.Major ? MajorColor : BadColor;
                Rich(row.transform, new Vector2(-91f, 0f), d.turn + "巡", 16, NoteOf(replayFile, replayBot, d) != null ? HomeGold : Color.white, TextAnchor.MiddleLeft);
                // 実際に選んだもの → Miaiのおすすめ
                Rich(row.transform, new Vector2(-50f, 0f), ChangeMark(d), 16, color, TextAnchor.MiddleLeft);
                Rich(row.transform, new Vector2(92f, 0f), LossText(-d.Loss), 17, color, TextAnchor.MiddleRight);
                y -= BadStep;
            }
        }

        // 指で動かした位置は覚えておき、別の悪手や別の局に移ったときだけ、そこが見えるところまで動かす
        string shown = replayFile + "|" + (now != "" ? now : replayRound.ToString());
        if (shown != badShown)
        {
            if (!badShown.StartsWith(replayFile + "|")) badScroll = 0f;
            badShown = shown;
            if (now != "") badScroll = Mathf.Clamp(badScroll, nowBottom - view, nowTop - BadHead);
            else if (roundTop >= 0f && (roundTop < badScroll || roundTop + BadHead + BadStep > badScroll + view)) badScroll = roundTop;
        }
        badScroll = Mathf.Clamp(badScroll, 0f, full - view);
        float origin = (view - full) / 2f;
        content.anchoredPosition = new Vector2(0f, origin + badScroll);
        badContent = content;

        ScrollRect scroll = window.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = window;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30f;
        scroll.onValueChanged.AddListener(v => { if (badContent == content) badScroll = content.anchoredPosition.y - origin; });
        if (full > view) ScrollMark(window, view, full);
    }

    // 右端の細い棒。続きがあることが分かるように
    private void ScrollMark(RectTransform window, float view, float full)
    {
        float height = Mathf.Max(30f, view * view / full);
        RectTransform bar = Box(window, new Vector2(100f, 0f), new Vector2(4f, height), new Color(1f, 1f, 1f, 0.45f)).GetComponent<RectTransform>();
        System.Action place = () => bar.anchoredPosition = new Vector2(100f, (view - height) / 2f - (view - height) * Mathf.Clamp01(badScroll / (full - view)));
        place();
        window.GetComponent<ScrollRect>().onValueChanged.AddListener(v => place());
    }

    private void Panel(Vector2 position, Vector2 size) { Box(reviewSide, position, size, new Color(0f, 0f, 0f, 0.5f)); }

    private void PanelText(string text, Vector2 position, int size, Color color, float room = 0f)
    {
        Text t = NewText(reviewSide, position, new Vector2(200f, 30f), size);
        ((LangText)t).Room = room;
        t.text = text;
        t.color = color;
    }

    private void BotButton(Transform parent, string bot, Vector2 position, Vector2 size, int fontSize)
    {
        bool top = bot == MiaiEngine.TopBot, shown = replayReview != null && replayBot == bot;
        bool waiting = replayFile != null && reviewQueue.Contains(ReviewKey(replayFile, bot));
        Color color = top ? TopColor : SafeColor;
        if (replayReview != null && !shown) color = Color.Lerp(color, new Color(0.16f, 0.16f, 0.18f, 1f), 0.6f);
        string label = waiting ? "解析中…" : shown && NoDeclareTile(replayReview) ? "解析し直す" : top ? "Aで解析" : "Cで解析";
        MenuButton(parent, label, position, size, color, () => PickBot(bot)).GetComponentInChildren<Text>().fontSize = fontSize;
    }

    // 前の検討結果には、リーチの宣言牌がない
    private static bool NoDeclareTile(ReviewData data) { return data.decisions.Any(d => d.options.Any(o => o.type == "reach" && o.pai == "")); }

    // 結果があればそちらに切り替え、なければ解析する。見ている方に宣言牌がなければ解析し直す（終わるまでは前の結果）
    private void PickBot(string bot)
    {
        ReviewData data = LoadReview(replayFile, bot);
        if (data != null && !(replayBot == bot && replayReview != null && NoDeclareTile(replayReview)))
        {
            replayBot = bot;
            wantedBot = null;
            replayReview = data;
            badShown = "";
        }
        else
        {
            wantedBot = bot;
            reviewError = null;
            RequestReview(replayFile, bot);
        }
        ShowStep(replayStep);
    }

    private void SmallButton(string label, Vector2 position, UnityEngine.Events.UnityAction onClick)
    {
        MenuButton(reviewSide, label, position, new Vector2(186f, 46f), MenuOrange, onClick).GetComponentInChildren<Text>().fontSize = 22;
    }

    // 候補を確率の高い順に。実際に選んだものは必ず入れて色をつける
    private void DrawOptions(Transform parent, ReviewDecision d, Vector2 top, int rows)
    {
        var shown = Enumerable.Range(0, d.options.Count).Take(rows).ToList();
        if (d.played >= rows) shown[rows - 1] = d.played;
        for (int i = 0; i < shown.Count; i++)
        {
            ReviewOption o = d.options[shown[i]];
            bool played = shown[i] == d.played;
            float y = top.y - i * 44f;
            Box(parent, new Vector2(top.x, y - 1f), new Vector2(196f, 42f), played ? new Color(0.9f, 0.6f, 0.15f, 0.35f) : new Color(1f, 1f, 1f, 0.06f));
            Box(parent, new Vector2(top.x - 98f + 98f * o.p, y - 20f), new Vector2(196f * o.p, 4f), HomeGold); // 確率の棒
            Rich(parent, new Vector2(top.x - 90f, y + 1f), OptionMark(o), 17, Color.white, TextAnchor.MiddleLeft);
            Text value = NewText(parent, new Vector2(top.x + 46f, y + 1f), new Vector2(92f, 38f), 14);
            value.text = (o.p * 100f).ToString("0.0") + "%" + (shown[i] == 0 ? "" : "\n" + LossText(o.loss) + "pt");
            value.alignment = TextAnchor.MiddleRight;
            value.color = new Color(1f, 1f, 1f, 0.85f);
        }
    }

    private void JumpToBad(int direction)
    {
        var bad = replayReview.decisions.Where(d => d.Bad).OrderBy(d => d.round * 10000 + d.step).ToList();
        int now = replayRound * 10000 + replayStep;
        ReviewDecision target = direction > 0 ? bad.FirstOrDefault(d => d.round * 10000 + d.step > now) : bad.LastOrDefault(d => d.round * 10000 + d.step < now);
        if (target == null) return;
        replayRound = target.round;
        ShowStep(target.step);
    }

    // Miaiの一番の候補と実際の選択
    private string ReviewLine()
    {
        if (replayReview == null) return "";
        ReviewDecision d = replayReview.decisions.FirstOrDefault(x => x.round == replayRound && x.step == replayStep);
        if (d == null) return "";
        ReviewOption best = d.options[0];
        string line = "Miai " + OptionMark(best) + "（" + (best.p * 100f).ToString("0.0") + "%）";
        if (!d.Judged) return line;
        ReviewOption made = Made(replayGame.rounds[replayRound], d);
        return line + "　実際 " + OptionMark(made) + "（" + (made.p * 100f).ToString("0.0") + "%" + (d.played == 0 ? "" : "・" + LossText(made.loss) + "pt") + "）" +
            (d.Major ? (Lang.English ? "　Blunder" : "　大悪手") : d.Bad ? (Lang.English ? "　Mistake" : "　悪手") : d.Matched ? "　一致" : "");
    }

    // 検討が終わったら表示を更新する
    private IEnumerator WatchReview()
    {
        while (replaying)
        {
            string bot = wantedBot ?? MiaiEngine.Bot; // 押していなければ、対局のあとの自動の分（C）
            if ((wantedBot != null || replayReview == null) && replayFile != null && !reviewQueue.Contains(ReviewKey(replayFile, bot)))
            {
                ReviewData data = LoadReview(replayFile, bot);
                if (data != null)
                {
                    replayBot = bot;
                    wantedBot = null;
                    replayReview = data;
                    badShown = "";
                    ShowStep(replayStep);
                }
            }
            yield return new WaitForSeconds(0.5f);
        }
    }
}
