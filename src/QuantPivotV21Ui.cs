using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;

namespace QuantPivot
{
    partial class MainForm
    {
        // v2.1 news/intel state
        IntelSnapshot intel = new IntelSnapshot();
        Thread newsWorker;
        readonly AutoResetEvent newsWake = new AutoResetEvent(false);
        volatile bool newsForce;
        volatile bool newsRefreshing;
        string newsFilter = "all";
        int newsPage = 0;
        const int NewsPageSize = 8;

        void StartNewsWorker()
        {
            if (newsWorker != null) return;
            newsWorker = new Thread(NewsLoop);
            newsWorker.IsBackground = true;
            newsWorker.Start();
        }

        void NewsLoop()
        {
            while (!closing)
            {
                try
                {
                    bool force = newsForce;
                    newsForce = false;
                    newsRefreshing = true;
                    AppConfig cfg = ConfigStore.Load();
                    IntelContext ctx = IntelContextBuilder.Build();
                    IntelSnapshot s = NewsCenter.RefreshAll(cfg, ctx, force);
                    try { s.Tushare = TushareStore.RefreshIfDue(ctx.StockCodes, false); } catch { }
                    if (closing) break;
                    try
                    {
                        BeginInvoke((Action)delegate
                        {
                            if (closing) return;
                            intel = s;
                            newsRefreshing = false;
                            Invalidate();
                        });
                    }
                    catch { }
                }
                catch
                {
                    try { BeginInvoke((Action)delegate { newsRefreshing = false; Invalidate(); }); } catch { }
                }
                if (closing) break;
                newsWake.WaitOne(NextNewsInterval());
            }
        }

        int NextNewsInterval()
        {
            DateTime now = DateTime.Now;
            bool weekday = now.DayOfWeek != DayOfWeek.Saturday && now.DayOfWeek != DayOfWeek.Sunday;
            TimeSpan t = now.TimeOfDay;
            if (weekday && t >= new TimeSpan(9, 14, 0) && t <= new TimeSpan(9, 31, 0)) return 60000;
            if (weekday && t >= new TimeSpan(9, 10, 0) && t <= new TimeSpan(15, 5, 0)) return 180000;
            return 600000;
        }

        void OnNewsPageOpened()
        {
            if (closing || newsWorker == null) return;
            if (newsRefreshing) return;
            if (intel == null || intel.builtAt == DateTime.MinValue || (DateTime.Now - intel.builtAt).TotalSeconds > 60)
                newsWake.Set();
        }

        void RequestNewsRefresh()
        {
            newsForce = true;
            if (newsWorker != null) newsWake.Set();
        }

        void AfterTushareChange()
        {
            intel.Tushare = TushareStore.LoadStatus();
            RequestNewsRefresh();
            Invalidate();
        }

        // ======================= news page =======================

        static string ModuleLabel(string mod)
        {
            if (mod == "ann") return "公告";
            if (mod == "news") return "快讯";
            if (mod == "policy") return "政策";
            if (mod == "report") return "研报";
            if (mod == "qa") return "问答";
            return "资讯";
        }

        static Color ModuleColor(Palette p, string mod)
        {
            if (mod == "news") return p.live;
            if (mod == "policy") return p.warn;
            if (mod == "report") return p.accent;
            if (mod == "qa") return p.ink2;
            return p.accent;
        }

        static Color ModuleBg(Palette p, string mod)
        {
            if (mod == "news") return p.liveSoft;
            if (mod == "policy") return p.warnSoft;
            if (mod == "ann" || mod == "report") return p.accentSoft;
            return p.soft;
        }

        List<NewsItem> FilteredNews()
        {
            if (intel == null) return new List<NewsItem>();
            if (newsFilter == "all") return intel.Items;
            ModuleCache m = intel.GetModule(newsFilter);
            List<NewsItem> list = new List<NewsItem>();
            if (m.items != null) foreach (NewsItem it in m.items) if (it != null) list.Add(it);
            list.Sort(delegate(NewsItem a, NewsItem b) { return b.ts.CompareTo(a.ts); });
            return list;
        }

        static string FmtShares(double shares)
        {
            if (double.IsNaN(shares) || shares <= 0) return "—";
            if (shares >= 1e8) return (shares / 1e8).ToString("F2", CultureInfo.InvariantCulture) + "亿";
            return (shares / 1e4).ToString("F0", CultureInfo.InvariantCulture) + "万";
        }

        static string FmtMvYi(double yi)
        {
            if (double.IsNaN(yi) || yi <= 0) return "—";
            if (yi >= 10000) return (yi / 10000.0).ToString("F2", CultureInfo.InvariantCulture) + "万亿";
            return yi.ToString("N0", CultureInfo.InvariantCulture) + "亿";
        }

        static bool IsAuctionTime(DateTime now)
        {
            if (now.DayOfWeek == DayOfWeek.Saturday || now.DayOfWeek == DayOfWeek.Sunday) return false;
            return now.TimeOfDay >= new TimeSpan(9, 15, 0) && now.TimeOfDay <= new TimeSpan(9, 25, 0);
        }

        float DrawNews(Graphics g, Palette p, float cx, float cy, float cw, float ch)
        {
            float gap = 14f;
            float leftW = (float)Math.Floor(cw * 0.62f);
            if (leftW < 470f) leftW = Math.Min(cw, 470f);
            if (leftW > 760f) leftW = 760f;
            float rightW = Math.Max(250f, cw - leftW - gap);
            leftW = cw - rightW - gap;
            float totalH = 710f;
            DrawNewsListCard(g, p, cx, cy, leftW, totalH);

            float rx = cx + leftW + gap;
            float ry = cy;
            float yH = 150f, aH = 248f, iH = 288f, rgap = 12f;
            DrawYieldCard(g, p, rx, ry, rightW, yH);
            ry += yH + rgap;
            DrawAuctionCard(g, p, rx, ry, rightW, aH);
            ry += aH + rgap;
            DrawIopvCard(g, p, rx, ry, rightW, iH);
            return Math.Max(cy + totalH, ry + iH);
        }

        void DrawNewsListCard(Graphics g, Palette p, float x, float y, float w, float h)
        {
            DrawKit.Card(g, p, x, y, w, h);
            DrawKit.Left(g, "资讯中心", f15b, p.ink, x + 18, y + 12, 120, 24, false);
            List<NewsItem> all = FilteredNews();
            float px = x + 18 + DrawKit.Measure(g, "资讯中心", f15b) + 8;
            DrawPill(g, p, all.Count.ToString(CultureInfo.InvariantCulture), p.muted, p.soft, px, y + 15, 22);

            DrawBtn(g, p, "刷新资讯", x + w - 18 - 76, y + 11, 76, 26, "ghost", "news_refresh", "");
            string upd = intel != null && intel.builtAt.Year > 1 ? "更新 " + intel.builtAt.ToString("HH:mm", CultureInfo.InvariantCulture) : "等待首次刷新";
            if (newsRefreshing) upd = "刷新中…";
            DrawKit.Right(g, upd, f11, p.muted, x + w - 18 - 76 - 8 - 150, y + 14, 150, 20, true);

            string[] keys = { "all", "ann", "news", "policy", "report", "qa" };
            string[] labels = { "全部", "公告", "快讯", "政策·央行", "研报", "董秘问答" };
            float chipX = x + 18f, chipY = y + 46f;
            for (int i = 0; i < keys.Length; i++)
            {
                float cw = DrawKit.Measure(g, labels[i], f12b) + 22f;
                RectangleF cr = new RectangleF(chipX, chipY, cw, 26f);
                bool sel = newsFilter == keys[i];
                if (sel) DrawKit.FillRound(g, cr, 13, p.accentSoft);
                else if (hoverKey == ("news_filter|" + keys[i])) DrawKit.FillRound(g, cr, 13, p.soft);
                DrawKit.Center(g, labels[i], sel ? f12b : f12, sel ? p.accent : p.ink2, cr.X, cr.Y, cw, 26, false);
                AddHit(cr.X, cr.Y, cw, 26, "news_filter", keys[i]);
                chipX += cw + 8f;
            }
            DrawKit.HLine(g, p.line, x + 18, y + 82, x + w - 18);

            float listY = y + 90f;
            int pages = Math.Max(1, (int)Math.Ceiling(all.Count / (double)NewsPageSize));
            if (newsPage >= pages) newsPage = pages - 1;
            if (newsPage < 0) newsPage = 0;

            if (all.Count == 0)
            {
                DrawKit.Center(g, newsRefreshing ? "正在拉取公开资讯…" : "暂无资讯", f14b, p.ink2, x, listY + 180, w, 28, false);
                DrawKit.Center(g, "后台会自动拉取公告、快讯、政策央行、研报与互动易问答", f12, p.muted, x, listY + 214, w, 24, false);
            }
            else
            {
                int start = newsPage * NewsPageSize;
                for (int i = 0; i < NewsPageSize; i++)
                {
                    int idx = start + i;
                    if (idx >= all.Count) break;
                    NewsItem it = all[idx];
                    float iy = listY + i * 72f;
                    RectangleF rr = new RectangleF(x + 10, iy, w - 20, 70);
                    string hk = "news_open|" + it.id;
                    if (hoverKey == hk) DrawKit.FillRound(g, rr, 10, p.soft);
                    Color mc = ModuleColor(p, it.module);
                    float pw = DrawPill(g, p, ModuleLabel(it.module), mc, ModuleBg(p, it.module), x + 20, iy + 8, 18);
                    float relX = x + 20 + pw + 8;
                    if (!string.IsNullOrEmpty(it.related))
                    {
                        float maxRelW = x + w - 20 - 116 - relX;
                        if (maxRelW > 36) DrawKit.Left(g, "相关 " + it.related, f11, mc, relX, iy + 6, maxRelW, 20, true);
                    }
                    DrawKit.Right(g, it.time, f11, p.muted, x + w - 20 - 110, iy + 6, 110, 20, true);
                    DrawKit.Left(g, it.title, f13b, p.ink, x + 20, iy + 28, w - 40, 22, true);
                    string sm = (it.summary ?? "").Replace("\r", " ").Replace("\n", " ");
                    DrawKit.Left(g, sm, f11, p.muted, x + 20, iy + 50, w - 40, 18, true);
                    if (!string.IsNullOrEmpty(it.url)) AddHit(rr.X, rr.Y, rr.Width, rr.Height, "news_open", it.id);
                    if (i < NewsPageSize - 1) DrawKit.HLine(g, p.line, x + 20, iy + 70, x + w - 20);
                }
            }

            float fy = y + h - 40f;
            DrawBtn(g, p, "上一页", x + 18, fy, 58, 26, "ghost", "news_page", "prev");
            DrawBtn(g, p, "下一页", x + 84, fy, 58, 26, "ghost", "news_page", "next");
            DrawKit.Left(g, "第 " + (newsPage + 1) + " / " + pages + " 页", f11, p.muted, x + 152, fy + 2, 110, 22, false);
            DrawKit.Right(g, "点击条目在浏览器打开原文", f11, p.muted, x + w - 18 - 190, fy + 2, 190, 22, true);
        }

        void DrawYieldCard(Graphics g, Palette p, float x, float y, float w, float h)
        {
            DrawKit.Card(g, p, x, y, w, h);
            YieldCache yc = intel != null ? intel.Yield : new YieldCache();
            DrawKit.Left(g, "国债收益率", f15b, p.ink, x + 16, y + 10, 110, 24, false);
            DrawKit.Right(g, !string.IsNullOrEmpty(yc.date) ? yc.date : "中债", f11, p.muted, x + w - 150, y + 12, 134, 20, true);
            if (!yc.HasData)
            {
                string msg = "暂无数据" + (string.IsNullOrEmpty(yc.message) ? "" : "：" + yc.message);
                DrawKit.Center(g, msg, f12, p.muted, x + 8, y + 56, w - 16, 44, false);
                return;
            }
            double[] vals = { yc.y2, yc.y5, yc.y10, yc.y30 };
            string[] names = { "2年", "5年", "10年", "30年" };
            float inner = w - 32f, cgap = 8f;
            float cellW = (inner - cgap) / 2f;
            for (int i = 0; i < 4; i++)
            {
                float cxp = x + 16 + (i % 2) * (cellW + cgap);
                float cyp = y + 36 + (i / 2) * 36f;
                DrawKit.Left(g, names[i], f11, p.muted, cxp, cyp, 36, 20, false);
                string vt = Ok(vals[i]) ? vals[i].ToString("F2", CultureInfo.InvariantCulture) + "%" : "—";
                DrawKit.Right(g, vt, f16b, i == 2 ? p.accent : p.ink, cxp + cellW - 80, cyp - 3, 80, 24, false);
            }
            string sp = "10Y−2Y " + (Ok(yc.spread) ? yc.spread.ToString("F2", CultureInfo.InvariantCulture) + " pct" : "—");
            if (!yc.ok) sp += " · 缓存/刷新失败";
            DrawKit.Left(g, sp, f11, yc.ok ? p.muted : p.warn, x + 16, y + 116, w - 32, 18, true);
            string foot = !yc.ok && !string.IsNullOrEmpty(yc.message) ? "刷新失败：" + yc.message : "中债国债收益率曲线 · 东方财富";
            DrawKit.Left(g, foot, f10, p.muted, x + 16, y + 132, w - 32, 14, true);
        }

        void DrawAuctionCard(Graphics g, Palette p, float x, float y, float w, float h)
        {
            DrawKit.Card(g, p, x, y, w, h);
            DateTime now = DateTime.Now;
            bool auction = IsAuctionTime(now);
            DrawKit.Left(g, "集合竞价 / 盘前股本", f15b, p.ink, x + 16, y + 10, w - 100, 24, false);
            string pill = auction ? "竞价时段" : "开盘/股本";
            float pw = PillWidth(g, pill);
            DrawPill(g, p, pill, auction ? p.live : p.muted, auction ? p.liveSoft : p.soft, x + w - 16 - pw, y + 12, 20);

            List<StockExtra> stocks = intel != null && intel.Stocks != null ? intel.Stocks : new List<StockExtra>();
            if (stocks.Count == 0)
            {
                string msg = "暂无股票快照";
                ExtrasCache ex = intel != null ? intel.Extras : null;
                if (ex != null && !ex.ok && !string.IsNullOrEmpty(ex.message)) msg = "刷新失败：" + ex.message;
                DrawKit.Center(g, msg, f12, p.muted, x + 10, y + 80, w - 20, 44, false);
                return;
            }
            float inner = w - 32f;
            float c0 = inner * 0.21f, c1 = inner * 0.36f, c2 = inner * 0.20f, c3 = inner - c0 - c1 - c2;
            float x0 = x + 16, x1 = x0 + c0, x2 = x1 + c1, x3 = x2 + c2;
            float hy = y + 44f;
            DrawKit.Left(g, "股票", f11, p.muted, x0, hy, c0, 16, false);
            DrawKit.Left(g, auction ? "竞价/涨跌" : "开盘/涨跌", f11, p.muted, x1, hy, c1, 16, false);
            DrawKit.Right(g, "总股本", f11, p.muted, x2, hy, c2, 16, false);
            DrawKit.Right(g, "总市值", f11, p.muted, x3, hy, c3, 16, false);
            DrawKit.HLine(g, p.line, x + 16, y + 62, x + w - 16);

            int show = Math.Min(5, stocks.Count);
            for (int i = 0; i < show; i++)
            {
                StockExtra e = stocks[i];
                float ry = y + 68 + i * 31f;
                DrawKit.Left(g, e.name, f12b, p.ink, x0, ry + 3, c0 - 4, 20, true);
                double px = auction ? e.price : (Ok(e.open) && e.open > 0 ? e.open : e.price);
                double basePx = e.prevClose;
                double pp = double.NaN;
                if (Ok(px) && px > 0 && Ok(basePx) && basePx > 0) pp = (px / basePx - 1.0) * 100.0;
                if (double.IsNaN(pp)) pp = e.pct;
                float priceW = c1 * 0.50f - 2f;
                DrawKit.Left(g, Ok(px) && px > 0 ? px.ToString("F2", CultureInfo.InvariantCulture) : "—", f12b, p.ink, x1, ry + 3, priceW, 20, false);
                DrawKit.Left(g, PctText(pp), f11, UpDownColor(p, pp), x1 + priceW + 3f, ry + 5, Math.Max(30, c1 - priceW - 3f), 18, false);
                DrawKit.Right(g, FmtShares(e.totalShares), f11, p.ink2, x2, ry + 5, c2, 18, false);
                DrawKit.Right(g, FmtMvYi(e.totalMv), f11, p.ink2, x3, ry + 5, c3, 18, false);
            }
            string note = auction ? "09:15–09:25 集合竞价快照" : "非竞价时段 · 最近开盘/股本快照";
            if (intel != null && intel.Extras != null && !intel.Extras.ok) note = "行情刷新失败，显示缓存 · " + intel.Extras.updatedAt;
            else if (stocks.Count > 0 && !string.IsNullOrEmpty(stocks[0].quoteTime)) note += " · " + stocks[0].quoteTime;
            DrawKit.Left(g, note, f10, p.muted, x + 16, y + h - 24, w - 32, 16, true);
        }

        void DrawIopvCard(Graphics g, Palette p, float x, float y, float w, float h)
        {
            DrawKit.Card(g, p, x, y, w, h);
            DrawKit.Left(g, "ETF 估值 IOPV", f15b, p.ink, x + 16, y + 10, w - 110, 24, false);
            DrawKit.Right(g, "现价 · IOPV · 溢价", f11, p.muted, x + w - 156, y + 12, 140, 20, true);
            List<StockExtra> etfs = intel != null && intel.Etfs != null ? intel.Etfs : new List<StockExtra>();
            if (etfs.Count == 0)
            {
                string msg = "暂无 ETF 估值";
                ExtrasCache ex = intel != null ? intel.Extras : null;
                if (ex != null && !ex.ok && !string.IsNullOrEmpty(ex.message)) msg = "刷新失败：" + ex.message;
                DrawKit.Center(g, msg, f12, p.muted, x + 10, y + 100, w - 20, 44, false);
                return;
            }
            float inner = w - 32f;
            float c0 = inner * 0.40f, c1 = inner * 0.18f, c2 = inner * 0.20f, c3 = inner - c0 - c1 - c2;
            float x0 = x + 16, x1 = x0 + c0, x2 = x1 + c1, x3 = x2 + c2;
            float hy = y + 44f;
            DrawKit.Left(g, "ETF", f11, p.muted, x0, hy, c0, 16, false);
            DrawKit.Right(g, "现价", f11, p.muted, x1, hy, c1, 16, false);
            DrawKit.Right(g, "IOPV", f11, p.muted, x2, hy, c2, 16, false);
            DrawKit.Right(g, "溢价", f11, p.muted, x3, hy, c3, 16, false);
            DrawKit.HLine(g, p.line, x + 16, y + 62, x + w - 16);
            int show = Math.Min(7, etfs.Count);
            for (int i = 0; i < show; i++)
            {
                StockExtra e = etfs[i];
                float ry = y + 68 + i * 28f;
                DrawKit.Left(g, e.name, f12, p.ink, x0, ry + 3, c0 - 4, 20, true);
                DrawKit.Right(g, Ok(e.price) && e.price > 0 ? e.price.ToString("F3", CultureInfo.InvariantCulture) : "—", f12b, p.ink, x1, ry + 3, c1, 20, false);
                DrawKit.Right(g, Ok(e.iopv) && e.iopv > 0 ? e.iopv.ToString("F4", CultureInfo.InvariantCulture) : "—", f12, p.ink2, x2, ry + 3, c2, 20, false);
                DrawKit.Right(g, PctText(e.iopvPct), f12b, UpDownColor(p, e.iopvPct), x3, ry + 3, c3, 20, false);
            }
            string foot = "腾讯实时估值";
            if (!string.IsNullOrEmpty(etfs[0].quoteTime)) foot += " · " + etfs[0].quoteTime;
            if (intel != null && intel.Extras != null && !intel.Extras.ok) foot = "刷新失败，显示缓存 · " + intel.Extras.updatedAt;
            DrawKit.Left(g, foot, f10, p.muted, x + 16, y + h - 22, w - 32, 16, true);
        }

        // ======================= overview message card =======================

        List<NewsItem> PickOverviewItems(IntelSnapshot s)
        {
            List<NewsItem> picks = new List<NewsItem>();
            if (s == null || s.Items == null) return picks;
            HashSet<string> used = new HashSet<string>();
            string[] mods = { "ann", "news", "report", "policy", "qa" };
            foreach (string mod in mods)
            {
                if (picks.Count >= 3) break;
                ModuleCache m = s.GetModule(mod);
                if (m.items == null || m.items.Count == 0) continue;
                NewsItem pick = null;
                foreach (NewsItem it in m.items) { if (it != null && !string.IsNullOrEmpty(it.related) && used.Add(mod + "|" + it.id)) { pick = it; break; } }
                if (pick == null)
                {
                    foreach (NewsItem it in m.items)
                    {
                        if (it == null) continue;
                        if (used.Add(mod + "|" + (it.id ?? it.title))) { pick = it; break; }
                    }
                }
                if (pick != null) picks.Add(pick);
            }
            foreach (NewsItem it in s.Items)
            {
                if (it == null) continue;
                if (used.Add("item|" + it.id)) picks.Add(it);
                if (picks.Count >= 3) break;
            }
            return picks;
        }

        float DrawOverviewMessage(Graphics g, Palette p, float x, float y, float w)
        {
            float h = 128f;
            DrawKit.Card(g, p, x, y, w, h);
            DrawKit.Left(g, "消息面", f15b, p.ink, x + 18, y + 9, 70, 24, false);
            int bias = config.newsBias;
            string biasTxt = "偏置 " + (bias > 0 ? "+" : "") + bias.ToString(CultureInfo.InvariantCulture);
            Color bc = bias > 0 ? p.rise : (bias < 0 ? p.fall : p.muted);
            float bw = PillWidth(g, biasTxt);
            DrawPill(g, p, biasTxt, bc, p.soft, x + 18 + 58, y + 11, 20);
            DrawKit.Left(g, "手动偏置仅用于打分参考，不预测涨跌", f11, p.muted, x + 18 + 58 + bw + 10, y + 11, Math.Max(100, w - 380), 20, true);
            DrawBtn(g, p, "查看资讯 →", x + w - 18 - 96, y + 8, 96, 26, "soft", "goto", "news");

            float leftW = (w - 36f) * 0.66f;
            List<NewsItem> picks = PickOverviewItems(intel);
            if (picks.Count == 0)
            {
                DrawKit.Left(g, newsRefreshing ? "正在拉取公开资讯…" : "资讯尚未加载：点击「查看资讯」或右上角刷新", f12, p.muted, x + 18, y + 52, leftW, 22, true);
            }
            else
            {
                for (int i = 0; i < picks.Count && i < 3; i++)
                {
                    NewsItem it = picks[i];
                    float iy = y + 38 + i * 28f;
                    RectangleF rr = new RectangleF(x + 10, iy, leftW, 26);
                    string hk = "news_open|" + it.id;
                    if (hoverKey == hk) DrawKit.FillRound(g, rr, 8, p.soft);
                    float pw = DrawPill(g, p, ModuleLabel(it.module), ModuleColor(p, it.module), ModuleBg(p, it.module), x + 18, iy + 5, 16);
                    DrawKit.Left(g, it.time, f11, p.muted, x + 18 + pw + 8, iy + 4, 78, 18, false);
                    DrawKit.Left(g, it.title, f12b, p.ink, x + 18 + pw + 8 + 76, iy + 3, Math.Max(120, leftW - pw - 110), 20, true);
                    if (!string.IsNullOrEmpty(it.url)) AddHit(rr.X, rr.Y, rr.Width, rr.Height, "news_open", it.id);
                }
            }

            float rx = x + 18 + leftW + 16;
            float rw = x + w - 18 - rx;
            DrawKit.Left(g, "模块覆盖", f11, p.muted, rx, y + 36, rw, 16, false);
            if (intel != null)
            {
                string l1 = "公告 " + intel.GetModule("ann").items.Count + " · 快讯 " + intel.GetModule("news").items.Count + " · 政策 " + intel.GetModule("policy").items.Count;
                string l2 = "研报 " + intel.GetModule("report").items.Count + " · 问答 " + intel.GetModule("qa").items.Count;
                DrawKit.Left(g, l1, f11, p.ink2, rx, y + 54, rw, 18, true);
                DrawKit.Left(g, l2, f11, p.ink2, rx, y + 72, rw, 18, true);
                string upd = intel.builtAt.Year > 1 ? "更新 " + intel.builtAt.ToString("HH:mm", CultureInfo.InvariantCulture) : "未刷新";
                TushareStatus ts = intel.Tushare ?? TushareStore.LoadStatus();
                string tsTxt = "Tushare " + (!ts.configured ? "未配置" : (ts.ok ? "正常" : "待恢复"));
                DrawKit.Left(g, upd + " · " + tsTxt, f11, p.muted, rx, y + 91, rw, 16, true);
                string bad = "";
                string[] mods = { "ann", "news", "policy", "report", "qa" };
                foreach (string mod in mods)
                {
                    ModuleCache m = intel.GetModule(mod);
                    if (!m.ok && m.items.Count > 0) { bad = "部分模块用缓存：" + ModuleLabel(mod); break; }
                }
                if (bad.Length == 0) bad = "仅做公开事实摘录，不生成买卖预测";
                DrawKit.Left(g, bad, f11, bad.IndexOf("缓存") >= 0 ? p.warn : p.muted, rx, y + 109, rw, 16, true);
            }
            return y + h;
        }

        string TushareBrief()
        {
            TushareStatus ts = intel != null ? intel.Tushare : TushareStore.LoadStatus();
            string state = ts.ok ? ("正常 · " + ts.rows + " 行") : (ts.configured ? (string.IsNullOrEmpty(ts.updatedAt) ? "待测试" : "待恢复") : "未启用");
            return TushareKeyStore.GetSource() + " · " + state;
        }

        bool OpenNewsById(string id)
        {
            if (intel == null || intel.Items == null) return false;
            foreach (NewsItem it in intel.Items)
            {
                if (it == null || it.id != id) continue;
                if (string.IsNullOrEmpty(it.url) || !it.url.StartsWith("http")) return false;
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = it.url;
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                    return true;
                }
                catch { return false; }
            }
            return false;
        }
    }
}
