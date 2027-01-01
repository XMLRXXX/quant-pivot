using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace QuantPivot
{
    // ======================= v2.3 limit-up / limit-down pool =======================

    class LimitStock
    {
        public string code = "", name = "", industry = "", firstTime = "", lastTime = "";
        public double price, pct, fund; // fund 封单额（亿元）
        public int boards = 1, broken = 0;
    }

    class LimitPoolData
    {
        public bool ok;
        public string error = "";
        public string date = "", source = "";
        public double zt = double.NaN, dt = double.NaN;
        public List<LimitStock> up = new List<LimitStock>();
        public List<LimitStock> down = new List<LimitStock>();
        public int[] dist = new int[23]; // -11 .. +11
        public bool hasDist;
    }

    static class LimitPoolService
    {
        static readonly Dictionary<string, LimitPoolData> cache = new Dictionary<string, LimitPoolData>();
        static readonly Dictionary<string, DateTime> cacheAt = new Dictionary<string, DateTime>();
        static readonly object sync = new object();
        const string Base = "https://push2ex.eastmoney.com/getTopic";
        const string Query = "?ut=7eea3edcaed734bea9cbfc24409ed989&dpt=wz.ztzt";

        public static LimitPoolData Fetch(string date, bool force)
        {
            date = NormalizeDate(date);
            lock (sync)
            {
                LimitPoolData c;
                DateTime at;
                if (!force && cache.TryGetValue(date, out c) && cacheAt.TryGetValue(date, out at) && (DateTime.Now - at).TotalSeconds < 90)
                    return c;
            }
            string dp = date.Replace("-", "");
            string ztJson = null, dtJson = null, fbJson = null;
            try { ztJson = FetchText(Base + "ZTPool" + Query + "&Pageindex=0&pagesize=30&sort=fbt%3Aasc&date=" + dp); } catch { }
            Thread.Sleep(70);
            try { dtJson = FetchText(Base + "DTPool" + Query + "&Pageindex=0&pagesize=30&sort=fund%3Aasc&date=" + dp); } catch { }
            Thread.Sleep(70);
            try { fbJson = FetchText(Base + "ZDFenBu" + Query + "&date=" + dp); } catch { }
            LimitPoolData d;
            try { d = Parse(date, ztJson, dtJson, fbJson); } catch (Exception ex) { d = new LimitPoolData(); d.date = date; d.error = ex.Message; }
            if (d.ok)
            {
                lock (sync) { cache[date] = d; cacheAt[date] = DateTime.Now; }
                try { SaveCache(d); } catch { }
            }
            return d;
        }

        // v4.3：涨跌停池成功抓取后落盘只读缓存，供情绪周期/监控中心离线读取
        public static string CacheDir { get { return Path.Combine(Store.DataRoot, "limit"); } }
        public static string LatestCachePath { get { return Path.Combine(CacheDir, "latest.json"); } }

        static void SaveCache(LimitPoolData d)
        {
            if (d == null || !d.ok || string.IsNullOrEmpty(d.date) || d.date.Length < 10) return;
            Directory.CreateDirectory(CacheDir);
            string json = Api.Serialize(d);
            File.WriteAllText(Path.Combine(CacheDir, d.date.Substring(0, 10) + ".json"), json, new UTF8Encoding(false));
            File.WriteAllText(LatestCachePath, json, new UTF8Encoding(false));
        }

        public static LimitPoolData LoadLatestCached()
        {
            try
            {
                if (!File.Exists(LatestCachePath)) return null;
                LimitPoolData d = Api.Deserialize<LimitPoolData>(File.ReadAllText(LatestCachePath, Encoding.UTF8));
                return d != null && d.ok ? d : null;
            }
            catch { return null; }
        }

        static string FetchText(string url)
        {
            return Api.GetText(url, Encoding.UTF8, "https://quote.eastmoney.com/");
        }

        static string NormalizeDate(string date)
        {
            if (!string.IsNullOrEmpty(date) && date.Length >= 10 && date[4] == '-' && date[7] == '-') return date.Substring(0, 10);
            try
            {
                QuoteSnapshot s = HistoryStore.LoadLatest();
                if (s != null && !string.IsNullOrEmpty(s.tradeDate) && s.tradeDate.Length >= 10) return s.tradeDate.Substring(0, 10);
            }
            catch { }
            return DateTime.Now.ToString("yyyy-MM-dd");
        }

        static double D(Dictionary<string, object> d, string k, double fallback)
        {
            if (d == null || !d.ContainsKey(k)) return fallback;
            return J.F(d, k);
        }

        static string Ft(Dictionary<string, object> d, string k)
        {
            double v = D(d, k, double.NaN);
            if (double.IsNaN(v) || v <= 0) return "—";
            int n = (int)Math.Round(v);
            string s = n.ToString("000000", CultureInfo.InvariantCulture);
            if (s.Length < 6) s = s.PadLeft(6, '0');
            return s.Substring(0, 2) + ":" + s.Substring(2, 2);
        }

        static List<LimitStock> ParsePool(string json, out double total, out string err)
        {
            total = double.NaN; err = "";
            List<LimitStock> list = new List<LimitStock>();
            if (string.IsNullOrEmpty(json)) { err = "无返回"; return list; }
            Dictionary<string, object> root = Api.ParseJson(json);
            Dictionary<string, object> data = J.D(root == null ? null : root["data"]);
            if (data == null) { err = "数据结构异常"; return list; }
            total = J.F(data, "tc");
            IList pool = J.L(data["pool"]);
            if (pool == null) return list;
            foreach (object o in pool)
            {
                Dictionary<string, object> d = J.D(o);
                if (d == null) continue;
                LimitStock x = new LimitStock();
                x.code = J.FS(d, "c"); x.name = J.FS(d, "n");
                double p = D(d, "p", double.NaN);
                x.price = double.IsNaN(p) ? double.NaN : p / 1000.0;
                x.pct = D(d, "zdp", double.NaN);
                x.boards = (int)Math.Round(D(d, "lbc", 1));
                x.broken = (int)Math.Round(D(d, "zbc", 0));
                x.firstTime = Ft(d, "fbt"); x.lastTime = Ft(d, "lbt");
                x.industry = J.FS(d, "hybk");
                double fund = D(d, "fund", double.NaN);
                x.fund = double.IsNaN(fund) ? double.NaN : fund / 1e8;
                list.Add(x);
            }
            return list;
        }

        public static LimitPoolData Parse(string date, string ztJson, string dtJson, string fbJson)
        {
            LimitPoolData r = new LimitPoolData();
            r.date = date; r.source = "东财 push2ex";
            string e1, e2;
            r.up = ParsePool(ztJson, out r.zt, out e1);
            r.down = ParsePool(dtJson, out r.dt, out e2);
            if (!string.IsNullOrEmpty(fbJson))
            {
                try
                {
                    Dictionary<string, object> root = Api.ParseJson(fbJson);
                    Dictionary<string, object> data = J.D(root == null ? null : root["data"]);
                    IList arr = data == null ? null : J.L(data["fenbu"]);
                    if (arr != null)
                    {
                        foreach (object o in arr)
                        {
                            Dictionary<string, object> d = J.D(o);
                            if (d == null) continue;
                            foreach (KeyValuePair<string, object> kv in d)
                            {
                                int k;
                                if (!int.TryParse(kv.Key, out k) || k < -11 || k > 11) continue;
                                int cnt = (int)Math.Round(D(d, kv.Key, 0));
                                r.dist[k + 11] = cnt;
                                r.hasDist = true;
                            }
                        }
                    }
                }
                catch { }
            }
            r.ok = r.up.Count > 0 || r.down.Count > 0 || r.hasDist;
            if (!r.ok) r.error = "接口暂无数据（" + (e1 + "/" + e2).Trim('/') + "）";
            return r;
        }

        public static string DumpText(string date, bool force)
        {
            LimitPoolData d = Fetch(date, force);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("涨停/跌停池 " + d.date + " · 来源 " + d.source + " · ok=" + d.ok);
            sb.AppendLine("涨停 " + (double.IsNaN(d.zt) ? d.up.Count.ToString() : d.zt.ToString("F0", CultureInfo.InvariantCulture))
                + " · 跌停 " + (double.IsNaN(d.dt) ? d.down.Count.ToString() : d.dt.ToString("F0", CultureInfo.InvariantCulture)));
            if (!string.IsNullOrEmpty(d.error)) sb.AppendLine("说明：" + d.error);
            sb.AppendLine("-- 涨停池（前 " + Math.Min(12, d.up.Count) + " / 共 " + d.up.Count + " 条） --");
            for (int i = 0; i < d.up.Count && i < 12; i++)
            {
                LimitStock x = d.up[i];
                sb.AppendLine("  " + x.code + " " + x.name + " " + x.price.ToString("F2", CultureInfo.InvariantCulture) + " " + x.pct.ToString("F2", CultureInfo.InvariantCulture) + "% 连板" + x.boards + " 封单" + (double.IsNaN(x.fund) ? "—" : x.fund.ToString("F2", CultureInfo.InvariantCulture) + "亿") + " 首封" + x.firstTime + " " + x.industry);
            }
            sb.AppendLine("-- 跌停池（前 " + Math.Min(12, d.down.Count) + " / 共 " + d.down.Count + " 条） --");
            for (int i = 0; i < d.down.Count && i < 12; i++)
            {
                LimitStock x = d.down[i];
                sb.AppendLine("  " + x.code + " " + x.name + " " + x.price.ToString("F2", CultureInfo.InvariantCulture) + " " + x.pct.ToString("F2", CultureInfo.InvariantCulture) + "% 封单" + (double.IsNaN(x.fund) ? "—" : x.fund.ToString("F2", CultureInfo.InvariantCulture) + "亿") + " " + x.industry);
            }
            if (d.hasDist)
            {
                sb.Append("-- 涨跌分布 --\n  ");
                int up = 0, down = 0;
                for (int k = -11; k <= 11; k++)
                {
                    int cnt = d.dist[k + 11];
                    if (k > 0) up += cnt; else if (k < 0) down += cnt;
                    if (k == -11 || k == 11 || k == 0 || cnt > 0) sb.Append((k > 0 ? "+" : "") + k + "%:" + cnt + "  ");
                }
                sb.AppendLine();
                sb.AppendLine("  上涨 " + up + " 家 · 下跌 " + down + " 家");
            }
            return sb.ToString();
        }
    }

    // ======================= limit pool dialog (v2.4 themed / resizable) =======================

    class LimitPoolDialog : Form
    {
        LimitPoolData data;
        Palette P;
        float k;
        Panel head, footer;
        QpCardPanel card;
        QpTabStrip tabs;
        QpDataTable lvUp, lvDown;
        Panel chart;
        Label emptyLabel, headTitle, headStat, footHint;
        Button closeBtn;
        Font fHeadTitle, fHeadStat, fEmpty, fBtn, fChartTitle, fChartSub, fChartLabel, fChartNum;

        public LimitPoolDialog(LimitPoolData d, Palette pal)
        {
            data = d ?? new LimitPoolData();
            P = pal ?? UiTheme.Build(false);
            k = UiTheme.DpiScale(this);
            Text = "涨停 / 跌停池 · " + data.date;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(UiTheme.S(980, k), UiTheme.S(640, k));
            MinimumSize = new Size(UiTheme.S(900, k), UiTheme.S(520, k));
            BackColor = P.page;
            ForeColor = P.ink;
            DoubleBuffered = true;
            KeyPreview = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            fHeadTitle = UiTheme.Px(19f, FontStyle.Bold, k);
            fHeadStat = UiTheme.Px(12f, FontStyle.Regular, k);
            fEmpty = UiTheme.Px(13f, FontStyle.Regular, k);
            fBtn = UiTheme.Px(13f, FontStyle.Bold, k);
            fChartTitle = UiTheme.Px(14f, FontStyle.Bold, k);
            fChartSub = UiTheme.Px(11.5f, FontStyle.Regular, k);
            fChartLabel = UiTheme.Px(11f, FontStyle.Regular, k);
            fChartNum = UiTheme.Px(11f, FontStyle.Regular, k);

            head = new Panel();
            head.BackColor = P.card;
            head.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(P.line, 1f))
                    e.Graphics.DrawLine(pen, 0, head.Height - 1, head.Width, head.Height - 1);
            };
            Controls.Add(head);

            headTitle = new Label();
            headTitle.Text = "涨跌停池与涨跌分布";
            headTitle.Font = fHeadTitle; headTitle.ForeColor = P.ink; headTitle.BackColor = P.card;
            headTitle.AutoSize = false; headTitle.TextAlign = ContentAlignment.MiddleLeft;
            head.Controls.Add(headTitle);

            string zt = double.IsNaN(data.zt) ? data.up.Count.ToString(CultureInfo.InvariantCulture) : data.zt.ToString("F0", CultureInfo.InvariantCulture);
            string dt = double.IsNaN(data.dt) ? data.down.Count.ToString(CultureInfo.InvariantCulture) : data.dt.ToString("F0", CultureInfo.InvariantCulture);
            headStat = new Label();
            headStat.Text = "日期 " + data.date + "   ·   涨停 " + zt + " 家   ·   跌停 " + dt + " 家   ·   来源 " + data.source;
            headStat.Font = fHeadStat; headStat.ForeColor = P.muted; headStat.BackColor = P.card;
            headStat.AutoSize = false; headStat.TextAlign = ContentAlignment.MiddleLeft; headStat.AutoEllipsis = true;
            head.Controls.Add(headStat);

            tabs = new QpTabStrip(P, k);
            tabs.BackColor = P.page;
            tabs.SetLabels("涨停池 " + zt, "跌停池 " + dt, "涨跌分布");
            tabs.SelectedIndexChanged += delegate { ShowTab(); };
            Controls.Add(tabs);

            card = new QpCardPanel(P);
            Controls.Add(card);

            lvUp = BuildTable(true, data.up);
            lvDown = BuildTable(false, data.down);
            card.Controls.Add(lvUp);
            card.Controls.Add(lvDown);

            chart = new Panel();
            chart.BackColor = P.card;
            chart.Paint += delegate(object s, PaintEventArgs e) { DrawDistribution(e.Graphics, chart.ClientRectangle); };
            chart.Resize += delegate { chart.Invalidate(); };
            card.Controls.Add(chart);

            emptyLabel = new Label();
            emptyLabel.Font = fEmpty; emptyLabel.ForeColor = P.muted; emptyLabel.BackColor = P.card;
            emptyLabel.AutoSize = false; emptyLabel.TextAlign = ContentAlignment.MiddleCenter;
            card.Controls.Add(emptyLabel);
            emptyLabel.BringToFront();

            footer = new Panel();
            footer.BackColor = P.card;
            footer.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(P.line, 1f))
                    e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
            };
            Controls.Add(footer);

            footHint = new Label();
            footHint.Text = "拖动窗口边缘可调整大小 · 按 Esc 关闭";
            footHint.Font = UiTheme.Px(11.5f, FontStyle.Regular, k);
            footHint.ForeColor = P.muted; footHint.BackColor = P.card;
            footHint.AutoSize = false; footHint.TextAlign = ContentAlignment.MiddleLeft; footHint.AutoEllipsis = true;
            footer.Controls.Add(footHint);

            closeBtn = new QpButton("关闭", P, false, false);
            closeBtn.Font = fBtn;
            closeBtn.Click += delegate { Close(); };
            footer.Controls.Add(closeBtn);
            CancelButton = closeBtn;

            ShowTab();
            DoLayout();
        }

        public void SelectTab(int index)
        {
            if (tabs != null) tabs.SelectedIndex = index;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UiTheme.ApplyTitleBar(this, P.dark);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (card != null) DoLayout();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            DoLayout();
        }

        QpDataTable BuildTable(bool isUp, List<LimitStock> rows)
        {
            QpDataTable t = new QpDataTable(P, k);
            t.SetRowHeight(UiTheme.S(36, k));
            if (isUp)
            {
                t.Columns.Add(new QpTableColumn("代码", UiTheme.S(88, k), HorizontalAlignment.Left));
                t.Columns.Add(new QpTableColumn("名称", UiTheme.S(120, k), HorizontalAlignment.Left));
                t.Columns.Add(new QpTableColumn("现价", UiTheme.S(84, k), HorizontalAlignment.Right));
                t.Columns.Add(new QpTableColumn("涨跌幅", UiTheme.S(98, k), HorizontalAlignment.Right));
                t.Columns.Add(new QpTableColumn("连板", UiTheme.S(66, k), HorizontalAlignment.Right));
                t.Columns.Add(new QpTableColumn("封单(亿)", UiTheme.S(96, k), HorizontalAlignment.Right));
                t.Columns.Add(new QpTableColumn("首封", UiTheme.S(74, k), HorizontalAlignment.Center));
                t.Columns.Add(new QpTableColumn("炸板", UiTheme.S(60, k), HorizontalAlignment.Right));
                t.Columns.Add(new QpTableColumn("行业", UiTheme.S(110, k), HorizontalAlignment.Left));
            }
            else
            {
                t.Columns.Add(new QpTableColumn("代码", UiTheme.S(88, k), HorizontalAlignment.Left));
                t.Columns.Add(new QpTableColumn("名称", UiTheme.S(120, k), HorizontalAlignment.Left));
                t.Columns.Add(new QpTableColumn("现价", UiTheme.S(84, k), HorizontalAlignment.Right));
                t.Columns.Add(new QpTableColumn("涨跌幅", UiTheme.S(98, k), HorizontalAlignment.Right));
                t.Columns.Add(new QpTableColumn("封单(亿)", UiTheme.S(96, k), HorizontalAlignment.Right));
                t.Columns.Add(new QpTableColumn("开板", UiTheme.S(74, k), HorizontalAlignment.Center));
                t.Columns.Add(new QpTableColumn("行业", UiTheme.S(110, k), HorizontalAlignment.Left));
            }
            if (rows != null)
            {
                foreach (LimitStock x in rows)
                {
                    if (x == null) continue;
                    string[] cells;
                    if (isUp)
                    {
                        cells = new string[] {
                            x.code ?? "", x.name ?? "",
                            double.IsNaN(x.price) ? "—" : x.price.ToString("F2", CultureInfo.InvariantCulture),
                            double.IsNaN(x.pct) ? "—" : ((x.pct > 0 ? "+" : "") + x.pct.ToString("F2", CultureInfo.InvariantCulture) + "%"),
                            x.boards > 0 ? x.boards + "板" : "—",
                            double.IsNaN(x.fund) ? "—" : x.fund.ToString("F2", CultureInfo.InvariantCulture),
                            x.firstTime ?? "", x.broken.ToString(CultureInfo.InvariantCulture), x.industry ?? ""
                        };
                    }
                    else
                    {
                        cells = new string[] {
                            x.code ?? "", x.name ?? "",
                            double.IsNaN(x.price) ? "—" : x.price.ToString("F2", CultureInfo.InvariantCulture),
                            double.IsNaN(x.pct) ? "—" : ((x.pct > 0 ? "+" : "") + x.pct.ToString("F2", CultureInfo.InvariantCulture) + "%"),
                            double.IsNaN(x.fund) ? "—" : x.fund.ToString("F2", CultureInfo.InvariantCulture),
                            x.lastTime == "—" ? "—" : (x.lastTime ?? ""), x.industry ?? ""
                        };
                    }
                    QpTableRow row = new QpTableRow();
                    row.Cells = cells; row.ForeColor = isUp ? P.rise : P.fall; row.Tag = x;
                    t.Rows.Add(row);
                }
            }
            t.UpdateScrollSize();
            return t;
        }

        void ShowTab()
        {
            int idx = tabs.SelectedIndex;
            bool showUp = idx == 0, showDown = idx == 1, showChart = idx == 2;
            lvUp.Visible = showUp;
            lvDown.Visible = showDown;
            chart.Visible = showChart;
            if (showUp || showDown)
            {
                List<LimitStock> rows = idx == 0 ? data.up : data.down;
                bool empty = rows == null || rows.Count == 0;
                emptyLabel.Visible = empty;
                if (empty)
                {
                    string msg = "暂无数据";
                    if (idx == 0 && data.up.Count == 0 && !string.IsNullOrEmpty(data.error)) msg = data.error;
                    else if (idx == 1 && data.down.Count == 0 && !string.IsNullOrEmpty(data.error)) msg = data.error;
                    emptyLabel.Text = msg;
                }
                emptyLabel.BringToFront();
            }
            else
            {
                emptyLabel.Visible = false;
                chart.Invalidate();
            }
        }

        void DoLayout()
        {
            if (head == null || card == null || tabs == null) return;
            int W = ClientSize.Width, H = ClientSize.Height;
            int pad = UiTheme.S(20, k);
            int headH = UiTheme.S(72, k);
            int footerH = UiTheme.S(60, k);
            head.Bounds = new Rectangle(0, 0, W, headH);
            footer.Bounds = new Rectangle(0, H - footerH, W, footerH);

            headTitle.Bounds = new Rectangle(pad, UiTheme.S(10, k), Math.Max(80, W - pad * 2), UiTheme.S(30, k));
            headStat.Bounds = new Rectangle(pad, UiTheme.S(40, k), Math.Max(80, W - pad * 2), UiTheme.S(22, k));

            int tabsY = headH + UiTheme.S(14, k);
            int tabsH = UiTheme.S(42, k);
            int tabsW = Math.Min(UiTheme.S(460, k), Math.Max(UiTheme.S(260, k), W - pad * 2));
            tabs.Bounds = new Rectangle(pad, tabsY, tabsW, tabsH);

            int cardY = tabsY + tabsH + UiTheme.S(10, k);
            int cardH = Math.Max(UiTheme.S(160, k), H - cardY - footerH - UiTheme.S(16, k));
            Rectangle cardRect = new Rectangle(pad, cardY, Math.Max(UiTheme.S(300, k), W - pad * 2), cardH);
            card.Bounds = cardRect;

            int inset = UiTheme.S(10, k);
            Rectangle inner = new Rectangle(inset, inset, Math.Max(40, card.Width - inset * 2), Math.Max(40, card.Height - inset * 2));
            lvUp.Bounds = inner;
            lvDown.Bounds = inner;
            chart.Bounds = new Rectangle(inset + UiTheme.S(4, k), inset, Math.Max(40, card.Width - inset * 2 - UiTheme.S(8, k)), Math.Max(40, card.Height - inset * 2));
            emptyLabel.Bounds = inner;
            LayoutColumns(lvUp, true, inner.Width);
            LayoutColumns(lvDown, false, inner.Width);
            lvUp.Invalidate();
            lvDown.Invalidate();

            int btnW = UiTheme.S(96, k), btnH = UiTheme.S(36, k);
            int by = (footerH - btnH) / 2;
            closeBtn.Bounds = new Rectangle(W - pad - btnW, by, btnW, btnH);
            footHint.Bounds = new Rectangle(pad, by, Math.Max(40, closeBtn.Left - pad * 2), btnH);
        }

        void LayoutColumns(QpDataTable lv, bool isUp, int totalWidth)
        {
            if (isUp)
            {
                int[] fixedLogical = new int[] { 88, 120, 84, 98, 66, 96, 74, 60 };
                int used = 0;
                for (int i = 0; i < fixedLogical.Length && i < lv.Columns.Count - 1; i++)
                {
                    int w = UiTheme.S(fixedLogical[i], k);
                    lv.Columns[i].Width = w; used += w;
                }
                if (lv.Columns.Count >= 9)
                    lv.Columns[8].Width = Math.Max(UiTheme.S(110, k), totalWidth - used);
            }
            else
            {
                int[] fixedLogical = new int[] { 88, 120, 84, 98, 96, 74 };
                int used = 0;
                for (int i = 0; i < fixedLogical.Length && i < lv.Columns.Count - 1; i++)
                {
                    int w = UiTheme.S(fixedLogical[i], k);
                    lv.Columns[i].Width = w; used += w;
                }
                if (lv.Columns.Count >= 7)
                    lv.Columns[6].Width = Math.Max(UiTheme.S(110, k), totalWidth - used);
            }
        }

        void DrawDistribution(Graphics g, Rectangle rect)
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(P.card);
            int ox = UiTheme.S(18, k), oy = UiTheme.S(16, k);
            if (!data.hasDist)
            {
                DrawKit.Left(g, "暂无涨跌分布数据", fChartTitle, P.muted, ox, oy, Math.Max(80, rect.Width - ox * 2), UiTheme.S(28, k), true);
                return;
            }
            int up = 0, down = 0, flat = 0, max = 1;
            for (int i = -11; i <= 11; i++)
            {
                int c = data.dist[i + 11];
                if (i > 0) up += c; else if (i < 0) down += c; else flat += c;
                if (c > max) max = c;
            }
            float summaryW = Math.Max(80, rect.Width - ox * 2);
            DrawKit.Left(g, "上涨 " + up + " 家   ·   平盘 " + flat + " 家   ·   下跌 " + down + " 家", fChartTitle, P.ink, ox, oy, summaryW, UiTheme.S(24, k), true);
            DrawKit.Left(g, "−11% 为跌停及以下，+11% 为涨停及以上；柱顶数字为家数", fChartSub, P.muted, ox, oy + UiTheme.S(26, k), summaryW, UiTheme.S(18, k), true);

            int plotLeft = UiTheme.S(28, k);
            int plotRight = rect.Width - UiTheme.S(22, k);
            int plotTop = oy + UiTheme.S(62, k);
            int plotBottom = rect.Height - UiTheme.S(42, k);
            if (plotRight - plotLeft < UiTheme.S(80, k) || plotBottom - plotTop < UiTheme.S(40, k)) return;
            Rectangle plot = new Rectangle(plotLeft, plotTop, plotRight - plotLeft, plotBottom - plotTop);

            // faint horizontal guides
            using (Pen gp = new Pen(UiTheme.A(P.ink, P.dark ? 16 : 12), 1f))
            {
                for (int i = 0; i <= 3; i++)
                {
                    int gy = plot.Top + plot.Height * i / 3;
                    g.DrawLine(gp, plot.Left, gy, plot.Right, gy);
                }
            }
            using (Pen basePen = new Pen(P.strong, 1f))
                g.DrawLine(basePen, plot.Left, plot.Bottom, plot.Right, plot.Bottom);

            float slot = plot.Width / 23f;
            float barW = Math.Max(UiTheme.S(5, k), slot * 0.58f);
            float lastLabelRight = -9999f;
            for (int i = -11; i <= 11; i++)
            {
                int c = data.dist[i + 11];
                float h = plot.Height * (float)c / max;
                if (c > 0 && h < UiTheme.S(3, k)) h = UiTheme.S(3, k);
                float x = plot.Left + (i + 11) * slot + (slot - barW) / 2f;
                float y = plot.Bottom - h;
                Color col = i > 0 ? P.rise : (i < 0 ? P.fall : P.muted);
                if (c > 0)
                {
                    using (SolidBrush b = new SolidBrush(UiTheme.A(col, P.dark ? 190 : 175)))
                    {
                        using (GraphicsPath bp = DrawKit.RoundRect(new RectangleF(x, y, barW, h), Math.Min(UiTheme.S(4, k), barW / 2f)))
                            g.FillPath(b, bp);
                    }
                    string cs = c.ToString(CultureInfo.InvariantCulture);
                    SizeF sz = g.MeasureString(cs, fChartNum);
                    float tx = x + (barW - sz.Width) / 2f;
                    float ty = Math.Max(plot.Top - sz.Height * 0.1f, y - sz.Height - UiTheme.S(2, k));
                    using (SolidBrush nb = new SolidBrush(P.ink2))
                        g.DrawString(cs, fChartNum, nb, tx, ty);
                }
                string lab = i == 11 ? "涨停" : (i == -11 ? "跌停" : (i == 0 ? "平" : (i > 0 ? "+" : "") + i + "%"));
                SizeF ls = g.MeasureString(lab, fChartLabel);
                float lx = plot.Left + (i + 11) * slot + (slot - ls.Width) / 2f;
                bool important = (i == -11 || i == -10 || i == -5 || i == 0 || i == 5 || i == 10 || i == 11);
                if (important || ls.Width + UiTheme.S(4, k) <= slot)
                {
                    if (lx > lastLabelRight + UiTheme.S(2, k) || important)
                    {
                        using (SolidBrush lb = new SolidBrush(i > 0 ? P.ink2 : P.muted))
                            g.DrawString(lab, fChartLabel, lb, lx, plot.Bottom + UiTheme.S(8, k));
                        lastLabelRight = lx + ls.Width;
                    }
                }
            }
        }
    }
}
