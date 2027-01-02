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
2027-01-01  一覧のリーチの書き方を、宣言牌のない形に保った
*/
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

// レポートのタブの中身
public partial class MahjongGameManager
{
    // ---- 総合 ----
    private void DrawOverview(List<Scout.Game> games, List<Scout.Fact> facts)
    {
        var t = new Scout.Tally(facts);
        List<Scout.Fact> scope = InScope(facts);
        List<float> losses = scope.Select(f => f.d.Loss).OrderBy(v => v).ToList();
        float middle = losses.Count == 0 ? 0f : losses.Count % 2 == 1 ? losses[losses.Count / 2] : (losses[losses.Count / 2 - 1] + losses[losses.Count / 2]) / 2f;
        var played = games.Where(g => g.facts.Count > 0).ToList();

        var ended = played.Where(g => g.rank > 0).ToList();

        Kpi(0, "悪手率", t.BadRate.ToString("0.00") + "%", "悪手 " + t.bad + " / " + t.n + "手");
        Kpi(1, "大悪手率", t.MajorRate.ToString("0.00") + "%", t.major + "手・悪手の損の " + Percent(t.majorLoss, t.loss));
        Kpi(2, "一致度", t.Agreement.ToString("0.0") + "%", "1位と一致 " + (100f - t.MissRate).ToString("0.0") + "%");
        Kpi(3, "100手あたりの損", t.LossPer100.ToString("0.00") + "pt", "評価 " + Grade(t.Average, t.n, reportSanma) + "・悪手の合計 " + t.loss.ToString("0.0") + "pt");
        Kpi(4, ScopeNames[reportScope], scope.Count + "手", "平均 " + (losses.Count == 0 ? "-" : losses.Average().ToString("0.00")) + "　中央値 " + middle.ToString("0.0") + "pt");
        Kpi(5, "平均着順", ended.Count == 0 ? "-" : ended.Average(g => (float)g.rank).ToString("0.00") + "位", string.Join(" - ", Enumerable.Range(1, reportSanma ? 3 : 4).Select(r => played.Count(g => g.rank == r))));

        DrawLosses(scope, -930f, 245f, 910f, 440f);
        DrawTrend(played.Take(20).Reverse().ToList(), 0f, 245f, 930f, 440f);

        // よく見る状況。押すと、その局面の一覧へ
        ReportText("主な状況の悪手率（押すと局面の一覧）", new Vector2(-630f, -222f), new Vector2(600f, 30f), 22, HomeIvory, TextAnchor.MiddleLeft);
        int[] picks = { Scout.Dahai, Scout.Riichi, Scout.Furo, Scout.VsReach, Scout.OwnFuro, Scout.DealInRound };
        for (int i = 0; i < picks.Length; i++)
        {
            Scout.Situation s = Scout.All[picks[i]];
            int index = picks[i];
            var one = new Scout.Tally(facts.Where(s.match));
            var at = new Vector2(-777f + i * 311f, -340f);
            MenuButton(reportContent, "", at, new Vector2(300f, 180f), new Color(0f, 0f, 0f, 0.42f), () => OpenScenes(index));
            bool weak = one.n >= 20 && one.BadRate > t.BadRate * 1.3f;
            ReportText(s.label.Replace("（鳴き/スルー）", ""), at + new Vector2(0f, 58f), new Vector2(290f, 34f), 23, HomeIvory);
            ReportText(one.n == 0 ? "-" : one.BadRate.ToString("0.0") + "%", at + new Vector2(0f, 6f), new Vector2(290f, 60f), 44, weak ? MajorColor : Color.white);
            ReportText("悪手 " + one.bad + " / " + one.n + "手", at + new Vector2(0f, -38f), new Vector2(290f, 30f), 20, Faint);
            ReportText("大悪手 " + one.major + "・" + one.LossPer100.ToString("0.0") + "pt/100手", at + new Vector2(0f, -65f), new Vector2(290f, 30f), 18, Faint);
        }
        ReportText("赤い数字は、全体の1.3倍より悪手率が高い状況です（20手以上のとき）", new Vector2(0f, -462f), new Vector2(1500f, 30f), 20, Faint);
    }

    private void Kpi(int index, string label, string value, string note)
    {
        var at = new Vector2(-777f + index * 311f, 330f);
        Box(reportContent, at, new Vector2(300f, 140f), new Color(0f, 0f, 0f, 0.32f));
        ReportText(label, at + new Vector2(0f, 47f), new Vector2(290f, 30f), 22, HomeIvory);
        ReportText(value, at + new Vector2(0f, 3f), new Vector2(290f, 56f), 42, Color.white);
        ReportText(note, at + new Vector2(0f, -46f), new Vector2(290f, 30f), 19, Faint);
    }

    // 「損の分布と局面一覧」の対象。0.0ptに丸まる差は除く
    private List<Scout.Fact> InScope(List<Scout.Fact> facts)
    {
        return facts.Where(f => (reportScope == 0 ? f.d.Bad : reportScope == 1 ? !f.d.Matched : f.d.Loss > 0f) && f.d.Loss >= 0.05f).ToList();
    }

    // 0.1ptきざみの分布。3.0pt以上は1本にまとめる
    private void DrawLosses(List<Scout.Fact> scope, float left, float top, float width, float height)
    {
        ReportPanel(left, top, width, height);
        ReportText("損の大きさの分布（0.1ptきざみ・赤は大悪手の大きさ）", new Vector2(left + width / 2f, top - 25f), new Vector2(width, 30f), 22, HomeIvory);
        if (scope.Count == 0)
        {
            ReportText("この条件に合う判断はありません", new Vector2(left + width / 2f, top - height / 2f), new Vector2(width, 40f), 26, Faint);
            return;
        }
        const int most = 30;
        var counts = new int[most + 1];
        foreach (Scout.Fact f in scope) counts[Mathf.Clamp(Mathf.RoundToInt(f.d.Loss * 10f), 1, most)]++;
        int last = Mathf.Max(10, Enumerable.Range(1, most).Last(i => counts[i] > 0));
        float max = counts.Max(), step = (width - 60f) / last, bottom = top - height + 50f, room = height - 130f;
        for (int i = 1; i <= last; i++)
        {
            float x = left + 30f + (i - 0.5f) * step, h = room * counts[i] / max;
            if (counts[i] > 0)
            {
                Box(reportContent, new Vector2(x, bottom + h / 2f), new Vector2(step * 0.76f, h), i / 10f >= ReviewDecision.MajorAt - 0.01f ? MajorColor : LineBlue);
                ReportText(counts[i].ToString(), new Vector2(x, bottom + h + 14f), new Vector2(step, 24f), last > 20 ? 16 : 19, Color.white);
            }
            if (i % (last > 15 ? 5 : 1) == 0 || i == last) ReportText(i == most ? "3.0〜" : (i / 10f).ToString("0.0"), new Vector2(x, bottom - 20f), new Vector2(70f, 24f), 18, Faint);
        }
    }

    // 1戦ごとの悪手率（棒）と一致度（線）。左が古い
    private void DrawTrend(List<Scout.Game> games, float left, float top, float width, float height)
    {
        ReportPanel(left, top, width, height);
        ReportText("対局ごとの推移（最近" + games.Count + "戦・押すと牌譜）", new Vector2(left + width / 2f, top - 25f), new Vector2(width, 30f), 22, HomeIvory);
        ReportText("棒：悪手率", new Vector2(left + 80f, top - 58f), new Vector2(140f, 26f), 18, HomeGold);
        ReportText("線：一致度", new Vector2(left + width - 80f, top - 58f), new Vector2(140f, 26f), 18, LineBlue);
        List<Scout.Tally> all = games.Select(g => new Scout.Tally(g.facts)).ToList();
        float max = Mathf.Max(8f, all.Max(t => t.BadRate)), low = Mathf.Max(0f, Mathf.Floor(all.Min(t => t.Agreement) / 10f) * 10f - 5f);
        float step = Mathf.Min(110f, (width - 100f) / games.Count), bottom = top - height + 72f, room = height - 160f;
        float first = left + width / 2f - step * games.Count / 2f;
        Vector2 before = Vector2.zero;
        for (int i = 0; i < 3; i++)
        {
            float y = bottom + room * i / 2f;
            Box(reportContent, new Vector2(left + width / 2f, y), new Vector2(width - 90f, 1f), new Color(1f, 1f, 1f, 0.15f));
            ReportText((max * i / 2f).ToString("0") + "%", new Vector2(left + 24f, y), new Vector2(50f, 22f), 15, HomeGold);
            ReportText((low + (100f - low) * i / 2f).ToString("0") + "%", new Vector2(left + width - 24f, y), new Vector2(50f, 22f), 15, LineBlue);
        }
        for (int i = 0; i < games.Count; i++)
        {
            string file = games[i].file;
            float x = first + (i + 0.5f) * step, h = room * all[i].BadRate / max;
            Image hit = MenuButton(reportContent, "", new Vector2(x, top - height / 2f - 20f), new Vector2(step, height - 60f), new Color(0f, 0f, 0f, 0f), () => OpenReviewed(file));
            hit.raycastPadding = new Vector4(0f, 0f, 0f, 0f);
            Box(reportContent, new Vector2(x, bottom + h / 2f), new Vector2(step * 0.6f, h + 1f), new Color(HomeGold.r, HomeGold.g, HomeGold.b, 0.75f));
            ReportText(all[i].BadRate.ToString("0.0"), new Vector2(x, bottom + 12f), new Vector2(step, 22f), 15, Color.white);
            if (step > 58f || (games.Count - 1 - i) % 2 == 0) ReportText(Day(games[i].played), new Vector2(x, bottom - 18f), new Vector2(step * 2f, 22f), 15, Faint);
            ReportText(games[i].RankText, new Vector2(x, bottom - 40f), new Vector2(step, 22f), 16, games[i].rank == 1 ? HomeGold : Faint);
        }
        for (int i = 0; i < games.Count; i++)
        {
            var at = new Vector2(first + (i + 0.5f) * step, bottom + room * (all[i].Agreement - low) / (100f - low));
            if (i > 0) ReportLine(before, at, 4f, LineBlue);
            ReportDot(at, 11f, LineBlue);
            before = at;
        }
    }

    // ---- 成長 ----
    private const int Spans = 5; // 並べる区間の数
    private static readonly string[] GrowthPages = { "1週間ごとの変化", "1か月ごとの変化", "期間の比較と推移" };
    private static readonly string[] WeekNames = { "直近7日", "1週間前", "2週間前", "3週間前", "4週間前" }, MonthNames = { "今月", "先月", "2か月前", "3か月前", "4か月前" };
    private static readonly string[] ChangeWords = { "", "良化", "悪化", "横ばい" };
    private static readonly int[] GrowthSituations =
    {
        Scout.Dahai, Scout.Riichi, Scout.Furo, Scout.VsReach, Scout.Early, Scout.Mid, Scout.Late, Scout.Oya, Scout.Ko, Scout.AllLast
    };
    private int growthPage;

    private static Color ChangeColor(int change)
    {
        return change == Scout.Good ? GoodColor : change == Scout.Worse ? MajorColor : Faint;
    }

    private static string ChangeText(int change, float diff, string format)
    {
        return (diff > 0f ? "▲" : diff < 0f ? "▼" : "") + Mathf.Abs(diff).ToString(format) + " " + ChangeWords[change];
    }

    private void DrawGrowth(List<Scout.Game> filtered)
    {
        for (int i = 0; i < GrowthPages.Length; i++)
        {
            int page = i;
            ReportButton(GrowthPages[i], new Vector2(-755f + i * 340f, 368f), new Vector2(330f, 62f), 27, i == growthPage, () => { growthPage = page; DrawReport(); });
        }
        if (growthPage == 2) DrawCompare(filtered);
        else DrawChanges(growthPage == 1);
    }

    // 今から5区間ぶんを並べて、前の区間と比べた良し悪しを色で見せる。対局日の絞り込みは使わない
    private void DrawChanges(bool monthly)
    {
        List<Scout.Game> games = FormatGames();
        DateTime today = DateTime.Today;
        var from = new DateTime[Spans];
        var spans = new List<Scout.Game>[Spans];
        var names = new string[Spans];
        for (int i = 0; i < Spans; i++)
        {
            int ago = Spans - 1 - i;
            DateTime to;
            if (monthly)
            {
                from[i] = new DateTime(today.Year, today.Month, 1).AddMonths(-ago);
                to = from[i].AddMonths(1).AddDays(-1);
                names[i] = MonthNames[ago] + "\n" + from[i].Month + "月・";
            }
            else
            {
                to = today.AddDays(-7 * ago);
                from[i] = to.AddDays(-6);
                names[i] = WeekNames[ago] + "\n" + Day(from[i]) + "〜" + Day(to) + "・";
            }
            spans[i] = InDays(games, from[i], to);
            names[i] += spans[i].Count + "戦";
        }
        if (spans.All(s => s.Count == 0))
        {
            ReportText("この5" + (monthly ? "か月" : "週間") + "に、検討した対局がありません", Vector2.zero, new Vector2(1200f, 60f), 32, Color.white);
            return;
        }

        const float left = -930f, width = 1270f, column = 194f, height = 41f;
        ReportPanel(left, 328f, width, 800f);
        for (int i = 0; i < Spans; i++) ReportText(names[i], new Vector2(left + 300f + (i + 0.5f) * column, 296f), new Vector2(column, 60f), 17, HomeIvory);
        float y = 243f;
        var rows = new List<Scout.Cell[]>();
        ReportText("全体", new Vector2(left + 162f, y), new Vector2(300f, 34f), 20, HomeGold, TextAnchor.MiddleLeft);
        foreach (Scout.Metric m in Scout.Metrics)
        {
            Scout.Metric metric = m;
            Scout.Cell[] cells = spans.Select(s => Scout.Measure(metric, s)).ToArray();
            rows.Add(cells);
            ChangeRow(m.label, cells, m.sign, m.format, m.unit, left, column, y -= height, height);
        }
        y -= height;
        ReportText("場面ごとの悪手率", new Vector2(left + 162f, y), new Vector2(300f, 34f), 20, HomeGold, TextAnchor.MiddleLeft);
        foreach (int index in GrowthSituations)
        {
            Scout.Situation s = Scout.All[index];
            ChangeRow(s.label.Replace("（鳴き/スルー）", "").Replace("ぜんぶ", ""), spans.Select(g => Scout.Measure(s, g)).ToArray(), -1, "0.0", "%", left, column, y -= height, height);
        }

        // 右：いまの数字と、一番古い区間からの変化
        for (int i = 0; i < Scout.Metrics.Length; i++)
        {
            Scout.Metric m = Scout.Metrics[i];
            Scout.Cell[] cells = rows[i];
            Scout.Cell now = cells[Spans - 1];
            int first = Array.FindIndex(cells, c => c.has);
            float diff = 0f;
            int change = first >= 0 && first < Spans - 1 ? Scout.Judge(now, cells[first], m.sign, out diff) : Scout.Unknown;
            var at = new Vector2(640f, 252f - i * 160f);
            Box(reportContent, at, new Vector2(580f, 152f), new Color(0f, 0f, 0f, 0.32f));
            Box(reportContent, at + new Vector2(-287f, 0f), new Vector2(6f, 152f), ChangeColor(change));
            ReportText(m.label + (m.sign > 0 ? "（高いほど良い）" : "（低いほど良い）"), at + new Vector2(-130f, 50f), new Vector2(290f, 30f), 20, HomeIvory);
            ReportText(now.has ? now.value.ToString(m.format) + m.unit : "-", at + new Vector2(-130f, 4f), new Vector2(290f, 56f), 42, Color.white);
            ReportText(change == Scout.Unknown ? "比べるには対局が足りません" : names[first].Split('\n')[0] + "より " + ChangeText(change, diff, m.format),
                       at + new Vector2(-130f, -47f), new Vector2(300f, 30f), 19, ChangeColor(change));
            Spark(cells, m.sign, at + new Vector2(150f, 0f), 230f, 90f);
        }
        ReportText("緑は良化、赤は悪化。対局ごとのばらつきの範囲に収まる小さな差は「横ばい」です。「参考」は数が少ない区間です" + (monthly ? "。今月は今日までの数字です" : ""),
                   new Vector2(0f, -492f), new Vector2(1850f, 28f), 19, Faint);
    }

    private void ChangeRow(string label, Scout.Cell[] cells, int sign, string format, string unit, float left, float column, float y, float height)
    {
        ReportText(label, new Vector2(left + 162f, y), new Vector2(300f, height), 21, Color.white, TextAnchor.MiddleLeft);
        for (int i = 0; i < cells.Length; i++)
        {
            int past = Array.FindLastIndex(cells, Mathf.Max(0, i - 1), c => c.has);
            float diff = 0f;
            int change = i > 0 && past >= 0 ? Scout.Judge(cells[i], cells[past], sign, out diff) : Scout.Unknown;
            Color color = ChangeColor(change);
            float x = left + 300f + (i + 0.5f) * column;
            Box(reportContent, new Vector2(x, y), new Vector2(column - 5f, height - 4f), new Color(color.r, color.g, color.b, change == Scout.Good || change == Scout.Worse ? 0.20f : 0.05f));
            if (!cells[i].has)
            {
                ReportText("-", new Vector2(x, y), new Vector2(column, height), 20, Faint);
                continue;
            }
            string note = change != Scout.Unknown ? ChangeText(change, diff, format) : cells[i].error < 0f ? "参考" : "";
            ReportText(cells[i].value.ToString(format) + unit, new Vector2(note == "" ? x : x - 50f, y), new Vector2(90f, height), 21, Color.white);
            if (note != "") ReportText(note, new Vector2(x + 45f, y), new Vector2(110f, height), 16, color);
        }
    }

    // 小さな折れ線
    private void Spark(Scout.Cell[] cells, int sign, Vector2 center, float width, float height)
    {
        List<int> at = Enumerable.Range(0, cells.Length).Where(i => cells[i].has).ToList();
        if (at.Count == 0) return;
        float low = at.Min(i => cells[i].value), high = at.Max(i => cells[i].value);
        Func<int, Vector2> point = i => center + new Vector2((i / (cells.Length - 1f) - 0.5f) * width,
            high - low < 1e-6f ? 0f : ((cells[i].value - low) / (high - low) - 0.5f) * height);
        for (int k = 1; k < at.Count; k++)
        {
            float diff;
            ReportLine(point(at[k - 1]), point(at[k]), 6f, ChangeColor(Scout.Judge(cells[at[k]], cells[at[k - 1]], sign, out diff)));
        }
        for (int k = 0; k < at.Count; k++) ReportDot(point(at[k]), k == at.Count - 1 ? 16f : 11f, k == at.Count - 1 ? Color.white : Faint);
    }

    private bool growthByMonth;

    // 選んだ期間と、その直前の同じ日数の比較。下は週ごと・月ごとの推移
    private void DrawCompare(List<Scout.Game> filtered)
    {
        DateTime from, to;
        if (!PeriodRange(out from, out to)) { to = DateTime.Today; from = to.AddDays(-29); }
        int days = (int)(to - from).TotalDays + 1;
        DateTime oldTo = from.AddDays(-1), oldFrom = from.AddDays(-days);
        List<Scout.Game> games = FormatGames(), now = InDays(games, from, to), before = InDays(games, oldFrom, oldTo);

        ReportPanel(-930f, 325f, 900f, 390f);
        ReportText("この期間と、その前の同じ" + days + "日間の比較", new Vector2(-480f, 298f), new Vector2(880f, 34f), 23, HomeGold);
        float[] x = { -910f, -585f, -355f, -140f };
        ReportHead(255f, x, new[] { "", "前 " + Day(oldFrom) + "〜" + Day(oldTo), "今 " + Day(from) + "〜" + Day(to), "変化" }, 20);
        ReportRow(-920f, 880f, 212f, 46f, x, new[] { "対局数", before.Count + "戦", now.Count + "戦", Mathf.Min(before.Count, now.Count) < 5 ? "5戦未満は参考程度" : "" }, new[] { Color.white, Color.white, Color.white, Faint }, 22, new Color(1f, 1f, 1f, 0.05f));
        for (int i = 0; i < Scout.Metrics.Length; i++)
        {
            Scout.Metric m = Scout.Metrics[i];
            Scout.Cell a = Scout.Measure(m, before), b = Scout.Measure(m, now);
            string change = "-";
            Color color = Faint;
            if (a.has && b.has)
            {
                float diff = Mathf.Round((b.value - a.value) * 100f) / 100f;
                bool same = float.Parse(Mathf.Abs(diff).ToString(m.format)) == 0f;
                color = same ? Faint : diff * m.sign > 0f ? GoodColor : MajorColor;
                change = same ? "変化なし" : (diff > 0f ? "+" : "") + diff.ToString(m.format) + "　" + (diff * m.sign > 0f ? "改善" : "悪化");
            }
            ReportRow(-920f, 880f, 166f - i * 46f, 46f, x, new[] { m.label, a.has ? a.value.ToString(m.format) + m.unit : "-", b.has ? b.value.ToString(m.format) + m.unit : "-", change },
                      new[] { Color.white, Color.white, Color.white, color }, 22, new Color(1f, 1f, 1f, 0.05f));
        }

        // 推移
        var buckets = filtered.Where(g => g.facts.Count > 0).GroupBy(g => growthByMonth ? new DateTime(g.played.Year, g.played.Month, 1)
                : g.played.Date.AddDays(-(((int)g.played.DayOfWeek + 6) % 7))).OrderBy(b => b.Key).ToList();
        ReportButton("週ごと", new Vector2(-845f, -108f), new Vector2(160f, 58f), 25, !growthByMonth, () => { growthByMonth = false; DrawReport(); });
        ReportButton("月ごと", new Vector2(-677f, -108f), new Vector2(160f, 58f), 25, growthByMonth, () => { growthByMonth = true; DrawReport(); });
        ReportText("期間ごとの推移（新しい順）", new Vector2(-300f, -108f), new Vector2(500f, 34f), 22, HomeGold);
        ReportPanel(-930f, -145f, 900f, 360f);
        float[] c = { -910f, -645f, -545f, -435f, -315f, -195f, -90f };
        ReportHead(-165f, c, new[] { "期間", "対局", "着順", "一致度", "悪手率", "大悪手率", "損/100手" }, 19);
        Func<DateTime, string> name = d => growthByMonth ? d.Year + "/" + d.Month + "月" : Day(d) + "〜" + Day(d.AddDays(6));
        var recent = buckets.AsEnumerable().Reverse().Take(7).ToList();
        for (int i = 0; i < recent.Count; i++)
        {
            List<Scout.Game> g = recent[i].ToList();
            string[] cells = { name(recent[i].Key), g.Count + "戦" };
            foreach (int k in new[] { 4, 0, 1, 2, 3 }) 
            {
                Scout.Cell cell = Scout.Measure(Scout.Metrics[k], g);
                cells = cells.Append(cell.has ? cell.value.ToString(Scout.Metrics[k].format) + (k == 4 ? "" : Scout.Metrics[k].unit) : "-").ToArray();
            }
            ReportRow(-920f, 880f, -206f - i * 43f, 43f, c, cells, null, 21, new Color(1f, 1f, 1f, 0.05f));
        }
        for (int k = 0; k < 2; k++) DrawBuckets(Scout.Metrics[k], buckets.Skip(Mathf.Max(0, buckets.Count - 10)).ToList(), name, 0f, 325f - k * 425f, 930f, 405f);
    }

    private void DrawBuckets(Scout.Metric m, List<IGrouping<DateTime, Scout.Game>> buckets, Func<DateTime, string> name, float left, float top, float width, float height)
    {
        ReportPanel(left, top, width, height);
        ReportText(m.label + "の推移（" + (m.sign > 0 ? "高い" : "低い") + "ほど良い・小さい点は5戦未満）", new Vector2(left + width / 2f, top - 25f), new Vector2(width, 30f), 22, HomeIvory);
        if (buckets.Count == 0)
        {
            ReportText("この期間に対局がありません", new Vector2(left + width / 2f, top - height / 2f), new Vector2(width, 40f), 24, Faint);
            return;
        }
        List<float> values = buckets.Select(b => Scout.Measure(m, b.ToList()).value).ToList();
        float low = m.sign > 0 ? Mathf.Max(0f, Mathf.Floor(values.Min() / 10f) * 10f - 10f) : 0f, high = m.sign > 0 ? 100f : Mathf.Max(5f, Mathf.Ceil(values.Max() / 5f) * 5f);
        float bottom = top - height + 55f, room = height - 135f, step = (width - 110f) / buckets.Count;
        for (int i = 0; i < 3; i++)
        {
            float y = bottom + room * i / 2f;
            Box(reportContent, new Vector2(left + width / 2f + 20f, y), new Vector2(width - 90f, 1f), new Color(1f, 1f, 1f, 0.18f));
            ReportText((low + (high - low) * i / 2f).ToString("0.#") + "%", new Vector2(left + 34f, y), new Vector2(70f, 24f), 17, Faint);
        }
        Vector2 before = Vector2.zero;
        for (int i = 0; i < buckets.Count; i++)
        {
            var at = new Vector2(left + 85f + (i + 0.5f) * step, bottom + room * (values[i] - low) / (high - low));
            if (i > 0) ReportLine(before, at, 5f, LineBlue);
            before = at;
        }
        for (int i = 0; i < buckets.Count; i++)
        {
            var at = new Vector2(left + 85f + (i + 0.5f) * step, bottom + room * (values[i] - low) / (high - low));
            ReportDot(at, buckets[i].Count() < 5 ? 10f : 18f, LineBlue);
            ReportText(values[i].ToString(m.format), at + new Vector2(0f, 24f), new Vector2(step, 26f), 20, Color.white);
            ReportText(name(buckets[i].Key), new Vector2(at.x, bottom - 24f), new Vector2(step, 26f), buckets.Count > 7 ? 14 : 17, Faint);
        }
    }

    // ---- 状況別 ----
    private int situationPage;

    // 三麻に4位はない
    private Scout.Situation[] SituationItems(Scout.Group g) { return reportSanma ? g.items.Where(s => !s.label.StartsWith("4位")).ToArray() : g.items; }

    private void DrawSituations(List<Scout.Fact> facts)
    {
        string[] pages = { "判断・押し引き・自分の手", "巡目・親子・局の結果" };
        for (int i = 0; i < 2; i++)
        {
            int page = i;
            ReportButton(pages[i], new Vector2(-715f + i * 440f, 368f), new Vector2(430f, 62f), 27, i == situationPage, () => { situationPage = page; DrawReport(); });
        }
        ReportText("行を押すと、その局面の一覧が出ます", new Vector2(600f, 368f), new Vector2(660f, 34f), 21, Faint);

        ReportPanel(-930f, 328f, 1860f, 815f);
        float[] x = { -905f, -455f, -355f, -245f, -30f, 215f, 385f, 545f, 700f, 850f };
        ReportHead(308f, x, new[] { "状況", "判断数", "悪手", "悪手率", "悪手率（赤は大悪手）", "大悪手", "不一致", "損pt", "損/100手", "平均の損" }, 20);
        Scout.Group[] groups = Scout.Groups.Skip(situationPage * 3).Take(3).ToArray();
        int lines = groups.Sum(g => SituationItems(g).Length + 1);
        float height = Mathf.Min(48f, 768f / lines), y = 284f - height / 2f;
        float average = new Scout.Tally(facts).BadRate;
        foreach (Scout.Group g in groups)
        {
            ReportText(g.title, new Vector2(-915f + 350f, y), new Vector2(700f, height), 21, HomeGold, TextAnchor.MiddleLeft);
            y -= height;
            Scout.Situation[] items = SituationItems(g);
            var tallies = items.Select(s => new Scout.Tally(facts.Where(s.match))).ToList();
            float max = Mathf.Max(5f, tallies.Max(t => t.BadRate));
            for (int i = 0; i < items.Length; i++)
            {
                Scout.Tally t = tallies[i];
                int index = Array.IndexOf(Scout.All, items[i]);
                bool weak = t.n >= 20 && t.BadRate > average * 1.3f;
                Color strong = weak ? MajorColor : Color.white;
                string[] cells = t.n == 0 ? new[] { items[i].label, "0", "-", "-", "", "-", "-", "-", "-", "-" } : new[]
                {
                    items[i].label + (t.n < 20 ? "　（少ない）" : ""), t.n.ToString(), t.bad.ToString(), t.BadRate.ToString("0.00") + "%", "",
                    t.major + "（" + t.MajorRate.ToString("0.0") + "%）", t.miss + "（" + t.MissRate.ToString("0") + "%）", t.loss.ToString("0.0"),
                    t.LossPer100.ToString("0.00"), t.bad == 0 ? "-" : (t.loss / t.bad).ToString("0.00")
                };
                ReportRow(-920f, 1840f, y, height, x, cells, new[] { strong, Color.white, Color.white, strong }, 21, new Color(1f, 1f, 1f, 0.06f), () => { if (t.n > 0) OpenScenes(index); });
                const float barLeft = -165f, barWidth = 270f;
                Box(reportContent, new Vector2(barLeft + barWidth / 2f, y), new Vector2(barWidth, 16f), new Color(1f, 1f, 1f, 0.08f));
                float bad = barWidth * t.BadRate / max, major = barWidth * t.MajorRate / max;
                if (bad > 0f) Box(reportContent, new Vector2(barLeft + bad / 2f, y), new Vector2(bad, 16f), HomeGold);
                if (major > 0f) Box(reportContent, new Vector2(barLeft + major / 2f, y), new Vector2(major, 16f), MajorColor);
                y -= height;
            }
        }
    }

    // ---- 局面一覧 ----
    private const int ScenesPerPage = 11;
    private static readonly string[] SceneFlags = { "すべて", "悪手だけ", "大悪手だけ" };
    private int sceneSituation = -1, sceneFlag, scenePage;
    private bool sceneByDate;

    private void OpenScenes(int situation)
    {
        sceneSituation = situation;
        scenePage = 0;
        reportTab = SceneTab;
        DrawReport();
    }

    private void DrawScenes(List<Scout.Fact> facts)
    {
        ReportButton("状況：" + (sceneSituation < 0 ? "すべて" : Scout.All[sceneSituation].label), new Vector2(-655f, 368f), new Vector2(550f, 62f), 25, sceneSituation >= 0, ShowSituationPicker);
        for (int i = 0; i < SceneFlags.Length; i++)
        {
            int flag = i;
            ReportButton(SceneFlags[i], new Vector2(-265f + i * 196f, 368f), new Vector2(188f, 62f), 25, i == sceneFlag, () => { sceneFlag = flag; scenePage = 0; DrawReport(); });
        }
        ReportButton("損が大きい順", new Vector2(495f, 368f), new Vector2(210f, 62f), 25, !sceneByDate, () => { sceneByDate = false; scenePage = 0; DrawReport(); });
        ReportButton("新しい順", new Vector2(700f, 368f), new Vector2(188f, 62f), 25, sceneByDate, () => { sceneByDate = true; scenePage = 0; DrawReport(); });

        List<Scout.Fact> list = InScope(facts).Where(f => (sceneSituation < 0 || Scout.All[sceneSituation].match(f)) && (sceneFlag == 0 || (sceneFlag == 1 ? f.d.Bad : f.d.Major))).ToList();
        list = sceneByDate ? list.OrderByDescending(f => f.game.played).ThenBy(f => f.d.round).ThenBy(f => f.d.step).ToList() : list.OrderByDescending(f => f.d.Loss).ToList();
        ReportText(list.Count + "件", new Vector2(865f, 368f), new Vector2(130f, 34f), 24, Color.white);
        if (list.Count == 0)
        {
            ReportText("この条件に合う局面はありません", Vector2.zero, new Vector2(1200f, 60f), 32, Color.white);
            return;
        }

        scenePage = Mathf.Clamp(scenePage, 0, (list.Count - 1) / ScenesPerPage);
        ReportPanel(-930f, 328f, 1860f, 742f);
        float[] x = { -905f, -585f, -440f, -230f, 10f, 180f, 335f, 500f, 755f };
        ReportHead(308f, x, new[] { "対局した日", "局", "巡目", "実際", "Miai", "損pt", "確率（実際/Miai）", "判定", "場面" }, 20);
        const float height = 64f;
        for (int i = 0; i < ScenesPerPage && scenePage * ScenesPerPage + i < list.Count; i++)
        {
            Scout.Fact f = list[scenePage * ScenesPerPage + i];
            ReviewOption made = f.d.options[f.d.played], best = f.d.options[0];
            var tags = new List<string> { new[] { "打牌", "リーチ判断", "鳴き判断", "カン判断", "和了判断" }[f.category] };
            if (f.d.threats > 0) tags.Add(f.d.threats + "人からリーチ");
            if (f.round.outcome == Scout.DealIn) tags.Add("放銃した局");
            else if (f.round.allLast) tags.Add("オーラス");
            Color judge = f.d.Major ? MajorColor : f.d.Bad ? BadColor : Faint;
            ReportRow(-920f, 1840f, 258f - i * height, height, x, new[]
            {
                f.game.played.ToString("MM/dd HH:mm") + "　" + f.game.RankText, RoundName(f.round.kyoku, f.game.Seats) + (f.round.honba > 0 ? " " + f.round.honba + "本" : ""), f.d.turn + "巡",
                made.type == "reach" ? "リーチ" : OptionMark(made), OptionMark(best), f.d.Loss.ToString("0.0"), (made.p * 100f).ToString("0.0") + " / " + (best.p * 100f).ToString("0") + "%",
                f.d.Major ? (Lang.English ? "Blunder" : "大悪手") : f.d.Bad ? (Lang.English ? "Mistake" : "悪手") : f.d.Matched ? "一致" : "不一致", string.Join("・", tags)
            }, new[] { Color.white, Color.white, Color.white, Color.white, Color.white, judge, Color.white, judge, Faint }, 22, new Color(1f, 1f, 1f, 0.07f),
            () => OpenReviewed(f.game.file, f.d.round, f.d.step));
        }
        ReportText("押すとその場面の牌譜が開きます。「終了」でここに戻ります", new Vector2(-560f, -452f), new Vector2(800f, 34f), 21, Faint);
        ReportPager(-455f, scenePage, ScenesPerPage, list.Count, p => scenePage = p);
    }

    private void ShowSituationPicker()
    {
        ClearNow(reportPopup);
        reportPopup.SetAsLastSibling();
        Image shade = Box(reportPopup, Vector2.zero, new Vector2(halfWidth * 2f + 100f, halfHeight * 2f + 100f), new Color(0f, 0f, 0f, 0.65f)).GetComponent<Image>();
        shade.raycastTarget = true;
        Box(reportPopup, Vector2.zero, new Vector2(1820f, 960f), new Color(0.08f, 0.11f, 0.17f, 1f));
        PopupText("状況を選ぶ", new Vector2(0f, 435f), 36, Color.white);
        Action<int, string, Vector2, float> button = (index, label, at, width) =>
            MenuButton(reportPopup, label, at, new Vector2(width, 66f), index == sceneSituation ? MenuOrange : MenuGray, () => { ClearNow(reportPopup); OpenScenes(index); })
                .GetComponentInChildren<Text>().fontSize = 22;
        button(-1, "すべて", new Vector2(0f, 368f), 420f);

        // 左から、判断と巡目 / 押し引きと自分の手と親子 / 局の結果など
        int[][] columns = { new[] { 0, 3 }, new[] { 1, 2, 4 }, new[] { 5 } };
        for (int c = 0; c < columns.Length; c++)
        {
            float y = 310f;
            foreach (int g in columns[c])
            {
                Text title = NewText(reportPopup, new Vector2(-600f + c * 600f, y), new Vector2(560f, 30f), 21);
                title.text = Scout.Groups[g].title;
                title.color = HomeGold;
                y -= 52f;
                foreach (Scout.Situation s in SituationItems(Scout.Groups[g]))
                {
                    button(Array.IndexOf(Scout.All, s), s.label, new Vector2(-600f + c * 600f, y), 560f);
                    y -= 72f;
                }
                y += 14f;
            }
        }
        MenuButton(reportPopup, "閉じる", new Vector2(-600f, -425f), new Vector2(300f, 70f), MenuGray, () => ClearNow(reportPopup)).GetComponentInChildren<Text>().fontSize = 28;
    }

    // ---- 対局・局 ----
    private const int GamesPerPage = 10;
    private int gamePage, roundOutcome = -1;
    private bool showRounds;

    private void DrawGames(List<Scout.Game> games)
    {
        ReportButton("対局", new Vector2(-835f, 368f), new Vector2(180f, 62f), 27, !showRounds, () => { showRounds = false; gamePage = 0; DrawReport(); });
        ReportButton("局ごと", new Vector2(-645f, 368f), new Vector2(180f, 62f), 27, showRounds, () => { showRounds = true; gamePage = 0; DrawReport(); });
        if (showRounds) { DrawRounds(games); return; }

        // 外した対局も、戻せるように並べる
        List<Scout.Game> list = games.Concat(scoutGames.Where(g => reportExcluded.Contains(g.file))).OrderByDescending(g => g.played).ToList();
        gamePage = Mathf.Clamp(gamePage, 0, Mathf.Max(0, (list.Count - 1) / GamesPerPage));
        ReportText("行を押すと牌譜が開きます。左のボタンで、その対局を集計から外せます", new Vector2(330f, 368f), new Vector2(1100f, 34f), 21, Faint);
        ReportPanel(-930f, 328f, 1860f, 742f);
        float[] x = { -735f, -400f, -250f, -112f, 35f, 188f, 325f, 460f, 615f, 765f };
        ReportHead(308f, x, new[] { "対局した日", "形式", "着順", "素点", "判断数", "悪手（率）", "大悪手", "一致度", "損/100手", "評価" }, 20);
        for (int i = 0; i < GamesPerPage && gamePage * GamesPerPage + i < list.Count; i++)
        {
            Scout.Game g = list[gamePage * GamesPerPage + i];
            var t = new Scout.Tally(g.facts);
            string grade = Grade(t.Average, t.n, g.sanma);
            float y = 252f - i * 70f;
            bool off = reportExcluded.Contains(g.file);
            Color color = off ? new Color(1f, 1f, 1f, 0.4f) : Color.white;
            ReportButton(off ? "外した" : "集計中", new Vector2(-838f, y), new Vector2(150f, 58f), 22, !off, () =>
            {
                if (!reportExcluded.Remove(g.file)) reportExcluded.Add(g.file);
                DrawReport();
            });
            ReportRow(-752f, 1672f, y, 70f, x, new[]
            {
                g.played.ToString("yyyy/MM/dd HH:mm"), g.hanchan ? "半荘戦" : "東風戦", g.RankText, g.score.ToString(), t.n.ToString(),
                t.bad + "（" + t.BadRate.ToString("0.0") + "%）", t.major.ToString(), t.Agreement.ToString("0.0") + "%", t.LossPer100.ToString("0.00"), grade
            }, new[] { color, color, off ? color : g.rank == 1 ? HomeGold : Color.white, color, color, color, color, color, color, off ? color : GradeColor(grade) }, 23, new Color(1f, 1f, 1f, off ? 0.02f : 0.07f), () => OpenReviewed(g.file));
        }
        ReportPager(-455f, gamePage, GamesPerPage, list.Count, p => gamePage = p);
    }

    private void DrawRounds(List<Scout.Game> games)
    {
        string[] names = { "すべて", "ツモ和了", "ロン和了", "放銃", "被ツモ", "横移動", "流局" };
        for (int i = 0; i < names.Length; i++)
        {
            int outcome = i - 1;
            ReportButton(names[i], new Vector2(-420f + i * 178f, 368f), new Vector2(170f, 62f), 24, outcome == roundOutcome, () => { roundOutcome = outcome; gamePage = 0; DrawReport(); });
        }
        List<Scout.Round> list = games.SelectMany(g => g.rounds).Where(r => roundOutcome < 0 || r.outcome == roundOutcome).ToList();
        ReportText(list.Count + "局", new Vector2(860f, 368f), new Vector2(130f, 34f), 24, Color.white);
        if (list.Count == 0)
        {
            ReportText("この条件に合う局はありません", Vector2.zero, new Vector2(1200f, 60f), 32, Color.white);
            return;
        }
        const int perPage = 14;
        gamePage = Mathf.Clamp(gamePage, 0, (list.Count - 1) / perPage);
        ReportPanel(-930f, 328f, 1860f, 742f);
        float[] x = { -905f, -545f, -425f, -285f, -115f, 40f, 160f, 300f, 450f, 720f };
        ReportHead(308f, x, new[] { "対局した日", "局", "親・子", "結果", "収支", "開始順位", "判断数", "悪手（率）", "損pt", "リーチ・副露" }, 20);
        for (int i = 0; i < perPage && gamePage * perPage + i < list.Count; i++)
        {
            Scout.Round r = list[gamePage * perPage + i];
            var t = new Scout.Tally(r.game.facts.Where(f => f.round == r));
            var flags = new List<string>();
            if (r.reached) flags.Add("自分リーチ");
            if (r.furo) flags.Add("自分副露");
            if (r.reaches > 0) flags.Add("相手リーチ" + r.reaches);
            Color result = r.outcome == Scout.DealIn ? MajorColor : r.outcome == Scout.TsumoWin || r.outcome == Scout.RonWin ? GoodColor : Color.white;
            ReportRow(-920f, 1840f, 265f - i * 50f, 50f, x, new[]
            {
                r.game.played.ToString("yyyy/MM/dd HH:mm"), RoundName(r.kyoku, r.game.Seats) + (r.honba > 0 ? " " + r.honba + "本" : ""), r.oya ? "親" : "子", Scout.Outcomes[r.outcome],
                (r.delta > 0 ? "+" : "") + r.delta, r.rank + "位", t.n.ToString(), t.bad + "（" + (t.n == 0 ? "-" : t.BadRate.ToString("0.0") + "%") + "）", t.loss.ToString("0.0"),
                flags.Count == 0 ? "-" : string.Join("・", flags)
            }, new[] { Color.white, Color.white, Color.white, result, r.delta > 0 ? GoodColor : r.delta < 0 ? MajorColor : Color.white, Color.white, Color.white, Color.white, Color.white, Faint },
            21, new Color(1f, 1f, 1f, 0.06f), () => OpenReviewed(r.game.file, r.index));
        }
        ReportText("押すと、その局の牌譜がはじめから開きます", new Vector2(-560f, -452f), new Vector2(800f, 34f), 21, Faint);
        ReportPager(-455f, gamePage, perPage, list.Count, p => gamePage = p);
    }
}
