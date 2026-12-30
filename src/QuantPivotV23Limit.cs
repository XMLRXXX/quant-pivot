using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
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
            }
            return d;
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

    // ======================= limit pool dialog =======================

    class LimitPoolDialog : Form
    {
        LimitPoolData data;
        Color bg, card, ink, muted, line, rise, fall, soft;

        public LimitPoolDialog(LimitPoolData d, Palette pal)
        {
            data = d ?? new LimitPoolData();
            if (pal != null)
            {
                bg = pal.page; card = pal.card; ink = pal.ink; muted = pal.muted; line = pal.line; rise = pal.rise; fall = pal.fall; soft = pal.soft;
            }
            else
            {
                bg = Color.FromArgb(245, 245, 247); card = Color.White; ink = Color.FromArgb(24, 24, 27); muted = Color.FromArgb(113, 113, 122);
                line = Color.FromArgb(228, 228, 231); rise = Color.FromArgb(220, 56, 56); fall = Color.FromArgb(22, 163, 74); soft = Color.FromArgb(241, 241, 243);
            }
            Text = "涨停 / 跌停池 · " + data.date;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            ClientSize = new Size(900, 580);
            BackColor = bg;
            Font = new Font(UiTheme.FontName, 13f, FontStyle.Regular, GraphicsUnit.Pixel);

            Panel head = new Panel();
            head.Location = new Point(0, 0); head.Size = new Size(900, 54); head.BackColor = card;
            Controls.Add(head);
            Label title = new Label();
            title.Text = "涨跌停池与涨跌分布";
            title.Font = new Font(UiTheme.FontName, 16f, FontStyle.Bold, GraphicsUnit.Pixel);
            title.ForeColor = ink; title.Location = new Point(16, 10); title.Size = new Size(180, 26);
            head.Controls.Add(title);
            string zt = double.IsNaN(data.zt) ? data.up.Count.ToString(CultureInfo.InvariantCulture) : data.zt.ToString("F0", CultureInfo.InvariantCulture);
            string dt = double.IsNaN(data.dt) ? data.down.Count.ToString(CultureInfo.InvariantCulture) : data.dt.ToString("F0", CultureInfo.InvariantCulture);
            Label stat = new Label();
            stat.Text = "日期 " + data.date + "  ·  涨停 " + zt + " 家  ·  跌停 " + dt + " 家  ·  来源 " + data.source;
            stat.Font = new Font(UiTheme.FontName, 12f, FontStyle.Regular, GraphicsUnit.Pixel);
            stat.ForeColor = muted; stat.Location = new Point(206, 15); stat.Size = new Size(680, 22); stat.TextAlign = ContentAlignment.MiddleLeft;
            head.Controls.Add(stat);

            TabControl tabs = new TabControl();
            tabs.Location = new Point(12, 62); tabs.Size = new Size(876, 484);
            tabs.Font = new Font(UiTheme.FontName, 13f, FontStyle.Regular, GraphicsUnit.Pixel);
            Controls.Add(tabs);

            tabs.TabPages.Add(MakePoolTab("涨停池 " + zt, data.up, true));
            tabs.TabPages.Add(MakePoolTab("跌停池 " + dt, data.down, false));
            TabPage distPage = new TabPage("涨跌分布");
            distPage.BackColor = card;
            Panel chart = new Panel();
            chart.Dock = DockStyle.Fill;
            chart.BackColor = card;
            chart.Paint += delegate(object s, PaintEventArgs e) { DrawDistribution(e.Graphics, chart.ClientRectangle); };
            distPage.Controls.Add(chart);
            tabs.TabPages.Add(distPage);

            Button close = new Button();
            close.Text = "关闭"; close.Size = new Size(84, 28); close.Location = new Point(792, 550); close.Font = Font;
            close.Click += delegate { Close(); };
            Controls.Add(close);
            CancelButton = close;
        }

        TabPage MakePoolTab(string title, List<LimitStock> rows, bool isUp)
        {
            TabPage page = new TabPage(title);
            page.BackColor = card;
            if (rows == null || rows.Count == 0)
            {
                Label empty = new Label();
                empty.Text = string.IsNullOrEmpty(data.error) ? "暂无数据" : data.error;
                empty.Dock = DockStyle.Fill; empty.TextAlign = ContentAlignment.MiddleCenter; empty.ForeColor = muted;
                page.Controls.Add(empty);
                return page;
            }
            ListView lv = new ListView();
            lv.Dock = DockStyle.Fill;
            lv.View = View.Details;
            lv.FullRowSelect = true;
            lv.GridLines = false;
            lv.HideSelection = false;
            lv.BorderStyle = BorderStyle.None;
            lv.BackColor = card; lv.ForeColor = ink;
            lv.Font = new Font(UiTheme.FontName, 13f, FontStyle.Regular, GraphicsUnit.Pixel);
            lv.Columns.Add("代码", 74);
            lv.Columns.Add("名称", 104);
            lv.Columns.Add("现价", 72, HorizontalAlignment.Right);
            lv.Columns.Add("涨跌幅", 78, HorizontalAlignment.Right);
            if (isUp)
            {
                lv.Columns.Add("连板", 54, HorizontalAlignment.Right);
                lv.Columns.Add("封单(亿)", 76, HorizontalAlignment.Right);
                lv.Columns.Add("首封", 58, HorizontalAlignment.Center);
                lv.Columns.Add("炸板", 50, HorizontalAlignment.Right);
            }
            else
            {
                lv.Columns.Add("封单(亿)", 80, HorizontalAlignment.Right);
                lv.Columns.Add("开板", 58, HorizontalAlignment.Center);
            }
            lv.Columns.Add("行业", 180);
            foreach (LimitStock x in rows)
            {
                ListViewItem it = new ListViewItem(x.code);
                it.SubItems.Add(x.name);
                it.SubItems.Add(double.IsNaN(x.price) ? "—" : x.price.ToString("F2", CultureInfo.InvariantCulture));
                it.SubItems.Add(double.IsNaN(x.pct) ? "—" : ((x.pct > 0 ? "+" : "") + x.pct.ToString("F2", CultureInfo.InvariantCulture) + "%"));
                if (isUp)
                {
                    it.SubItems.Add(x.boards > 0 ? x.boards + "板" : "—");
                    it.SubItems.Add(double.IsNaN(x.fund) ? "—" : x.fund.ToString("F2", CultureInfo.InvariantCulture));
                    it.SubItems.Add(x.firstTime);
                    it.SubItems.Add(x.broken.ToString(CultureInfo.InvariantCulture));
                }
                else
                {
                    it.SubItems.Add(double.IsNaN(x.fund) ? "—" : x.fund.ToString("F2", CultureInfo.InvariantCulture));
                    it.SubItems.Add(x.lastTime == "—" ? "—" : x.lastTime);
                }
                it.SubItems.Add(x.industry);
                it.ForeColor = isUp ? rise : fall;
                lv.Items.Add(it);
            }
            page.Controls.Add(lv);
            return page;
        }

        void DrawDistribution(Graphics g, Rectangle rect)
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            using (Font fLabel = new Font(UiTheme.FontName, 12f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Font fNum = new Font(UiTheme.FontName, 11f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Font fHead = new Font(UiTheme.FontName, 13f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush bInk = new SolidBrush(ink))
            using (SolidBrush bMuted = new SolidBrush(muted))
            {
                if (!data.hasDist)
                {
                    g.DrawString("暂无涨跌分布数据", fHead, bMuted, new PointF(24, 24));
                    return;
                }
                int up = 0, down = 0, flat = 0, max = 1;
                for (int k = -11; k <= 11; k++)
                {
                    int c = data.dist[k + 11];
                    if (k > 0) up += c; else if (k < 0) down += c; else flat += c;
                    if (c > max) max = c;
                }
                g.DrawString("上涨 " + up + " 家 · 平盘 " + flat + " 家 · 下跌 " + down + " 家（-11% 为跌停及以下，+11% 为涨停及以上）", fHead, bInk, new PointF(20, 14));
                Rectangle plot = new Rectangle(24, 58, rect.Width - 48, rect.Height - 118);
                using (Pen pen = new Pen(line, 1f)) g.DrawLine(pen, plot.Left, plot.Bottom, plot.Right, plot.Bottom);
                float slot = plot.Width / 23f;
                float barW = Math.Max(8f, slot * 0.62f);
                for (int k = -11; k <= 11; k++)
                {
                    int c = data.dist[k + 11];
                    float h = plot.Height * (float)c / max;
                    if (c > 0 && h < 2f) h = 2f;
                    float x = plot.Left + (k + 11) * slot + (slot - barW) / 2f;
                    float y = plot.Bottom - h;
                    Color col = k > 0 ? rise : (k < 0 ? fall : muted);
                    using (SolidBrush b = new SolidBrush(col)) g.FillRectangle(b, x, y, barW, h);
                    if (c > 0)
                    {
                        string cs = c.ToString(CultureInfo.InvariantCulture);
                        SizeF sz = g.MeasureString(cs, fNum);
                        g.DrawString(cs, fNum, bMuted, x + (barW - sz.Width) / 2f, Math.Max(plot.Top - 2, y - sz.Height + 2));
                    }
                    string lab = k == 11 ? "涨停" : (k == -11 ? "跌停" : (k == 0 ? "平" : (k > 0 ? "+" : "") + k + "%"));
                    SizeF ls = g.MeasureString(lab, fLabel);
                    g.DrawString(lab, fLabel, k > 0 ? bInk : bMuted, plot.Left + (k + 11) * slot + (slot - ls.Width) / 2f, plot.Bottom + 8);
                }
            }
        }
    }
}
