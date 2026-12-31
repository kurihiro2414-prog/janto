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
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

// 検討した対局をまとめて見るレポート（Miai Scouter と同じ内容）。
// ここは共通の部分と絞り込み。それぞれのタブの中身は MahjongReportTabs.cs
public partial class MahjongGameManager
{
    private static readonly string[] ReportTabs = { "総合", "成長", "状況別", "局面一覧", "対局・局", "悪手ドリル" };
    private const int GrowthTab = 1, SituationTab = 2, SceneTab = 3, GameTab = 4, DrillTab = 5;

    private static readonly string[] PeriodNames = { "全期間", "直近10戦", "直近7日", "直近30日", "今月", "先月", "日付で指定" };
    private const int LastGames = 1, CustomPeriod = 6;
    private static readonly string[] FormatNames = { "すべて", "東風戦", "半荘戦" };
    private static readonly float[] MajorChoices = { 0.5f, 1f, 1.5f, 2f };
    private static readonly string[] ScopeNames = { "悪手だけ", "不一致ぜんぶ", "損のある判断ぜんぶ" };

    private static readonly Color GoodColor = new Color(0.50f, 0.95f, 0.60f, 1f);
    private static readonly Color LineBlue = new Color(0.50f, 0.76f, 1f, 1f);
    private static readonly Color Faint = new Color(1f, 1f, 1f, 0.65f);

    private RectTransform homeReport, reportContent, reportPopup;
    private int reportTab;
    private bool replayFromReport;

    private int reportPeriod, reportFormat, reportScope;
    private DateTime reportFrom, reportTo;                                  // 日付で指定したとき（両端の日を含む）
    private readonly HashSet<string> reportExcluded = new HashSet<string>(); // 集計から外した対局（アプリを閉じると戻る）

    private readonly Dictionary<string, Scout.Game> scoutCache = new Dictionary<string, Scout.Game>();
    private List<Scout.Game> scoutAll = new List<Scout.Game>();             // 検討済みの全対局。新しい順
    private List<Scout.Game> scoutGames = new List<Scout.Game>();           // そのうち、いま見ている四麻か三麻
    private bool reportSanma;
    private Coroutine scoutLoading;

    private class ReviewedGame
    {
        public string file;
        public ReviewData review;
    }

    // 検討済みの対局を新しい順に
    private List<ReviewedGame> ReviewedGames()
    {
        var list = new List<ReviewedGame>();
        foreach (string paifuFile in ReviewedFiles())
        {
            ReviewData review = LoadReview(paifuFile);
            if (review != null && review.engine.StartsWith(MiaiEngine.ModelName(true)) == SanmaMode) list.Add(new ReviewedGame { file = paifuFile, review = review });
        }
        return list;
    }

    // レポートとドリルの成績は、段位戦ルールの対局だけで数える（違うルールの打ち方を混ぜない）
    private static readonly Dictionary<string, bool> ranked = new Dictionary<string, bool>();
    private static bool RankedGame(string paifuFile)
    {
        bool ok;
        if (ranked.TryGetValue(paifuFile, out ok)) return ok;
        PaifuGame game = LoadPaifu(paifuFile);
        return ranked[paifuFile] = game != null && game.rules == 1 && !game.net;
    }

    private static List<string> ReviewedFiles()
    {
        if (!Directory.Exists(ReviewFolder)) return new List<string>();
        return Directory.GetFiles(ReviewFolder, "*.json").OrderByDescending(f => f)
            .Select(f => Path.Combine(PaifuFolder, Path.GetFileName(f))).Where(f => File.Exists(f) && RankedGame(f)).ToList();
    }

    private void BuildReport()
    {
        homeReport = NewRect("Report", homePanel, Vector2.zero, new Vector2(10f, 10f));
        reportContent = NewRect("Content", homeReport, Vector2.zero, new Vector2(10f, 10f));
        reportPopup = NewRect("Popup", homeReport, Vector2.zero, new Vector2(10f, 10f));
        homeReport.gameObject.SetActive(false);

        reportPeriod = PlayerPrefs.GetInt("reportPeriod", 0);
        reportFormat = PlayerPrefs.GetInt("reportFormat", 0);
        reportScope = PlayerPrefs.GetInt("reportScope", 0);
        ReviewDecision.MajorAt = MajorChoices[PlayerPrefs.GetInt("reportMajor", 1)];
        reportTo = DateTime.Today;
        reportFrom = reportTo.AddDays(-6);
        LoadDrillChoice();
    }

    // 四麻と三麻は、成績もドリルも混ぜない
    private void PickReportMode(bool sanma)
    {
        reportSanma = sanma;
        scoutGames = scoutAll.Where(g => g.sanma == sanma).ToList();
    }

    private void DrawModeSwitch()
    {
        for (int i = 0; i < 2; i++)
        {
            bool sanma = i == 1;
            ReportButton(sanma ? "三麻" : "四麻", new Vector2(-877f + i * 112f, 425f), new Vector2(106f, 46f), 23, sanma == reportSanma, () =>
            {
                PickReportMode(sanma);
                scenePage = gamePage = 0;
                sceneSituation = -1;
                drillResults = null;
                DrawReport();
            });
        }
    }

    // ---- 開く ----
    // ホームや牌譜の一覧から開くときは、ホームで選んでいる方を出す
    private void OpenReport(int tab)
    {
        reportSanma = SanmaMode;
        ShowReport(tab);
    }

    private void ShowReport(int tab)
    {
        homeMain.gameObject.SetActive(false);
        homePaifu.gameObject.SetActive(false);
        homeReport.gameObject.SetActive(true);
        reportTab = tab;
        ClearNow(reportPopup);
        if (scoutLoading != null) StopCoroutine(scoutLoading);
        scoutLoading = StartCoroutine(LoadScout());
    }

    private void CloseReport()
    {
        if (scoutLoading != null) StopCoroutine(scoutLoading);
        scoutLoading = null;
        drillResults = null;
        homeReport.gameObject.SetActive(false);
        ShowHome();
    }

    // 対局が多いと時間がかかるので、画面を止めないように少しずつ読む
    private IEnumerator LoadScout()
    {
        List<string> files = ReviewedFiles();
        var list = new List<Scout.Game>();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < files.Count; i++)
        {
            Scout.Game game;
            if (!scoutCache.TryGetValue(files[i], out game))
            {
                ReviewData review = LoadReview(files[i]);
                PaifuGame paifu = review == null ? null : LoadPaifu(files[i]);
                if (paifu == null) continue;
                game = Scout.Read(files[i], paifu, review);
                scoutCache[files[i]] = game;
            }
            list.Add(game);
            if (watch.ElapsedMilliseconds < 25) continue;
            ClearNow(reportContent);
            ReportText("読み込み中… " + (i + 1) + " / " + files.Count, Vector2.zero, new Vector2(900f, 60f), 34, Color.white);
            yield return null;
            watch.Restart();
        }
        scoutAll = list;
        PickReportMode(reportSanma);
        scoutLoading = null;
        DrawReport();
    }

    private void DrawReport()
    {
        ClearNow(reportContent);
        for (int i = 0; i < ReportTabs.Length; i++)
        {
            int tab = i;
            ReportButton(ReportTabs[i], new Vector2(-822f + i * 222f, 488f), new Vector2(214f, 72f), 30, i == reportTab, () => { reportTab = tab; drillResults = null; DrawReport(); });
        }
        ReportText("検討：Miai Mahjong by nanomena　https://riichi.miai.moe/　　集計：Miai Scouter と同じ数え方", new Vector2(0f, -524f), new Vector2(1800f, 24f), 17, new Color(1f, 1f, 1f, 0.55f));

        DrawModeSwitch();
        if (scoutGames.Count == 0)
        {
            ReportText((reportSanma ? "三麻は、" : "") + "まだ検討した対局がありません", new Vector2(0f, 40f), new Vector2(1200f, 60f), 36, Color.white);
            ReportText("段位戦ルールの対局を「Cで解析」すると、ここに入ります", new Vector2(0f, -30f), new Vector2(1400f, 50f), 26, Faint);
            return;
        }

        ReportButton("絞り込み", new Vector2(615f, 488f), new Vector2(200f, 72f), 28, reportPeriod != 0 || reportFormat != 0, ShowReportFilter);
        List<Scout.Game> games = ReportGames();
        List<Scout.Fact> facts = games.SelectMany(g => g.facts).ToList();
        ReportText(PeriodText() + "　" + (reportFormat == 0 ? "東風戦と半荘戦" : FormatNames[reportFormat] + "だけ") + "　" + games.Count + "戦・" + facts.Count + "回の判断" +
            (reportExcluded.Count > 0 ? "　（外した対局 " + reportExcluded.Count + "）" : ""), new Vector2(0f, 425f), new Vector2(1800f, 34f), 23, HomeIvory);

        if (reportTab == GrowthTab) { DrawGrowth(games); return; }
        if (reportTab == GameTab) { DrawGames(games); return; }
        if (reportTab == DrillTab) { DrawDrillTab(facts); return; }
        if (facts.Count == 0)
        {
            ReportText("この条件に合う対局がありません", Vector2.zero, new Vector2(1200f, 60f), 34, Color.white);
            return;
        }
        if (reportTab == SituationTab) DrawSituations(facts);
        else if (reportTab == SceneTab) DrawScenes(facts);
        else DrawOverview(games, facts);
    }

    // ---- 絞り込み ----
    private List<Scout.Game> FormatGames()
    {
        return scoutGames.Where(g => (reportFormat == 0 || g.hanchan == (reportFormat == 2)) && !reportExcluded.Contains(g.file)).ToList();
    }

    private List<Scout.Game> ReportGames()
    {
        List<Scout.Game> games = FormatGames();
        if (reportPeriod == LastGames) return games.Take(10).ToList();
        DateTime from, to;
        return PeriodRange(out from, out to) ? InDays(games, from, to) : games;
    }

    private static List<Scout.Game> InDays(List<Scout.Game> games, DateTime from, DateTime to)
    {
        return games.Where(g => g.played.Date >= from && g.played.Date <= to).ToList();
    }

    // 日付で区切らない期間なら false
    private bool PeriodRange(out DateTime from, out DateTime to)
    {
        DateTime today = DateTime.Today, first = new DateTime(today.Year, today.Month, 1);
        to = today;
        from = today;
        switch (reportPeriod)
        {
            case 2: from = today.AddDays(-6); return true;
            case 3: from = today.AddDays(-29); return true;
            case 4: from = first; return true;
            case 5: from = first.AddMonths(-1); to = first.AddDays(-1); return true;
            case CustomPeriod: from = reportFrom; to = reportTo; return true;
        }
        return false;
    }

    private static string Day(DateTime d) { return d.Month + "/" + d.Day; }

    private string PeriodText()
    {
        DateTime from, to;
        if (!PeriodRange(out from, out to)) return PeriodNames[reportPeriod];
        return (reportPeriod == CustomPeriod ? "" : PeriodNames[reportPeriod] + " ") + Day(from) + "〜" + Day(to);
    }

    private void ShowReportFilter()
    {
        ClearNow(reportPopup);
        reportPopup.SetAsLastSibling();
        Image shade = Box(reportPopup, Vector2.zero, new Vector2(halfWidth * 2f + 100f, halfHeight * 2f + 100f), new Color(0f, 0f, 0f, 0.65f)).GetComponent<Image>();
        shade.raycastTarget = true; // 後ろを押せないようにする
        Box(reportPopup, Vector2.zero, new Vector2(1760f, 860f), new Color(0.08f, 0.11f, 0.17f, 1f));
        PopupText("絞り込み", new Vector2(0f, 375f), 42, Color.white);

        FilterRow("対局した日", 285f, PeriodNames, reportPeriod, i => Keep("reportPeriod", reportPeriod = i));
        if (reportPeriod == CustomPeriod)
        {
            DateRow("はじめ", 195f, reportFrom, d => { reportFrom = d; if (reportTo < d) reportTo = d; });
            DateRow("おわり", 110f, reportTo, d => { reportTo = d; if (reportFrom > d) reportFrom = d; });
        }
        FilterRow("対局の形式", 10f, FormatNames, reportFormat, i => Keep("reportFormat", reportFormat = i));
        FilterRow("大悪手にする損", -85f, MajorChoices.Select(v => v.ToString("0.0") + "pt以上").ToArray(), Array.IndexOf(MajorChoices, ReviewDecision.MajorAt), i =>
        {
            ReviewDecision.MajorAt = MajorChoices[i];
            Keep("reportMajor", i);
        });
        FilterRow("損の分布と局面一覧", -180f, ScopeNames, reportScope, i => Keep("reportScope", reportScope = i));
        PopupText("大悪手は、いつもは1.0pt以上です。変えると牌譜の一覧や検討画面の数え方も変わります", new Vector2(0f, -255f), 22, Faint);
        MenuButton(reportPopup, "閉じる", new Vector2(0f, -350f), new Vector2(320f, 84f), MenuOrange, () => { ClearNow(reportPopup); DrawReport(); });
    }

    private void Keep(string key, int value)
    {
        PlayerPrefs.SetInt(key, value);
        PlayerPrefs.Save();
        scenePage = gamePage = 0;
    }

    private void PopupText(string text, Vector2 position, int size, Color color)
    {
        Text t = NewText(reportPopup, position, new Vector2(1700f, 50f), size);
        t.text = text;
        t.color = color;
    }

    private void FilterRow(string label, float y, string[] names, int selected, Action<int> pick)
    {
        Text head = NewText(reportPopup, new Vector2(-725f, y), new Vector2(260f, 60f), 25);
        head.text = label;
        float width = Mathf.Min(250f, 1420f / names.Length - 8f);
        for (int i = 0; i < names.Length; i++)
        {
            int index = i;
            MenuButton(reportPopup, names[i], new Vector2(-570f + width / 2f + i * (width + 8f), y), new Vector2(width, 72f), i == selected ? MenuOrange : MenuGray,
                       () => { pick(index); ShowReportFilter(); }).GetComponentInChildren<Text>().fontSize = names[i].Length > 7 ? 23 : 27;
        }
    }

    private void DateRow(string label, float y, DateTime date, Action<DateTime> set)
    {
        Text head = NewText(reportPopup, new Vector2(-480f, y), new Vector2(160f, 60f), 25);
        head.text = label;
        string[] names = { "−1か月", "−1日", "", "＋1日", "＋1か月" };
        float[] x = { -290f, -115f, 85f, 285f, 460f };
        Func<DateTime>[] moved = { () => date.AddMonths(-1), () => date.AddDays(-1), null, () => date.AddDays(1), () => date.AddMonths(1) };
        for (int i = 0; i < names.Length; i++)
        {
            if (moved[i] == null)
            {
                Text now = NewText(reportPopup, new Vector2(x[i], y), new Vector2(220f, 60f), 32);
                now.text = date.ToString("yyyy/MM/dd");
                continue;
            }
            Func<DateTime> move = moved[i];
            MenuButton(reportPopup, names[i], new Vector2(x[i], y), new Vector2(165f, 72f), MenuGray, () =>
            {
                DateTime next = move();
                set(next > DateTime.Today ? DateTime.Today : next);
                ShowReportFilter();
            }).GetComponentInChildren<Text>().fontSize = 27;
        }
    }

    // ---- 部品 ----
    private Text ReportText(string text, Vector2 position, Vector2 size, int fontSize, Color color, TextAnchor anchor = TextAnchor.MiddleCenter)
    {
        Text t = NewText(reportContent, position, size, fontSize);
        t.text = text;
        t.color = color;
        t.alignment = anchor;
        return t;
    }

    private Image ReportButton(string label, Vector2 position, Vector2 size, int fontSize, bool selected, UnityEngine.Events.UnityAction onClick)
    {
        Image image = MenuButton(reportContent, label, position, size, selected ? MenuOrange : MenuGray, onClick);
        image.GetComponentInChildren<Text>().fontSize = fontSize;
        return image;
    }

    private void ReportPanel(float left, float top, float width, float height)
    {
        Box(reportContent, new Vector2(left + width / 2f, top - height / 2f), new Vector2(width, height), new Color(0f, 0f, 0f, 0.32f));
    }

    // 表の1行。x は各列の中央（最初の列だけ左端）。文字に <3m> があれば牌の絵にする
    private void ReportRow(float left, float width, float y, float height, float[] x, string[] cells, Color[] colors, int fontSize, Color back,
                           UnityEngine.Events.UnityAction onClick = null)
    {
        var center = new Vector2(left + width / 2f, y);
        if (onClick == null) Box(reportContent, center, new Vector2(width, height - 4f), back);
        else
        {
            Image row = MenuButton(reportContent, "", center, new Vector2(width, height - 4f), back, onClick);
            row.raycastPadding = new Vector4(0f, 0f, 0f, 0f);
        }
        for (int i = 0; i < cells.Length; i++)
        {
            if (cells[i] == "") continue;
            Color color = colors != null && i < colors.Length && colors[i].a > 0f ? colors[i] : Color.white;
            if (cells[i].Contains("<")) Rich(reportContent, new Vector2(x[i], y), cells[i], fontSize, color, i == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter);
            else if (i == 0) ReportText(cells[i], new Vector2(x[i] + 300f, y), new Vector2(600f, height), fontSize, color, TextAnchor.MiddleLeft);
            else ReportText(cells[i], new Vector2(x[i], y), new Vector2(200f, height), fontSize, color);
        }
    }

    private void ReportHead(float y, float[] x, string[] cells, int fontSize)
    {
        for (int i = 0; i < cells.Length; i++)
        {
            if (i == 0) ReportText(cells[i], new Vector2(x[i] + 300f, y), new Vector2(600f, 34f), fontSize, HomeIvory, TextAnchor.MiddleLeft);
            else
            {
                float room = i > 1 ? x[i] - x[i - 1] : 200f; // 隣の列に重ならない幅
                if (i + 1 < x.Length) room = Mathf.Min(room, x[i + 1] - x[i]);
                ReportText(cells[i], new Vector2(x[i], y), new Vector2(Mathf.Min(200f, room), 34f), fontSize, HomeIvory);
            }
        }
    }

    // 折れ線の1本
    private void ReportLine(Vector2 a, Vector2 b, float width, Color color)
    {
        Vector2 d = b - a;
        GameObject line = Box(reportContent, (a + b) * 0.5f, new Vector2(Mathf.Sqrt(d.x * d.x + d.y * d.y) + width * 0.5f, width), color);
        line.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
    }

    private void ReportDot(Vector2 at, float size, Color color)
    {
        GameObject dot = Box(reportContent, at, new Vector2(size, size), color);
        dot.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
    }

    // 前・次のページ。total は全部の行数
    private void ReportPager(float y, int page, int perPage, int total, Action<int> go)
    {
        int pages = Mathf.Max(1, (total + perPage - 1) / perPage);
        if (pages == 1) return;
        ReportText((page + 1) + " / " + pages, new Vector2(700f, y), new Vector2(140f, 50f), 26, Color.white);
        if (page > 0) ReportButton("前", new Vector2(560f, y), new Vector2(130f, 64f), 28, false, () => { go(page - 1); DrawReport(); });
        if (page < pages - 1) ReportButton("次", new Vector2(840f, y), new Vector2(130f, 64f), 28, false, () => { go(page + 1); DrawReport(); });
    }

    // その対局の牌譜を、指定した場面で開く。終わるとレポートに戻る
    private void OpenReviewed(string file, int round = 0, int step = 0)
    {
        PaifuGame game = LoadPaifu(file);
        if (game == null) return;
        homeReport.gameObject.SetActive(false);
        OpenReplay(game, file);
        replayFromReport = true;
        if (round < game.rounds.Count) replayRound = round;
        ShowStep(step);
    }
}
