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
2027-01-01  答えたあとの「AIに聞く」、答える前のボタンに宣言牌を出さない、実際に切った牌の表示
2027-01-02  Googleドライブ同期のための更新時刻
*/
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

// 悪手ドリル：自分の悪手の場面を、間隔をあけて解き直す
[Serializable]
public class DrillItem
{
    public string key;  // 牌譜のファイル名|局|手順|判断の種類
    public int stage;   // 続けて正解した回数。4で卒業。-1なら「もう出さない」
    public string due;  // 次に出す日（yyyy-MM-dd）
    public string updated = ""; // 最後に更新した時刻（UTC）。前の版の記録は空で、一番古い扱い
}

[Serializable]
public class DrillBook
{
    public List<DrillItem> items = new List<DrillItem>();
}

public partial class MahjongGameManager
{
    private static readonly int[] DrillDays = { 1, 3, 7, 21 };
    private const float DrillTolerance = 0.1f; // この差までなら正解にする（pt）

    private DrillBook drillBook;
    private RectTransform drillPanel;
    private DrillQuestion drillAsked; // 答えたあと、「AIに聞く」の相手になる問題
    private int drillPicked;
    private List<DrillQuestion> drillQueue; // 解いている間の問題（同期で書きかえないように）

    private class DrillQuestion
    {
        public string key, file;
        public ReviewDecision decision;
    }

    private static string DrillPath { get { return Path.Combine(DataFolder, "drill.json"); } }

    private void LoadDrill()
    {
        if (drillBook != null) return;
        drillBook = new DrillBook();
        if (!File.Exists(DrillPath)) return;
        try { drillBook = JsonUtility.FromJson<DrillBook>(File.ReadAllText(DrillPath)); }
        catch (Exception e) { Debug.LogWarning("ドリルの成績を読めませんでした: " + e.Message); }
    }

    private void SaveDrill()
    {
        try { File.WriteAllText(DrillPath, JsonUtility.ToJson(drillBook)); }
        catch (Exception e) { Debug.LogWarning("ドリルの成績を保存できませんでした: " + e.Message); }
    }

    // 今日解く問題。大きな損から出す
    private List<DrillQuestion> DueQuestions(out int graduated, out int total)
    {
        LoadDrill();
        string today = DateTime.Now.ToString("yyyy-MM-dd");
        var due = new List<DrillQuestion>();
        graduated = 0;
        total = 0;
        foreach (ReviewedGame g in ReviewedGames())
        {
            foreach (ReviewDecision d in g.review.decisions.Where(d => d.Bad))
            {
                string key = Path.GetFileName(g.file) + "|" + d.round + "|" + d.step + "|" + d.options[0].type;
                DrillItem item = drillBook.items.FirstOrDefault(i => i.key == key);
                total++;
                if (item != null && item.stage < 0) continue;
                if (item != null && item.stage >= DrillDays.Length) { graduated++; continue; }
                if (item == null || string.CompareOrdinal(item.due, today) <= 0) due.Add(new DrillQuestion { key = key, file = g.file, decision = d });
            }
        }
        return due.OrderByDescending(q => q.decision.Loss).ToList();
    }

    private void BuildDrill()
    {
        drillPanel = NewRect("Drill", tableImage.transform, Vector2.zero, new Vector2(10f, 10f));
        drillPanel.gameObject.SetActive(false);
    }

    // ---- 出し方を選ぶ画面（レポートのタブ） ----
    private class DrillResult
    {
        public DrillQuestion question;
        public bool ok;
        public int picked;
    }

    private static readonly string[] DrillTypeNames = { "すべて", "何を切るか", "リーチするか", "鳴くか", "リーチを受けた", "序盤", "中盤", "終盤", "オーラス", "親番" };
    private static readonly int[] DrillTypes = { -1, Scout.Dahai, Scout.Riichi, Scout.Furo, Scout.VsReach, Scout.Early, Scout.Mid, Scout.Late, Scout.AllLast, Scout.Oya };
    private static readonly string[] DrillLossNames = { "1.0pt以上", "0.5pt以上", "0.3pt以上", "ぜんぶ" }, DrillOrderNames = { "損が大きい順", "新しい順", "ランダム" }, DrillSizeNames = { "10問", "20問", "50問" };
    private static readonly float[] DrillLosses = { 1f, 0.5f, 0.3f, 0f };
    private static readonly int[] DrillSizes = { 10, 20, 50 };
    private readonly int[] drillChoice = { 0, 3, 0, 0 }; // 場面・損・順番・問題数

    private List<DrillResult> drillResults; // 終わったあとに見せる

    private void LoadDrillChoice()
    {
        for (int i = 0; i < drillChoice.Length; i++) drillChoice[i] = PlayerPrefs.GetInt("drillChoice" + i, drillChoice[i]);
    }

    private static string DrillKey(string file, ReviewDecision d)
    {
        return Path.GetFileName(file) + "|" + d.round + "|" + d.step + "|" + d.options[0].type;
    }

    private void DrawDrillTab(List<Scout.Fact> facts)
    {
        if (drillResults != null) { DrawDrillResults(); return; }
        LoadDrill();
        string today = DateTime.Now.ToString("yyyy-MM-dd");
        var book = new Dictionary<string, DrillItem>();
        foreach (DrillItem item in drillBook.items) book[item.key] = item;

        int type = DrillTypes[drillChoice[0]];
        float least = DrillLosses[drillChoice[1]];
        var due = new List<DrillQuestion>();
        var fresh = new List<DrillQuestion>();
        int matching = 0, learning = 0, graduated = 0;
        foreach (Scout.Fact f in facts.Where(f => f.d.Bad && f.d.Loss >= least - 0.001f && (type < 0 || Scout.All[type].match(f))))
        {
            matching++;
            var q = new DrillQuestion { key = DrillKey(f.game.file, f.d), file = f.game.file, decision = f.d };
            DrillItem item;
            if (!book.TryGetValue(q.key, out item)) { fresh.Add(q); continue; }
            if (item.stage < 0) continue;
            if (item.stage >= DrillDays.Length) { graduated++; continue; }
            learning++;
            if (string.CompareOrdinal(item.due, today) <= 0) due.Add(q);
        }

        string[] labels = { "今日の復習", "まだ解いていない", "学習中", "卒業" };
        string[] notes = { "前に解いた問題", "条件に合う" + matching + "問のうち", "間隔をあけてまた出ます", DrillDays.Length + "回続けて正解した問題" };
        int[] values = { due.Count, fresh.Count, learning, graduated };
        for (int i = 0; i < 4; i++)
        {
            var at = new Vector2(-690f + i * 460f, 300f);
            Box(reportContent, at, new Vector2(446f, 170f), new Color(0f, 0f, 0f, 0.32f));
            ReportText(labels[i], at + new Vector2(0f, 55f), new Vector2(440f, 34f), 25, HomeIvory);
            ReportText(values[i] + "問", at + new Vector2(0f, 2f), new Vector2(440f, 60f), 48, i == 0 && due.Count > 0 ? HomeGold : Color.white);
            ReportText(notes[i], at + new Vector2(0f, -56f), new Vector2(440f, 34f), 21, Faint);
        }
        DrillRow(0, "出す場面", 140f, DrillTypeNames);
        DrillRow(1, "損の大きさ", 45f, DrillLossNames);
        DrillRow(2, "新しい問題の順番", -50f, DrillOrderNames);
        DrillRow(3, "1回の問題数", -145f, DrillSizeNames);

        List<DrillQuestion> queue = SortDrill(due).Concat(SortDrill(fresh)).Take(DrillSizes[drillChoice[3]]).ToList();
        if (queue.Count > 0) ReportButton("始める（" + queue.Count + "問）", new Vector2(0f, -275f), new Vector2(460f, 104f), 40, true, () => StartDrill(queue));
        else ReportText("この条件で今日解く問題はありません。条件を変えるか、明日また来てください", new Vector2(0f, -275f), new Vector2(1500f, 50f), 28, Color.white);
        ReportText("復習の問題から先に出ます。間違えた問題は、その回の最後と翌日にもう一度出ます。期間や形式は「絞り込み」で選べます", new Vector2(0f, -385f), new Vector2(1800f, 34f), 21, Faint);
    }

    private void DrillRow(int index, string label, float y, string[] names)
    {
        ReportText(label, new Vector2(-785f, y), new Vector2(290f, 50f), 25, HomeIvory);
        float width = Mathf.Min(240f, 1540f / names.Length - 8f);
        for (int i = 0; i < names.Length; i++)
        {
            int value = i;
            ReportButton(names[i], new Vector2(-620f + width / 2f + i * (width + 8f), y), new Vector2(width, 74f), names.Length > 6 ? 20 : 27, drillChoice[index] == i, () =>
            {
                drillChoice[index] = value;
                PlayerPrefs.SetInt("drillChoice" + index, value);
                PlayerPrefs.Save();
                DrawReport();
            });
        }
    }

    private List<DrillQuestion> SortDrill(List<DrillQuestion> list)
    {
        if (drillChoice[2] == 1) return list.OrderByDescending(q => q.file).ThenByDescending(q => q.decision.Loss).ToList();
        if (drillChoice[2] == 2) return list.OrderBy(q => UnityEngine.Random.Range(0, 1000000)).ToList();
        return list.OrderByDescending(q => q.decision.Loss).ToList();
    }

    private void DrawDrillResults()
    {
        ReportText(drillResults.Count + "問中 " + drillResults.Count(r => r.ok) + "問 正解", new Vector2(0f, 345f), new Vector2(900f, 60f), 46, Color.white);
        for (int i = 0; i < Mathf.Min(drillResults.Count, 50); i++)
        {
            DrillResult r = drillResults[i];
            bool wide = drillResults.Count > 20;
            int columns = wide ? 5 : 2, column = i % columns, line = i / columns;
            float width = 1840f / columns, x = -920f + (column + 0.5f) * width, y = 265f - line * 60f;
            ReviewDecision d = r.question.decision;
            string text = (r.ok ? "○ " : "× ") + (wide ? "" : d.turn + "巡　正解 ") + OptionMark(d.options[0]) + (r.ok ? "" : (wide ? " ← " : "　答え ") + OptionMark(d.options[r.picked]));
            Image row = MenuButton(reportContent, "", new Vector2(x, y), new Vector2(width - 8f, 54f), new Color(1f, 1f, 1f, 0.07f), () => OpenReviewed(r.question.file, d.round, d.step));
            row.raycastPadding = new Vector4(0f, 0f, 0f, 0f);
            Rich(reportContent, new Vector2(x - width / 2f + 24f, y), text, 23, r.ok ? GoodColor : MajorColor, TextAnchor.MiddleLeft);
        }
        ReportText("押すとその場面の牌譜が開きます", new Vector2(-600f, -440f), new Vector2(600f, 34f), 21, Faint);
        ReportButton("続けて解く", new Vector2(0f, -440f), new Vector2(360f, 84f), 36, true, () => { drillResults = null; DrawReport(); });
    }

    // ---- 解く ----
    private void StartDrill(List<DrillQuestion> questions)
    {
        if (questions.Count == 0) return;
        drillResults = null;
        homeReport.gameObject.SetActive(false);
        homePanel.gameObject.SetActive(false);
        SetToggles(false);
        replaying = true; // 相手の手牌を伏せたまま、牌譜の場面を出す
        replayOpen = false;
        drillPanel.gameObject.SetActive(true);
        StartCoroutine(DrillLoop(questions));
    }

    private void EndDrill(List<DrillResult> results)
    {
        EndDrillAsk();
        replaying = false;
        replayOpen = true;
        clickableTiles = null;
        drillPanel.gameObject.SetActive(false);
        SetToggles(true);
        ShowHome();
        drillResults = results.Count > 0 ? results : null;
        ShowReport(DrillTab);
    }

    private IEnumerator DrillLoop(List<DrillQuestion> first)
    {
        var questions = new List<DrillQuestion>(first); // 間違えた問題は最後に足す
        var results = new List<DrillResult>();
        drillQueue = questions;
        for (int n = 0; n < questions.Count; n++)
        {
            DrillQuestion q = questions[n];
            bool again = n >= first.Count; // 2回目は成績に入れない
            PaifuGame game = LoadPaifu(q.file);
            if (game == null) continue;
            MahjongRules.redFives = game.red;
            YakuBook.Special = false;
            SetRule(game.Table);
            ReviewDecision d = q.decision;
            PaifuRound round = game.rounds[d.round];
            ApplyPaifu(round, d.step);
            string count = again ? "もう一度（残り" + (questions.Count - n) + "問）" : "悪手ドリル  " + (n + 1) + " / " + first.Count;

            // 打牌は手牌を押す。それ以外の候補はボタンにする
            var tiles = new Dictionary<int, int>(); // 牌 → 候補の番号
            var options = new List<Option>();
            Player me = players[0];
            for (int i = 0; i < d.options.Count; i++)
            {
                ReviewOption o = d.options[i];
                if (o.type != "dahai" && o.type != "reach_dahai")
                {
                    // 答える前は宣言牌を出さない（答えが分かってしまう）
                    options.Add(new Option(o.type == "reach" ? "リーチ" : OptionMark(o), new Choice { type = "answer", tile = i }));
                    continue;
                }
                foreach (int t in me.All())
                    if (SameTile(t, o.pai) && o.tsumogiri == (t == me.drawn)) tiles[t] = i;
            }

            DrawDrillHead(count + "\n" + RoundName(round.kyoku, Seats) + " " + round.honba + "本場　" + d.turn + "巡目",
                          d.options[0].type == "reach_dahai" ? "リーチします。どれを切る？" : tiles.Count > 0 ? "何を選ぶ？" : "鳴く？ 和了する？");
            clickableTiles = tiles.Count > 0 ? new HashSet<int>(tiles.Keys) : null;
            yield return WaitChoice(options);
            if (choice.type == "quit") break;

            int picked = choice.type == "discard" ? tiles[choice.tile] : choice.tile;
            bool ok = -d.options[picked].loss <= DrillTolerance;
            if (!again)
            {
                results.Add(new DrillResult { question = q, ok = ok, picked = picked });
                Grade(q.key, ok);
            }
            if (!ok) questions.Add(q);

            ReviewOption best = d.options[0], chosen = d.options[picked], past = Made(round, d);
            RenderAll();
            string shape = DiscardNote(round, d.step, best);
            string mine = picked == 0 ? "" : DiscardNote(round, d.step, chosen);
            DrawDrillHead(count + "\n正解 " + results.Count(r => r.ok) + " / " + results.Count,
                          (picked == 0 ? "正解！　" : ok ? "ほぼ正解！　" : "不正解　") + "あなた " + OptionMark(chosen) + (picked == 0 ? "" : "（" + LossText(chosen.loss) + "pt）") + mine +
                          "\nMiai " + OptionMark(best) + "（" + (best.p * 100f).ToString("0.0") + "%）" + shape +
                          "\n対局のとき " + OptionMark(past) + "（" + LossText(past.loss) + "pt）" + (picked == d.played ? "　実戦と同じ選択です" : ""));
            RectTransform side = SideGroup(drillPanel, new Vector2(850f, 260f), 60f);
            if (!Touch) side.anchoredPosition = new Vector2(0f, -50f); // 右上の「終了」とAIのアイコンを空ける
            Box(side, new Vector2(850f, 260f), new Vector2(204f, 460f), new Color(0f, 0f, 0f, 0.5f));
            DrawOptions(side, d, new Vector2(850f, 460f), 9);
            BeginDrillAsk(q, game, picked);

            clickableTiles = null;
            yield return WaitChoice(new List<Option>
            {
                new Option("もう出さない", new Choice { type = "hide" }),
                new Option("次へ", new Choice { type = "next" })
            });
            EndDrillAsk();
            if (choice.type == "hide")
            {
                HideQuestion(q.key);
                for (int i = questions.Count - 1; i > n; i--) if (questions[i].key == q.key) questions.RemoveAt(i);
            }
            if (choice.type == "quit") break;
        }
        EndDrill(results);
    }

    // 答えたあとは、その場面を牌譜で開いているのと同じようにして「AIに聞く」を出す
    private void BeginDrillAsk(DrillQuestion q, PaifuGame game, int picked)
    {
        ReviewData review = LoadReview(q.file);
        if (review == null) return;
        replayGame = game;
        replayFile = q.file;
        replayReview = review;
        replayBot = MiaiEngine.Bot;
        replayRound = q.decision.round;
        replayStep = q.decision.step;
        drillAsked = q;
        drillPicked = picked;
        askNote.text = "";
        RefreshAsk();
    }

    private void EndDrillAsk()
    {
        if (drillAsked == null) return;
        CloseAnswers();
        drillAsked = null;
        replayGame = null;
        replayFile = null;
        replayReview = null;
        askNote.text = "";
        askBar.gameObject.SetActive(false);
    }

    // 切ったあとの手の形と、リーチに対して安全か
    private string DiscardNote(PaifuRound round, int step, ReviewOption o)
    {
        if (o.type != "dahai" && o.type != "reach_dahai") return "";
        List<int> all = players[0].All();
        int at = all.FindIndex(t => SameTile(t, o.pai));
        if (at < 0) return "";
        string text = players[0].riichi ? "" : "　" + EfficiencyText(Efficiency(all, all[at], Visible(0)));
        int reached = 0, safe = 0;
        for (int seat = 1; seat < Seats; seat++)
        {
            if (!players[seat].riichi) continue;
            reached++;
            if (SafeKinds(round, step, seat).Contains(all[at] / 4)) safe++;
        }
        return text + (reached == 0 ? "" : safe == reached ? "・現物" : safe > 0 ? "・一部だけ現物" : "・現物でない");
    }

    // seat に通っている牌（自分で切った牌と、リーチのあとに切られた牌）
    internal static HashSet<int> SafeKinds(PaifuRound round, int step, int seat)
    {
        var safe = new HashSet<int>();
        bool reached = false;
        for (int i = 0; i < step; i++)
        {
            PaifuEvent e = round.events[i];
            if (e.type == "riichi" && e.seat == seat) reached = true;
            if (e.type == "discard" && (e.seat == seat || reached && i < step - 1)) safe.Add(e.tile / 4);
        }
        return safe;
    }

    private void HideQuestion(string key)
    {
        DrillItem item = drillBook.items.FirstOrDefault(i => i.key == key);
        if (item == null)
        {
            item = new DrillItem { key = key };
            drillBook.items.Add(item);
        }
        item.stage = -1;
        item.due = "";
        item.updated = Stamp.Next(item.updated);
        SaveDrill();
    }

    private void DrawDrillHead(string left, string center)
    {
        ClearNow(drillPanel);
        GameObject box = Box(drillPanel, new Vector2(-790f, 325f), new Vector2(310f, 110f), new Color(0f, 0f, 0f, 0.5f));
        NewText(box.transform, Vector2.zero, new Vector2(300f, 100f), 23).text = left;
        string[] lines = center.Split('\n');
        float height = lines.Length * 40f + 8f, bottom = lines.Length > 1 ? -372f : -370f;
        GameObject strip = Box(drillPanel, new Vector2(lines.Length > 1 ? -20f : -110f, bottom + height / 2f), new Vector2(lines.Length > 1 ? 920f : 740f, height), new Color(0f, 0f, 0f, 0.72f));
        for (int i = 0; i < lines.Length; i++) Rich(strip.transform, new Vector2(0f, (lines.Length - 1) * 20f - i * 40f), lines[i], 20, Color.white);
        drillPanel.SetAsLastSibling();
        buttonBar.SetAsLastSibling();
    }

    // 正解なら次は間をあけて、間違えたら明日また最初から
    private void Grade(string key, bool ok)
    {
        DrillItem item = drillBook.items.FirstOrDefault(i => i.key == key);
        if (item == null)
        {
            item = new DrillItem { key = key };
            drillBook.items.Add(item);
        }
        item.stage = ok ? Mathf.Max(0, item.stage) + 1 : 0;
        int days = item.stage == 0 ? 1 : DrillDays[Mathf.Min(item.stage - 1, DrillDays.Length - 1)];
        item.due = DateTime.Now.AddDays(days).ToString("yyyy-MM-dd");
        item.updated = Stamp.Next(item.updated);
        SaveDrill();
    }
}
