using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Media;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace QuantPivot
{
    static class NativeV2
    {
        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);
    }

    static class AppV2
    {
        public static void Run(string[] args)
        {
            try { NativeV2.SetProcessDPIAware(); } catch { }
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--intel")
                {
                    string path = args.Length > i + 1 ? args[i + 1] : Path.Combine(Path.GetTempPath(), "QuantPivot.intel.txt");
                    try { NewsCli.RefreshAndDump(path); } catch (Exception ex) { try { File.WriteAllText(path, "ERROR " + ex.ToString()); } catch { } }
                    return;
                }
                if (args[i] == "--dump")
                {
                    string path = args.Length > i + 1 ? args[i + 1] : Path.Combine(Path.GetTempPath(), "QuantPivot.dump.txt");
                    try { RunDump(path); } catch (Exception ex) { try { File.WriteAllText(path, "ERROR " + ex.ToString()); } catch { } }
                    return;
                }
                if (args[i] == "--plan")
                {
                    string path = args.Length > i + 1 ? args[i + 1] : Path.Combine(Path.GetTempPath(), "QuantPivot.plan.txt");
                    try { PlanCli.Dump(path); } catch (Exception ex) { try { File.WriteAllText(path, "ERROR " + ex.ToString()); } catch { } }
                    return;
                }
                if (args[i] == "--limit")
                {
                    string path = args.Length > i + 1 ? args[i + 1] : Path.Combine(Path.GetTempPath(), "QuantPivot.limit.txt");
                    string day = args.Length > i + 2 ? args[i + 2] : "";
                    try { File.WriteAllText(path, LimitPoolService.DumpText(day, true), new UTF8Encoding(false)); } catch (Exception ex) { try { File.WriteAllText(path, "ERROR " + ex.ToString()); } catch { } }
                    return;
                }
                if (args[i] == "--uishot")
                {
                    try { RunUiShot(args, i + 1); } catch (Exception ex) { try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "QuantPivot.uishot.error.txt"), ex.ToString()); } catch { } }
                    return;
                }
                if (args[i] == "--selftest")
                {
                    string path = args.Length > i + 1 ? args[i + 1] : Path.Combine(Path.GetTempPath(), "QuantPivot.selftest.txt");
                    int rc = 0;
                    try { rc = RunSelfTest(path); } catch (Exception ex) { try { File.WriteAllText(path, "EXCEPTION " + ex.ToString()); } catch { } rc = 1; }
                    Environment.ExitCode = rc;
                    return;
                }
            }
            bool created;
            using (Mutex mutex = new Mutex(true, "Local\\QuantPivot.Window", out created))
            {
                if (!created) return;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { };
                Application.Run(new MainForm(null, true));
            }
        }

        static void RunDump(string path)
        {
            AppConfig cfg = ConfigStore.Load();
            PortfolioData data = PortfolioStore.LoadOrMigrate(cfg);
            PortfolioState st = PortfolioStore.BuildState(data);
            PortfolioStore.SyncConfig(data, cfg, st);
            ConfigStore.Save(cfg);
            PortfolioStore.Save(data);
            Collector col = new Collector();
            QuoteSnapshot s = col.Fetch(cfg);
            try { Store.SaveSnapshot(s); Store.EnsureReview(s); } catch { }
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("time=" + s.time + " tradeDate=" + s.tradeDate + " phase=" + s.phase);
            sb.AppendLine("shPrice=" + s.shPrice.ToString("F2") + " shPct=" + s.shPct.ToString("F2") + " estAmount=" + s.estAmount.ToString("F2") + " target=" + s.targetAmount);
            sb.AppendLine("up=" + s.up + " down=" + s.down + " zt=" + s.zt + " dt=" + s.dt);
            sb.AppendLine("score=" + s.scTotal + " band=" + s.band + " complete=" + s.dataComplete + " missing=" + s.dataMissing);
            sb.AppendLine("warnings=" + s.warnings);
            sb.AppendLine("thsStatus=" + s.thsStatus + " thsDetail=" + s.thsDetail);
            sb.AppendLine("source=" + s.sourceSummary);
            sb.AppendLine("portfolio active=" + st.ActiveFunds.Count + " archived=" + st.ArchivedFunds.Count + " total=" + st.TotalAmount.ToString("F2") + " profit=" + st.TotalProfit.ToString("F2"));
            sb.AppendLine("funds total=" + s.fundsTotal.ToString("F2") + " today=" + s.fundsTodayPnl.ToString("F2") + " profit=" + s.fundsProfit.ToString("F2") + " yest=" + s.fundsYesterdayPnl.ToString("F2"));
            foreach (FundRow f in s.funds)
                sb.AppendLine("  " + f.code + " " + f.name + " pct=" + f.pct.ToString("F2") + " basis=" + f.basis + " kind=" + f.quoteKind + " amount=" + f.amount.ToString("F2") + " profit=" + f.holdingProfit.ToString("F2") + " nav=" + f.nav + "@" + f.navDate);
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        static int PageIndex(string s)
        {
            if (s == "quotes" || s == "1") return 1;
            if (s == "holdings" || s == "2") return 2;
            if (s == "review" || s == "3") return 3;
            if (s == "plan" || s == "operations" || s == "4") return 4;
            if (s == "news" || s == "5") return 5;
            if (s == "settings" || s == "6") return 6;
            return 0;
        }

        static int RunSelfTest(string outPath)
        {
            StringBuilder log = new StringBuilder();
            int fails = 0;
            Action<string, bool, string> check = delegate(string name, bool ok, string detail)
            {
                if (!ok) fails++;
                log.AppendLine((ok ? "PASS " : "FAIL ") + name + (string.IsNullOrEmpty(detail) ? "" : " :: " + detail));
            };

            AppConfig cfg = ConfigStore.Load();
            check("config holdings 11", cfg.holdings.Count == 11, "count=" + cfg.holdings.Count);
            PortfolioData data = PortfolioStore.LoadOrMigrate(cfg);
            PortfolioState st = PortfolioStore.BuildState(data);
            check("portfolio migrated", st.ActiveFunds.Count == 11, "active=" + st.ActiveFunds.Count);
            check("portfolio total", Math.Abs(st.TotalAmount - 4455.13) < 0.05, "total=" + st.TotalAmount.ToString("F2"));

            PortfolioStore.AddTrade(data, "016452", "buy", 100, 0, "2026-12-31", "selftest buy");
            st = PortfolioStore.BuildState(data);
            FundPosition p = PortfolioStore.GetPosition(st, "016452");
            check("buy adds amount", p != null && Math.Abs(p.amount - 1637.77) < 0.05, "amount=" + (p == null ? -1 : p.amount));
            check("buy keeps profit", p != null && Math.Abs(p.holdingProfit + 76.43) < 0.05, "profit=" + (p == null ? 0 : p.holdingProfit));

            PortfolioStore.AddTrade(data, "016452", "sell", 200, 0, "2026-12-31", "selftest sell");
            st = PortfolioStore.BuildState(data);
            p = PortfolioStore.GetPosition(st, "016452");
            double expectProfit = -76.43 * (1437.77 / 1637.77);
            check("partial sell amount", p != null && Math.Abs(p.amount - 1437.77) < 0.05, "amount=" + (p == null ? -1 : p.amount));
            check("partial sell scales profit", p != null && Math.Abs(p.holdingProfit - expectProfit) < 0.05, "profit=" + (p == null ? 0 : p.holdingProfit) + " expect=" + expectProfit.ToString("F2"));

            TradeRecord sellAll = PortfolioStore.AddTrade(data, "016452", "sell", 1437.77, 0, "2026-12-31", "selftest sell all");
            st = PortfolioStore.BuildState(data);
            p = PortfolioStore.GetPosition(st, "016452");
            check("full sell zeroes", p != null && p.amount == 0 && Math.Abs(p.holdingProfit) < 0.001, "amount=" + (p == null ? -1 : p.amount));
            bool stillActive = false;
            foreach (PortfolioFund f in st.ActiveFunds) if (f.code == "016452") stillActive = true;
            check("full sell hides active", !stillActive && st.ActiveFunds.Count == 10, "active=" + st.ActiveFunds.Count);
            PortfolioStore.SyncConfig(data, cfg, st);
            check("sync excludes cleared", cfg.holdings.Count == 10, "cfg holdings=" + cfg.holdings.Count);

            data.trades.Remove(sellAll);
            st = PortfolioStore.BuildState(data);
            p = PortfolioStore.GetPosition(st, "016452");
            check("delete trade restores", p != null && p.amount > 1437 && st.ActiveFunds.Count == 11, "amount=" + (p == null ? -1 : p.amount));

            PortfolioStore.AddTrade(data, "016452", "calibrate", 1500, -50, "2026-12-31", "selftest calibrate");
            st = PortfolioStore.BuildState(data);
            p = PortfolioStore.GetPosition(st, "016452");
            check("calibrate sets values", p != null && Math.Abs(p.amount - 1500) < 0.001 && Math.Abs(p.holdingProfit + 50) < 0.001, "amount=" + (p == null ? -1 : p.amount));
            PortfolioStore.AddTrade(data, "016452", "dividend", 10, 0, "2026-12-31", "selftest dividend");
            st = PortfolioStore.BuildState(data);
            p = PortfolioStore.GetPosition(st, "016452");
            check("dividend adds amount", p != null && Math.Abs(p.amount - 1510) < 0.001, "amount=" + (p == null ? -1 : p.amount));

            PortfolioFund ff = PortfolioStore.FindFund(data, "016452");
            ff.archived = true;
            st = PortfolioStore.BuildState(data);
            check("archive hides active", st.ActiveFunds.Count == 10 && st.ArchivedFunds.Count == 1, "active=" + st.ActiveFunds.Count);
            ff.archived = false;

            PortfolioStore.EnsureFund(data, "999999", "测试基金", "fund");
            PortfolioFund nf = PortfolioStore.FindFund(data, "999999");
            nf.group = "测试";
            PortfolioStore.AddOpening(data, "999999", 100, 5, 1, "2026-12-31", "selftest new fund");
            st = PortfolioStore.BuildState(data);
            bool hasNew = false;
            foreach (PortfolioFund f in st.ActiveFunds) if (f.code == "999999") hasNew = true;
            check("add new fund", hasNew && st.ActiveFunds.Count == 12, "active=" + st.ActiveFunds.Count);
            PortfolioStore.SyncConfig(data, cfg, st);
            PortfolioStore.Save(data);
            PortfolioData reload = PortfolioStore.LoadOrMigrate(cfg);
            check("portfolio saved", PortfolioStore.FindFund(reload, "999999") != null, "");
            check("config sync 12", cfg.holdings.Count == 12, "count=" + cfg.holdings.Count);

            List<SearchItem> s1 = MarketQuoteService.Search("贵州茅台");
            bool hasMt = false; foreach (SearchItem it in s1) if (it.code == "600519" && it.kind == "stock") hasMt = true;
            check("search stock", hasMt, "n=" + s1.Count);
            List<SearchItem> s2 = MarketQuoteService.Search("016452");
            bool hasFund = false; foreach (SearchItem it in s2) if (it.code == "016452" && it.kind == "fund") hasFund = true;
            check("search fund", hasFund, "n=" + s2.Count);
            List<SearchItem> s3 = MarketQuoteService.Search("510300");
            bool hasEtf = false; foreach (SearchItem it in s3) if (it.code == "510300" && it.kind == "etf") hasEtf = true;
            check("search etf", hasEtf, "n=" + s3.Count);

            QuoteDetail q1 = MarketQuoteService.FetchQuote("sh", "600519", "stock");
            check("quote stock", q1.ok && q1.price > 0 && !double.IsNaN(q1.pct), "price=" + q1.price + " pct=" + q1.pct + " err=" + q1.error);
            QuoteDetail q2 = MarketQuoteService.FetchQuote("jj", "016452", "fund");
            check("quote fund", q2.ok && q2.nav > 0, "nav=" + q2.nav + " date=" + q2.navDate + " err=" + q2.error);
            QuoteDetail q3 = MarketQuoteService.FetchQuote("sh", "510300", "etf");
            check("quote etf", q3.ok && q3.price > 0, "price=" + q3.price + " err=" + q3.error);
            QuoteDetail q4 = MarketQuoteService.FetchQuote("sh", "000001", "index");
            check("quote index", q4.ok && q4.price > 1000, "price=" + q4.price + " err=" + q4.error);

            List<string> dates = HistoryStore.ListDates();
            check("history dates", dates.Count >= 1, "count=" + dates.Count + (dates.Count > 0 ? " first=" + dates[0] : ""));
            QuoteSnapshot snap = dates.Count > 0 ? HistoryStore.LoadDate(dates[0]) : null;
            check("snapshot parse", snap != null && snap.funds != null && snap.funds.Count >= 11 && snap.shPrice > 1000, snap == null ? "null" : ("funds=" + snap.funds.Count + " sh=" + snap.shPrice));
            check("snapshot tradingDay", snap != null && snap.tradingDay, snap == null ? "" : ("tradingDay=" + snap.tradingDay));
            List<HistoryPoint> pts = HistoryStore.LoadPoints();
            check("history points", pts.Count >= 1, "count=" + pts.Count);
            List<double> shs = HistoryStore.LoadRecentShSeries(20);
            check("sh series", shs.Count >= 1, "count=" + shs.Count);

            WatchStore.Save(new List<WatchItem>());
            List<WatchItem> wl = WatchStore.Load();
            check("watchlist save/load", wl != null && wl.Count == 0, "");

            try
            {
                using (NewsDialog d = new NewsDialog(cfg, null)) { }
                using (AlertDialog d = new AlertDialog(cfg, null)) { }
                using (ThsKeyDialog d = new ThsKeyDialog(cfg, null)) { }
                using (TushareKeyDialog d = new TushareKeyDialog(cfg, null)) { }
                using (FundAddDialog d = new FundAddDialog(cfg, data, null, null)) { }
                PortfolioFund tf = PortfolioStore.FindFund(data, "017141");
                using (FundTradeDialog d = new FundTradeDialog(cfg, data, "017141", "华宝有色C", "buy", 0, null)) { }
                using (FundEditDialog d = new FundEditDialog(cfg, data, tf, 400, null)) { }
                using (TradeHistoryDialog d = new TradeHistoryDialog(cfg, data, "017141", "华宝有色C", null)) { }
                using (ArchiveDialog d = new ArchiveDialog(cfg, data, null)) { }
                SearchItem si = new SearchItem(); si.code = "510300"; si.name = "沪深300ETF"; si.market = "sh"; si.kind = "etf"; si.typeLabel = "ETF";
                using (FundAddDialog d = new FundAddDialog(cfg, data, si, null)) { }
                check("dialogs init", true, "");
            }
            catch (Exception ex)
            {
                check("dialogs init", false, ex.GetType().Name + ": " + ex.Message);
            }

            // ---- v2.1 offline checks (parsers, cache, DPAPI, Tushare rows) ----
            try
            {
                string annJson = "{\"data\":{\"list\":[{\"art_code\":\"AN1\",\"title\":\"测试公告\",\"display_time\":\"2026-12-30 18:00:00:000\",\"codes\":[{\"stock_code\":\"600519\",\"short_name\":\"贵州茅台\"}],\"columns\":[{\"column_name\":\"分配方案\"}]}]}}";
                List<NewsItem> al = NewsParsers.ParseAnnouncements(annJson);
                check("v21 ann parse", al.Count == 1 && al[0].module == "ann" && al[0].url.IndexOf("600519") >= 0 && al[0].related == "贵州茅台", al.Count == 0 ? "empty" : al[0].url);

                string newsJson = "{\"data\":{\"fastNewsList\":[{\"code\":\"N1\",\"title\":\"测试快讯\",\"summary\":\"【测试快讯】摘要正文\",\"showTime\":\"2026-12-31 01:15:52\"}]}}";
                List<NewsItem> nl = NewsParsers.ParseEastmoneyFastNews(newsJson);
                check("v21 fastnews parse", nl.Count == 1 && nl[0].module == "news" && nl[0].summary == "摘要正文", nl.Count == 0 ? "empty" : nl[0].summary);

                string sinaJson = "{\"result\":{\"data\":{\"feed\":{\"list\":[{\"id\":5311864,\"rich_text\":\"巴哈马航空恢复飞往哈瓦那的客运航班。\",\"create_time\":\"2026-12-31 01:23:50\",\"docurl\":\"https://finance.sina.com.cn/7x24/doc.shtml\"}]}}}}";
                List<NewsItem> sl = NewsParsers.ParseSinaLive(sinaJson);
                check("v21 sina live parse", sl.Count == 1 && sl[0].source.IndexOf("新浪") >= 0 && sl[0].url.StartsWith("https://finance.sina.com.cn/"), sl.Count == 0 ? "empty" : sl[0].title);

                string yieldJson = "{\"result\":{\"data\":[{\"SOLAR_DATE\":\"2026-12-30 00:00:00\",\"EMM00588704\":1.07,\"EMM00166462\":1.24,\"EMM00166466\":1.56,\"EMM00166469\":1.92,\"EMM01276014\":0.49}]}}";
                string yerr;
                YieldCache yc = NewsParsers.ParseYield(yieldJson, out yerr);
                check("v21 yield parse", yc.ok && Math.Abs(yc.y10 - 1.56) < 0.001 && Math.Abs(yc.y30 - 1.92) < 0.001 && Math.Abs(yc.spread - 0.49) < 0.001, "y10=" + yc.y10 + " err=" + yerr);

                string repJson = "{\"data\":[{\"title\":\"测试研报\",\"stockName\":\"紫金矿业\",\"stockCode\":\"601899\",\"orgSName\":\"测试证券\",\"emRatingName\":\"增持\",\"researcher\":\"张三\",\"publishDate\":\"2026-12-30 00:00:00.000\",\"infoCode\":\"AP1\"}]}";
                List<NewsItem> rl = NewsParsers.ParseReports(repJson);
                check("v21 report parse", rl.Count == 1 && rl[0].related == "紫金矿业" && rl[0].url.IndexOf("AP1") >= 0 && rl[0].title.IndexOf("紫金矿业") >= 0, rl.Count == 0 ? "empty" : rl[0].title);

                string[] qf = new string[88];
                for (int fi = 0; fi < qf.Length; fi++) qf[fi] = "";
                qf[1] = "沪深300ETF"; qf[2] = "510300"; qf[3] = "4.032"; qf[4] = "3.988"; qf[5] = "3.981";
                qf[30] = "20261230161437"; qf[32] = "1.10"; qf[37] = "476789"; qf[44] = "2751.48"; qf[45] = "2751.48";
                qf[61] = "ETF"; qf[72] = "68241187700"; qf[73] = "68241187700"; qf[77] = "0.06"; qf[78] = "4.0295";
                string terr;
                ExtrasCache exTest = NewsParsers.ParseTencentBatch("v_sh510300=\"" + string.Join("~", qf) + "\";", out terr);
                check("v21 iopv parse", exTest.ok && exTest.etfs.Count == 1 && Math.Abs(exTest.etfs[0].iopv - 4.0295) < 0.0001 && Math.Abs(exTest.etfs[0].iopvPct - 0.06) < 0.001, "etfs=" + exTest.etfs.Count + " err=" + terr);

                TushareResult tr = new TushareResult();
                tr.ok = true; tr.fieldsText = "trade_date,open,high,low,close,amount";
                tr.rows.Add(new string[] { "20261230", "10", "11", "9", "10.5", "12345" });
                List<KRow> kr = TushareStore.ParseKlineRows(tr);
                check("v21 tushare kline parse", kr.Count == 1 && kr[0].date == "2026-12-30" && Math.Abs(kr[0].close - 10.5) < 0.001 && Math.Abs(kr[0].amount - 12345000) < 1, kr.Count == 0 ? "empty" : ("date=" + kr[0].date + " amount=" + kr[0].amount));

                ModuleCache mc = new ModuleCache();
                mc.module = "selftest"; mc.ok = true; mc.updatedAt = "2026-12-31 01:00:00";
                NewsItem mi = new NewsItem(); mi.id = "x1"; mi.module = "news"; mi.title = "缓存测试"; mi.ts = 123;
                mc.items.Add(mi);
                NewsCacheStore.Save("_selftest", mc);
                ModuleCache mr = NewsCacheStore.Load<ModuleCache>("_selftest");
                check("v21 news cache roundtrip", mr != null && mr.items != null && mr.items.Count == 1 && mr.items[0].title == "缓存测试", "");
                try { File.Delete(Path.Combine(NewsCacheStore.Dir, "_selftest.json")); } catch { }

                string envTok = Environment.GetEnvironmentVariable("TUSHARE_TOKEN");
                TushareKeyStore.SaveApiKey("selftest-token-not-real");
                bool savedOk = TushareKeyStore.GetApiKey() == "selftest-token-not-real" && TushareKeyStore.GetSource() == "本机加密保存";
                TushareKeyStore.ClearApiKey();
                check("v21 tushare key dpapi", savedOk && (TushareKeyStore.GetApiKey().Length == 0 || !string.IsNullOrEmpty(envTok)), "saved=" + savedOk);

                IntelSnapshot is0 = NewsCenter.LoadCached();
                check("v21 cached snapshot builds", is0 != null && is0.Modules != null && is0.Modules.Count == 5 && is0.Items != null, "modules=" + (is0 == null || is0.Modules == null ? -1 : is0.Modules.Count));
            }
            catch (Exception ex)
            {
                check("v21 offline checks", false, ex.GetType().Name + ": " + ex.Message);
            }

            MainForm.V22SelfTest(check);

            // empty holdings must persist (no resurrection of defaults)
            AppConfig emptyCfg = new AppConfig();
            emptyCfg.holdings = new List<HoldingConfig>();
            ConfigStore.Save(emptyCfg);
            AppConfig emptyLoaded = ConfigStore.Load();
            check("empty holdings persist", emptyLoaded.holdings != null && emptyLoaded.holdings.Count == 0, "count=" + (emptyLoaded.holdings == null ? -1 : emptyLoaded.holdings.Count));

            log.AppendLine(fails == 0 ? "SELFTEST OK" : ("SELFTEST FAILED " + fails));
            File.WriteAllText(outPath, log.ToString(), new UTF8Encoding(false));
            return fails == 0 ? 0 : 1;
        }

        static void RunUiShot(string[] args, int start)
        {
            if (start >= args.Length) return;
            int page = PageIndex(args[start]);
            string outPath = start + 1 < args.Length ? args[start + 1] : Path.Combine(Path.GetTempPath(), "QuantPivot.v2.png");
            int w = 1240, h = 820;
            if (start + 2 < args.Length) w = int.Parse(args[start + 2]);
            if (start + 3 < args.Length) h = int.Parse(args[start + 3]);
            string variant = start + 4 < args.Length ? args[start + 4] : "";
            AppConfig cfg = ConfigStore.Load();
            PortfolioData data = PortfolioStore.LoadOrMigrate(cfg);
            PortfolioState st = PortfolioStore.BuildState(data);
            PortfolioStore.SyncConfig(data, cfg, st);
            QuoteSnapshot snap = HistoryStore.LoadLatest();
            if (snap == null)
            {
                Collector col = new Collector();
                snap = col.Fetch(cfg);
            }
            using (MainForm form = new MainForm(snap, false, cfg, data, st))
            {
                form.RenderOffscreenTo(page, w, h, outPath, variant);
            }
        }
    }

    class HitArea
    {
        public RectangleF Rect;
        public string Action;
        public string Tag;
    }

    class AttentionItem
    {
        public int Level; // 2 warn, 1 accent, 0 quiet
        public string Title;
        public string Detail;
        public string Action;
        public string Tag;
    }

    partial class MainForm : Form
    {
        const float SW = 188f;
        const float TB = 64f;

        AppConfig config;
        PortfolioData portfolio;
        PortfolioState pstate;
        List<WatchItem> watchlist;
        QuoteSnapshot snapshot;
        Collector collector;
        Thread worker;
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        volatile bool closing;
        DateTime lastUpdate = DateTime.MinValue;
        List<double> shSeries = new List<double>();
        Dictionary<string, HoldingsEntry> holdingsCache = new Dictionary<string, HoldingsEntry>();
        readonly object cacheLock = new object();

        int page = 0;
        float dpiScale = 1f;
        int scrollY = 0;
        int maxScroll = 0;
        string hoverKey = "";
        float hitScrollOffset = 0;
        readonly List<HitArea> hits = new List<HitArea>();
        float curW = 1240, curH = 820;
        bool curOffscreen = false;

        // fonts (logical pixels; Graphics transform handles DPI)
        Font f10, f11, f12, f13, f14, f15, f16, f18, f20, f22, f24, f26, f28, f30, f32, f36, f42;
        Font f11b, f12b, f13b, f14b, f15b, f16b, f18b, f20b, f22b, f24b, f26b, f28b, f30b, f32b, f36b, f42b;
        Palette palette;
        Icon appIcon;

        // quotes page state
        TextBox searchBox;
        System.Windows.Forms.Timer searchTimer;
        System.Windows.Forms.Timer toastTimer;
        bool suppressSearchEvent;
        bool startWorkerOnShow;
        string quoteQuery = "";
        List<SearchItem> searchResults = new List<SearchItem>();
        bool searchLoading = false;
        int searchSeq = 0;
        SearchItem activeItem;
        QuoteDetail activeQuote;
        bool activeQuoteLoading = false;
        int quoteSeq = 0;
        string activeSource = "";

        // holdings
        string selectedFund = "";
        string reviewDate = "";
        QuoteSnapshot reviewSnap;
        List<HistoryPoint> reviewPoints = new List<HistoryPoint>();
        bool reviewLoaded = false;
        bool reviewDirty = true;
        string toast = "";
        DateTime toastUntil = DateTime.MinValue;

        public MainForm(QuoteSnapshot initial, bool runWorker)
            : this(initial, runWorker, null, null, null)
        {
        }

        public MainForm(QuoteSnapshot initial, bool runWorker, AppConfig cfg, PortfolioData pdata, PortfolioState st)
        {
            this.suppressSearchEvent = true;
            config = cfg ?? ConfigStore.Load();
            portfolio = pdata ?? PortfolioStore.LoadOrMigrate(config);
            pstate = st ?? PortfolioStore.BuildState(portfolio);
            PortfolioStore.SyncConfig(portfolio, config, pstate);
            watchlist = WatchStore.Load();
            if (watchlist.Count == 0 && !File.Exists(WatchStore.WatchPath))
            {
                watchlist.Add(MakeWatch("000001", "上证指数", "sh", "index", "指数"));
                watchlist.Add(MakeWatch("000300", "沪深300", "sh", "index", "指数"));
                watchlist.Add(MakeWatch("510300", "沪深300ETF", "sh", "etf", "ETF"));
                watchlist.Add(MakeWatch("600519", "贵州茅台", "sh", "stock", "A股"));
                WatchStore.Save(watchlist);
            }
            if (pstate.ActiveFunds.Count > 0) selectedFund = pstate.ActiveFunds[0].code;
            snapshot = initial;
            collector = new Collector();
            if (snapshot != null) shSeries = HistoryStore.LoadRecentShSeries(40);
            ReloadHoldingsCache();
            try { intel = NewsCenter.LoadCached(); } catch { }

            try
            {
                using (Graphics g0 = Graphics.FromHwnd(IntPtr.Zero))
                    dpiScale = Math.Max(1f, g0.DpiX / 96f);
            }
            catch { dpiScale = 1f; }

            Text = "枢机";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size((int)Math.Round(1240 * dpiScale), (int)Math.Round(820 * dpiScale));
            MinimumSize = new Size((int)Math.Round(1040 * dpiScale), (int)Math.Round(680 * dpiScale));
            BackColor = Color.FromArgb(248, 248, 246);
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            KeyPreview = true;
            try { appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); if (appIcon != null) Icon = appIcon; } catch { }
            BuildFonts();
            palette = UiTheme.Resolve(config);
            BackColor = palette.page;

            searchBox = new TextBox();
            searchBox.BorderStyle = BorderStyle.None;
            searchBox.Font = new Font(UiTheme.FontName, 14f * dpiScale, FontStyle.Regular, GraphicsUnit.Pixel);
            searchBox.BackColor = palette.soft; searchBox.ForeColor = palette.ink;
            searchBox.Visible = false;
            searchBox.TextChanged += delegate
            {
                if (suppressSearchEvent) return;
                quoteQuery = searchBox.Text.Trim();
                searchTimer.Stop();
                if (quoteQuery.Length == 0)
                {
                    searchSeq++;
                    searchResults.Clear(); searchLoading = false;
                }
                else
                {
                    searchLoading = true;
                    searchTimer.Start();
                }
                Invalidate();
            };
            searchBox.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    searchTimer.Stop();
                    StartSearchNow();
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    searchTimer.Stop();
                    searchBox.Text = "";
                }
            };
            Controls.Add(searchBox);

            searchTimer = new System.Windows.Forms.Timer();
            searchTimer.Interval = 380;
            searchTimer.Tick += delegate { searchTimer.Stop(); StartSearchNow(); };
            toastTimer = new System.Windows.Forms.Timer();
            toastTimer.Interval = 3200;
            toastTimer.Tick += delegate { toastTimer.Stop(); toast = ""; Invalidate(); };

            suppressSearchEvent = false;
            startWorkerOnShow = runWorker;
            if (watchlist.Count > 0 && activeItem == null)
            {
                activeSource = "watch";
                activeItem = ToSearchItem(watchlist[0]);
                if (!runWorker) TrySyncQuoteForShot();
            }
        }

        static WatchItem MakeWatch(string code, string name, string market, string kind, string label)
        {
            WatchItem w = new WatchItem();
            w.code = code; w.name = name; w.market = market; w.kind = kind; w.typeLabel = label;
            return w;
        }

        void TrySyncQuoteForShot()
        {
            if (activeItem == null) return;
            try { activeQuote = MarketQuoteService.FetchQuote(activeItem.market, activeItem.code, activeItem.kind); }
            catch { }
        }

        void BuildFonts()
        {
            f10 = F(10); f11 = F(11); f12 = F(12); f13 = F(13); f14 = F(14); f15 = F(15); f16 = F(16);
            f18 = F(18); f20 = F(20); f22 = F(22); f24 = F(24); f26 = F(26); f28 = F(28); f30 = F(30); f32 = F(32); f36 = F(36); f42 = F(42);
            f11b = F(11, true); f12b = F(12, true); f13b = F(13, true); f14b = F(14, true); f15b = F(15, true);
            f16b = F(16, true); f18b = F(18, true); f20b = F(20, true); f22b = F(22, true); f24b = F(24, true);
            f26b = F(26, true); f28b = F(28, true); f30b = F(30, true); f32b = F(32, true); f36b = F(36, true); f42b = F(42, true);
        }

        static Font F(float px) { return new Font(UiTheme.FontName, px, FontStyle.Regular, GraphicsUnit.Pixel); }
        static Font F(float px, bool bold) { return new Font(UiTheme.FontName, px, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel); }

        // ======================= formatting helpers =======================

        static bool Ok(double v) { return !double.IsNaN(v) && !double.IsInfinity(v); }

        static string Num(double v, string fmt)
        {
            if (!Ok(v)) return "—";
            return v.ToString(fmt, CultureInfo.InvariantCulture);
        }

        static string PctText(double v)
        {
            if (!Ok(v)) return "—";
            return (v > 0 ? "+" : "") + v.ToString("F2", CultureInfo.InvariantCulture) + "%";
        }

        static string Signed(double v, int dec)
        {
            if (!Ok(v)) return "—";
            return (v > 0 ? "+" : "") + v.ToString("N" + dec, CultureInfo.InvariantCulture);
        }

        static string Money(double v)
        {
            if (!Ok(v)) return "—";
            if (v < 0) return "-¥" + Math.Abs(v).ToString("N2", CultureInfo.InvariantCulture);
            return "¥" + v.ToString("N2", CultureInfo.InvariantCulture);
        }

        static string MoneyNoSym(double v)
        {
            if (!Ok(v)) return "—";
            if (v < 0) return "-" + Math.Abs(v).ToString("N2", CultureInfo.InvariantCulture);
            return v.ToString("N2", CultureInfo.InvariantCulture);
        }

        static string YmdHm(DateTime t) { return t.ToString("MM-dd HH:mm"); }

        static Color UpDownColor(Palette p, double v)
        {
            if (!Ok(v) || Math.Abs(v) < 0.0001) return p.muted;
            return v > 0 ? p.rise : p.fall;
        }

        static string FmtAmount(double yi)
        {
            if (!Ok(yi) || yi <= 0) return "—";
            if (yi >= 10000) return (yi / 10000.0).ToString("F2", CultureInfo.InvariantCulture) + " 万亿";
            return yi.ToString("N0", CultureInfo.InvariantCulture) + " 亿";
        }

        static string FmtShareAmount(double yuan)
        {
            if (!Ok(yuan) || yuan <= 0) return "—";
            if (yuan >= 100000000) return (yuan / 100000000.0).ToString("F2", CultureInfo.InvariantCulture) + " 亿";
            if (yuan >= 10000) return (yuan / 10000.0).ToString("F2", CultureInfo.InvariantCulture) + " 万";
            return yuan.ToString("N0", CultureInfo.InvariantCulture) + " 元";
        }

        static string PhaseNow(QuoteSnapshot s)
        {
            if (s == null) return "等待数据";
            if (!string.IsNullOrEmpty(s.phase)) return s.phase;
            if (!string.IsNullOrEmpty(s.time)) return s.time;
            return "—";
        }

        void ApplyTheme()
        {
            palette = UiTheme.Resolve(config);
            BackColor = palette.page; ForeColor = palette.ink;
            if (searchBox != null)
            {
                searchBox.BackColor = palette.soft; searchBox.ForeColor = palette.ink;
            }
            Invalidate();
        }

        void ReloadHoldingsCache()
        {
            try
            {
                string path = Path.Combine(Store.DataRoot, "holdings_cache.json");
                if (File.Exists(path))
                {
                    Dictionary<string, HoldingsEntry> c = Api.Deserialize<Dictionary<string, HoldingsEntry>>(File.ReadAllText(path, Encoding.UTF8));
                    lock (cacheLock) { holdingsCache = c ?? new Dictionary<string, HoldingsEntry>(); }
                }
            }
            catch { }
        }

        HoldingsEntry GetHoldings(string lookCode)
        {
            if (string.IsNullOrEmpty(lookCode)) return null;
            lock (cacheLock)
            {
                HoldingsEntry e;
                if (holdingsCache.TryGetValue(lookCode, out e)) return e;
            }
            return null;
        }

        FundRow FindFundRow(string code)
        {
            if (snapshot == null || snapshot.funds == null) return null;
            foreach (FundRow f in snapshot.funds) if (f != null && f.code == code) return f;
            return null;
        }

        string BasisText(FundRow row, PortfolioFund f)
        {
            if (f != null && f.code == "016452") return "纳指100 QDII";
            if (row != null)
            {
                if (row.quoteKind == "股票穿透" || row.pierceWeight > 0.01)
                    return "股票穿透 " + row.pierceWeight.ToString("F1", CultureInfo.InvariantCulture) + "%";
                if (!string.IsNullOrEmpty(row.basis)) return row.basis;
            }
            if (f != null)
            {
                if (!string.IsNullOrEmpty(f.etfCode)) return "场内 " + f.etfCode + (string.IsNullOrEmpty(f.etfName) ? "" : " " + f.etfName);
                if (!string.IsNullOrEmpty(f.lookthroughCode)) return "穿透 " + f.lookthroughCode;
            }
            return "—";
        }

        // ======================= worker =======================

        void StartWorker()
        {
            closing = false;
            worker = new Thread(WorkerLoop);
            worker.IsBackground = true;
            worker.Start();
            StartNewsWorker();
        }

        void WorkerLoop()
        {
            while (!closing)
            {
                try
                {
                    AppConfig c = ConfigStore.Load();
                    QuoteSnapshot s = collector.Fetch(c);
                    try { Store.SaveSnapshot(s); Store.EnsureReview(s); } catch { }
                    if (!closing)
                    {
                        try { BeginInvoke((Action)delegate { ApplySnapshot(s); }); } catch { }
                    }
                }
                catch { }
                if (closing) break;
                int waitMs = NextInterval();
                wake.WaitOne(waitMs);
            }
        }

        int NextInterval()
        {
            int sec = 60;
            try { sec = Math.Max(15, ConfigStore.Load().refreshSec); } catch { }
            DateTime now = DateTime.Now;
            bool weekday = now.DayOfWeek != DayOfWeek.Saturday && now.DayOfWeek != DayOfWeek.Sunday;
            TimeSpan t = now.TimeOfDay;
            if (weekday && t >= new TimeSpan(9, 10, 0) && t <= new TimeSpan(15, 15, 0))
                return sec * 1000;
            return 300000;
        }

        void ApplySnapshot(QuoteSnapshot s)
        {
            snapshot = s;
            lastUpdate = DateTime.Now;
            shSeries = HistoryStore.LoadRecentShSeries(40);
            ReloadHoldingsCache();
            reviewDirty = true;
            if (page == 3) reviewLoaded = false;
            CheckAlertSound(s);
            Invalidate();
        }

        bool alertInit, prevCut, prevAdd, prev1445, prevFund;
        string prevBand = "";

        void CheckAlertSound(QuoteSnapshot s)
        {
            if (s == null) return;
            bool cut = config.alertCut && Ok(s.shPrice) && Ok(s.prevLow) && s.shPrice < s.prevLow;
            bool add = config.alertAdd && Ok(s.shPrice) && Ok(s.ma20) && Ok(s.estAmount) && s.shPrice > s.ma20 && s.estAmount >= s.targetAmount;
            DateTime now = DateTime.Now;
            bool rv = config.alert1445 && s.tradingDay && s.phase == "交易中" && (now.Hour > 14 || (now.Hour == 14 && now.Minute >= 45));
            bool fund = false;
            if (config.alertFund && s.funds != null)
            {
                foreach (FundRow f in s.funds)
                {
                    if (f != null && Ok(f.pct) && Math.Abs(f.pct) >= config.fundAlertPct) { fund = true; break; }
                }
            }
            string band = s.band ?? "";
            if (!alertInit)
            {
                alertInit = true; prevCut = cut; prevAdd = add; prev1445 = rv; prevFund = fund; prevBand = band;
                return;
            }
            bool hit = (cut && !prevCut) || (add && !prevAdd) || (rv && !prev1445) || (fund && !prevFund)
                || (band.Length > 0 && prevBand.Length > 0 && band != prevBand);
            prevCut = cut; prevAdd = add; prev1445 = rv; prevFund = fund; prevBand = band;
            if (hit && config.soundEnabled)
            {
                try { SystemSounds.Asterisk.Play(); } catch { }
            }
        }

        void AfterPortfolioChange()
        {
            pstate = PortfolioStore.BuildState(portfolio);
            PortfolioStore.SyncConfig(portfolio, config, pstate);
            PortfolioStore.Save(portfolio);
            ConfigStore.Save(config);
            bool stillThere = false;
            foreach (PortfolioFund f in pstate.ActiveFunds) if (f.code == selectedFund) stillThere = true;
            if (!stillThere) selectedFund = pstate.ActiveFunds.Count > 0 ? pstate.ActiveFunds[0].code : "";
            ReloadHoldingsCache();
            wake.Set();
            Invalidate();
        }

        void AfterSettingsChange()
        {
            config = ConfigStore.Load();
            ApplyTheme();
            wake.Set();
            Invalidate();
        }

        void ShowToast(string text)
        {
            toast = text ?? "";
            toastUntil = DateTime.Now.AddSeconds(3.2);
            toastTimer.Stop();
            toastTimer.Start();
            Invalidate();
        }

        // ======================= hit & input =======================

        void AddHit(float x, float y, float w, float h, string action, string tag)
        {
            HitArea a = new HitArea();
            a.Rect = new RectangleF(x, y - hitScrollOffset, w, h);
            a.Action = action; a.Tag = tag ?? "";
            hits.Add(a);
        }

        HitArea HitTest(PointF p)
        {
            for (int i = hits.Count - 1; i >= 0; i--)
                if (hits[i].Rect.Contains(p)) return hits[i];
            return null;
        }

        PointF LogicalPoint(Point p)
        {
            return new PointF(p.X / dpiScale, p.Y / dpiScale);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            PointF lp = LogicalPoint(e.Location);
            if (V22HandleMouseMove(lp)) return;
            HitArea h = HitTest(lp);
            string key = h == null ? "" : (h.Action + "|" + h.Tag);
            if (key != hoverKey)
            {
                hoverKey = key;
                Cursor = h == null ? Cursors.Default : Cursors.Hand;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverKey != "") { hoverKey = ""; Cursor = Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            PointF lp = LogicalPoint(e.Location);
            if (e.Button == MouseButtons.Right)
            {
                V22ShowContextMenu(lp);
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            HitArea h = HitTest(lp);
            if (h != null) HandleAction(h.Action, h.Tag);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            PointF lp = LogicalPoint(e.Location);
            if (V22HandleWheel(lp, e.Delta)) return;
            if (maxScroll <= 0) return;
            int delta = e.Delta > 0 ? -60 : 60;
            int ny = Math.Max(0, Math.Min(maxScroll, scrollY + delta));
            if (ny != scrollY)
            {
                scrollY = ny;
                PositionSearchBox();
                Invalidate();
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Control && e.KeyCode == Keys.K) { e.SuppressKeyPress = true; V22OpenCommandPalette(); return; }
            if (e.KeyCode == Keys.F5) { wake.Set(); ShowToast("已请求刷新"); }
            else if (e.KeyCode == Keys.PageDown && maxScroll > 0) { scrollY = Math.Min(maxScroll, scrollY + 260); PositionSearchBox(); Invalidate(); }
            else if (e.KeyCode == Keys.PageUp && maxScroll > 0) { scrollY = Math.Max(0, scrollY - 260); PositionSearchBox(); Invalidate(); }
            else if (e.Control && e.KeyCode == Keys.D1) GoPage(0);
            else if (e.Control && e.KeyCode == Keys.D2) GoPage(1);
            else if (e.Control && e.KeyCode == Keys.D3) GoPage(2);
            else if (e.Control && e.KeyCode == Keys.D4) GoPage(3);
            else if (e.Control && e.KeyCode == Keys.D5) GoPage(4);
            else if (e.Control && e.KeyCode == Keys.D6) GoPage(5);
            else if (e.Control && e.KeyCode == Keys.D7) GoPage(6);
        }

        void V22OpenCommandPalette()
        {
            using (CommandPaletteDialog dlg = new CommandPaletteDialog(palette))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                if (!string.IsNullOrEmpty(dlg.Command))
                {
                    if (dlg.Command == "plan") GoPage(4);
                    else if (dlg.Command == "plan_signals") { GoPage(4); planTab = "signals"; scrollY = 0; if (scanList.Count == 0 && !scanLoading) StartScan(false); Invalidate(); }
                    else if (dlg.Command == "plan_backtest") { GoPage(4); planTab = "backtest"; scrollY = 0; if (backtestResult == null && !backtestLoading) StartBacktest(false); Invalidate(); }
                    else if (dlg.Command == "refresh") { wake.Set(); RequestNewsRefresh(); ShowToast("已请求刷新"); }
                    else if (dlg.Command == "us") { GoPage(1); quoteListTab = "us"; StartUsFetch(); V22HandleAction("select_us", "NDX"); }
                    else if (dlg.Command == "limit") { V22OpenLimitPool(); }
                    return;
                }
                if (dlg.TradeCode.Length == 6 && (dlg.TradeSide == "buy" || dlg.TradeSide == "sell"))
                {
                    if (PortfolioStore.FindFund(portfolio, dlg.TradeCode) == null) { ShowToast("快捷交易仅支持已录入持仓的基金"); return; }
                    OpenTrade(dlg.TradeCode, dlg.TradeSide, 0);
                    return;
                }
                if (dlg.SelectedItem != null)
                {
                    SearchItem si = dlg.SelectedItem;
                    OpenSecurity(si.market, si.code, si.name, si.kind, si.typeLabel, 0);
                }
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            PositionSearchBox();
            Invalidate();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (searchBox != null)
            {
                try { NativeV2.SendMessage(searchBox.Handle, 0x1501, (IntPtr)1, "搜索股票 / ETF / 基金 / 代码"); } catch { }
            }
            PositionSearchBox();
            searchBox.Visible = (page == 1);
            if (startWorkerOnShow && worker == null) StartWorker();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            closing = true;
            try { wake.Set(); } catch { }
            try { newsWake.Set(); } catch { }
            try { searchTimer.Stop(); toastTimer.Stop(); } catch { }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { if (searchTimer != null) searchTimer.Dispose(); if (toastTimer != null) toastTimer.Dispose(); } catch { }
                try { if (searchBox != null) searchBox.Dispose(); } catch { }
                Font[] fs = new Font[] { f10, f11, f12, f13, f14, f15, f16, f18, f20, f22, f24, f26, f28, f30, f32, f36, f42, f11b, f12b, f13b, f14b, f15b, f16b, f18b, f20b, f22b, f24b, f26b, f28b, f30b, f32b, f36b, f42b };
                foreach (Font f in fs) { try { if (f != null) f.Dispose(); } catch { } }
                try { if (appIcon != null) appIcon.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }

        float QuotesLeftWidth(float cw)
        {
            float lw = (float)Math.Floor(cw * 0.40f);
            if (lw > 392) lw = 392;
            if (lw < 320) lw = Math.Max(260, cw * 0.40f);
            if (lw > cw - 300) lw = Math.Max(240, cw - 300);
            return lw;
        }

        void PositionSearchBox()
        {
            if (searchBox == null || curOffscreen) return;
            if (page != 1) { if (searchBox.Visible) searchBox.Visible = false; return; }
            float w = (curW > 0 ? curW : (float)(ClientSize.Width / dpiScale));
            float h = (curH > 0 ? curH : (float)(ClientSize.Height / dpiScale));
            float cw = w - SW - 48f;
            float lw = QuotesLeftWidth(cw);
            float cx = SW + 24f;
            float cy = TB + 18f;
            RectangleF lr = new RectangleF((cx + 42f) * dpiScale, (cy + 16f + 9f - scrollY) * dpiScale, (lw - 32f - 42f - 14f) * dpiScale, 22f * dpiScale);
            bool inside = lr.Top >= (TB + 4f) * dpiScale && lr.Bottom <= ClientSize.Height - 4f;
            searchBox.Visible = inside;
            if (inside) searchBox.Bounds = new Rectangle(Point.Round(lr.Location), Size.Round(lr.Size));
        }

        void GoPage(int p)
        {
            page = p;
            scrollY = 0;
            hoverKey = "";
            if (p == 3) reviewDirty = true;
            if (p == 2)
            {
                if (riskSummary == null && !riskLoading) StartRiskBuild(false);
            }
            if (p == 5) OnNewsPageOpened();
            if (p == 4)
            {
                V22EnsureInit();
                if (planResult == null && !planLoading) StartPlanBuild(false);
            }
            if (p == 1)
            {
                if (activeItem == null && watchlist.Count > 0)
                {
                    activeSource = "watch";
                    activeItem = ToSearchItem(watchlist[0]);
                    StartQuoteFetch(activeItem);
                    V22OnActiveChanged(false);
                }
                else if (activeItem != null)
                {
                    if (activeQuote == null && !activeQuoteLoading) StartQuoteFetch(activeItem);
                    if (klineSeries == null && !klineLoading) V22OnActiveChanged(false);
                }
                PositionSearchBox();
            }
            else if (searchBox != null && !curOffscreen)
            {
                searchBox.Visible = false;
            }
            Invalidate();
        }

        SearchItem ToSearchItem(WatchItem w)
        {
            SearchItem s = new SearchItem();
            s.code = w.code; s.name = w.name; s.market = w.market; s.kind = w.kind; s.typeLabel = w.typeLabel;
            return s;
        }

        bool IsWatched(string market, string code)
        {
            foreach (WatchItem w in watchlist) if (w.code == code && w.market == market) return true;
            return false;
        }

        void StartSearchNow()
        {
            string q = searchBox == null ? quoteQuery : searchBox.Text.Trim();
            quoteQuery = q;
            if (q.Length == 0)
            {
                searchSeq++; searchResults.Clear(); searchLoading = false; Invalidate(); return;
            }
            int seq = ++searchSeq;
            searchLoading = true;
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<SearchItem> res = new List<SearchItem>();
                try { res = MarketQuoteService.Search(q); } catch { }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        if (seq != searchSeq || closing) return;
                        searchResults = res;
                        searchLoading = false;
                        Invalidate();
                    });
                }
                catch { }
            });
        }

        void StartQuoteFetch(SearchItem item)
        {
            if (item == null) return;
            int seq = ++quoteSeq;
            activeQuote = null;
            activeQuoteLoading = true;
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                QuoteDetail q = null;
                try { q = MarketQuoteService.FetchQuote(item.market, item.code, item.kind); } catch { }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        if (seq != quoteSeq || closing) return;
                        activeQuote = q;
                        activeQuoteLoading = false;
                        if (q != null && q.ok && !string.IsNullOrEmpty(q.name))
                        {
                            bool changed = false;
                            foreach (WatchItem w in watchlist)
                            {
                                if (w.code == item.code && w.market == item.market && w.name != q.name) { w.name = q.name; changed = true; }
                            }
                            if (changed) WatchStore.Save(watchlist);
                        }
                        Invalidate();
                    });
                }
                catch { }
            });
        }

        // ======================= actions =======================

        void HandleAction(string action, string tag)
        {
            if (V22HandleAction(action, tag)) return;
            if (action == "nav") { int p; if (int.TryParse(tag, out p)) GoPage(p); return; }
            if (action == "goto")
            {
                if (tag == "holdings") GoPage(2);
                else if (tag == "quotes") GoPage(1);
                else if (tag == "review") GoPage(3);
                else if (tag == "settings") GoPage(6);
                else if (tag == "news") GoPage(5);
                else if (tag == "plan") GoPage(4);
                else GoPage(0);
                return;
            }
            if (action == "refresh") { wake.Set(); RequestNewsRefresh(); ShowToast("已请求刷新"); return; }
            if (action == "news_refresh") { RequestNewsRefresh(); ShowToast("正在刷新资讯…"); return; }
            if (action == "news_filter")
            {
                if (tag == "all" || tag == "ann" || tag == "news" || tag == "policy" || tag == "report" || tag == "qa")
                {
                    newsFilter = tag; newsPage = 0; Invalidate();
                }
                return;
            }
            if (action == "news_page")
            {
                List<NewsItem> list = FilteredNews();
                int pages = Math.Max(1, (int)Math.Ceiling(list.Count / (double)NewsPageSize));
                if (tag == "prev") newsPage = Math.Max(0, newsPage - 1);
                else if (tag == "next") newsPage = Math.Min(pages - 1, newsPage + 1);
                else { int pnum; if (int.TryParse(tag, out pnum)) newsPage = Math.Max(0, Math.Min(pages - 1, pnum)); }
                Invalidate();
                return;
            }
            if (action == "news_open")
            {
                if (!OpenNewsById(tag)) ShowToast("无法打开原文链接");
                return;
            }
            if (action == "focus_search") { if (searchBox != null) searchBox.Focus(); return; }
            if (action == "select_fund") { selectedFund = tag; Invalidate(); return; }
            if (action == "overview_fund") { selectedFund = tag; GoPage(2); return; }

            if (action == "fund_add") { OpenAddFund(); return; }
            if (action == "fund_edit") { OpenEditFund(tag); return; }
            if (action == "fund_history") { OpenTradeHistory(tag); return; }
            if (action == "trade_buy") { OpenTrade(tag, "buy", 0); return; }
            if (action == "trade_sell") { OpenTrade(tag, "sell", 0); return; }
            if (action == "trade_sellall")
            {
                FundPosition pos = PortfolioStore.GetPosition(pstate, tag);
                OpenTrade(tag, "sell", pos == null ? 0 : pos.amount); return;
            }
            if (action == "archive_manage") { OpenArchive(); return; }

            if (action == "select_search")
            {
                int i; if (!int.TryParse(tag, out i) || i < 0 || i >= searchResults.Count) return;
                activeSource = "search";
                activeItem = searchResults[i];
                if (searchBox != null && searchBox.Text.Length > 0) { suppressSearchEvent = true; searchBox.Text = ""; suppressSearchEvent = false; }
                quoteQuery = ""; searchResults.Clear(); searchLoading = false; searchSeq++;
                StartQuoteFetch(activeItem);
                V22OnActiveChanged(true);
                return;
            }
            if (action == "select_watch")
            {
                int i; if (!int.TryParse(tag, out i) || i < 0 || i >= watchlist.Count) return;
                activeSource = "watch";
                activeItem = ToSearchItem(watchlist[i]);
                StartQuoteFetch(activeItem);
                V22OnActiveChanged(true);
                return;
            }
            if (action == "watch_remove")
            {
                int i; if (!int.TryParse(tag, out i) || i < 0 || i >= watchlist.Count) return;
                watchlist.RemoveAt(i);
                WatchStore.Save(watchlist);
                if (searchBox != null && searchBox.Text.Trim().Length == 0) quoteQuery = "";
                ShowToast("已移出自选");
                return;
            }
            if (action == "watch_toggle")
            {
                if (activeItem == null) return;
                int idx = -1;
                for (int i = 0; i < watchlist.Count; i++)
                    if (watchlist[i].code == activeItem.code && watchlist[i].market == activeItem.market) { idx = i; break; }
                if (idx >= 0)
                {
                    watchlist.RemoveAt(idx);
                    ShowToast("已移出自选");
                }
                else
                {
                    WatchItem w = MakeWatch(activeItem.code, (activeQuote != null && activeQuote.ok && !string.IsNullOrEmpty(activeQuote.name)) ? activeQuote.name : activeItem.name,
                        activeItem.market, activeItem.kind, activeItem.typeLabel);
                    watchlist.Add(w);
                    ShowToast("已加入自选");
                }
                WatchStore.Save(watchlist);
                Invalidate();
                return;
            }
            if (action == "quote_add_fund")
            {
                if (activeItem == null || activeItem.kind != "fund") return;
                OpenAddFundPreset(activeItem);
                return;
            }
            if (action == "quote_goto_holdings")
            {
                if (activeItem == null) return;
                selectedFund = activeItem.code;
                GoPage(2);
                return;
            }

            if (action == "review_prev") { MoveReview(1); return; }
            if (action == "review_next") { MoveReview(-1); return; }
            if (action == "review_latest")
            {
                List<string> dates = HistoryStore.ListDates();
                if (dates.Count > 0) { reviewDate = dates[0]; reviewLoaded = false; reviewDirty = true; Invalidate(); }
                return;
            }

            if (action == "set_news")
            {
                using (NewsDialog dlg = new NewsDialog(config, AfterSettingsChange)) dlg.ShowDialog(this);
                return;
            }
            if (action == "set_alert")
            {
                using (AlertDialog dlg = new AlertDialog(config, AfterSettingsChange)) dlg.ShowDialog(this);
                return;
            }
            if (action == "set_ths")
            {
                using (ThsKeyDialog dlg = new ThsKeyDialog(config, AfterSettingsChange)) dlg.ShowDialog(this);
                return;
            }
            if (action == "set_tushare")
            {
                using (TushareKeyDialog dlg = new TushareKeyDialog(config, AfterTushareChange)) dlg.ShowDialog(this);
                return;
            }
            if (action == "set_folder")
            {
                try
                {
                    Directory.CreateDirectory(Store.DataRoot);
                    System.Diagnostics.Process.Start("explorer.exe", "\"" + Store.DataRoot + "\"");
                }
                catch { }
                return;
            }
            if (action == "set_theme")
            {
                if (tag != "system" && tag != "light" && tag != "dark") return;
                config.theme = tag;
                ConfigStore.Save(config);
                ApplyTheme();
                ShowToast(tag == "system" ? "主题：跟随系统" : (tag == "light" ? "主题：浅色" : "主题：深色"));
                return;
            }
        }

        void MoveReview(int dir)
        {
            List<string> dates = HistoryStore.ListDates();
            if (dates.Count == 0) return;
            int idx = dates.IndexOf(reviewDate);
            if (idx < 0) idx = 0;
            int ni = Math.Max(0, Math.Min(dates.Count - 1, idx + dir));
            if (ni != idx)
            {
                reviewDate = dates[ni];
                reviewLoaded = false; reviewDirty = true;
                scrollY = 0;
                Invalidate();
            }
        }

        void OpenAddFund()
        {
            HashSet<string> before = new HashSet<string>();
            foreach (PortfolioFund f in pstate.ActiveFunds) before.Add(f.code);
            using (FundAddDialog dlg = new FundAddDialog(config, portfolio, delegate { AfterPortfolioChange(); }))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    foreach (PortfolioFund f in pstate.ActiveFunds)
                    {
                        if (!before.Contains(f.code)) { selectedFund = f.code; break; }
                    }
                    ShowToast("已添加基金");
                }
            }
        }

        void OpenAddFundPreset(SearchItem item)
        {
            using (FundAddDialog dlg = new FundAddDialog(config, portfolio, item, delegate { AfterPortfolioChange(); }))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    selectedFund = item.code;
                    ShowToast("已加入持仓");
                    Invalidate();
                }
            }
        }

        void OpenEditFund(string code)
        {
            PortfolioFund f = PortfolioStore.FindFund(portfolio, code);
            if (f == null) return;
            FundPosition pos = PortfolioStore.GetPosition(pstate, code);
            using (FundEditDialog dlg = new FundEditDialog(config, portfolio, f, pos == null ? 0 : pos.amount, delegate { AfterPortfolioChange(); }))
            {
                dlg.ShowDialog(this);
            }
        }

        void OpenTrade(string code, string presetType, double presetAmount)
        {
            PortfolioFund f = PortfolioStore.FindFund(portfolio, code);
            if (f == null) return;
            using (FundTradeDialog dlg = new FundTradeDialog(config, portfolio, code, f.name, presetType, presetAmount, null))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    AfterPortfolioChange();
                    ShowToast("交易已记录");
                }
            }
        }

        void OpenTradeHistory(string code)
        {
            PortfolioFund f = PortfolioStore.FindFund(portfolio, code);
            if (f == null) return;
            using (TradeHistoryDialog dlg = new TradeHistoryDialog(config, portfolio, code, f.name, delegate { AfterPortfolioChange(); }))
            {
                dlg.ShowDialog(this);
            }
        }

        void OpenArchive()
        {
            using (ArchiveDialog dlg = new ArchiveDialog(config, portfolio, delegate { AfterPortfolioChange(); }))
            {
                dlg.ShowDialog(this);
            }
            AfterPortfolioChange();
        }

        // ======================= rendering framework =======================

        public void RenderOffscreenTo(int pageIndex, int w, int h, string path)
        {
            RenderOffscreenTo(pageIndex, w, h, path, "");
        }

        public void RenderOffscreenTo(int pageIndex, int w, int h, string path, string variant)
        {
            page = pageIndex;
            scrollY = 0;
            if (page == 0 && variant == "scroll") scrollY = 220;
            if (page == 2 && !string.IsNullOrEmpty(variant)) selectedFund = variant;
            if (page == 1)
            {
                if (variant == "search")
                {
                    quoteQuery = "有色";
                    searchResults = MarketQuoteService.Search("有色");
                    activeSource = "search";
                    activeItem = null;
                    foreach (SearchItem si in searchResults) if (si.kind == "fund") { activeItem = si; break; }
                    if (activeItem == null && searchResults.Count > 0) activeItem = searchResults[0];
                    activeQuote = activeItem == null ? null : MarketQuoteService.FetchQuote(activeItem.market, activeItem.code, activeItem.kind);
                }
                else if (variant == "search_us")
                {
                    quoteQuery = "苹果";
                    searchResults = MarketQuoteService.Search("苹果");
                    quoteListTab = "us";
                    activeSource = "search";
                    activeItem = null;
                    foreach (SearchItem si in searchResults) if (si.market == "us" && si.kind == "stock" && si.code == "AAPL") { activeItem = si; break; }
                    if (activeItem == null && searchResults.Count > 0) activeItem = searchResults[0];
                    activeQuote = activeItem == null ? null : MarketQuoteService.FetchQuote(activeItem.market, activeItem.code, activeItem.kind);
                }
                else if (variant == "us" || variant == "usndx" || variant == "usnvda")
                {
                    string cd = variant == "usndx" ? "NDX" : (variant == "usnvda" ? "NVDA" : "AAPL");
                    SearchItem si = new SearchItem();
                    si.market = "us"; si.code = cd; si.name = UsMarketService.NameOf(cd); si.kind = UsMarketService.KindOf(cd); si.typeLabel = UsMarketService.LabelOf(cd);
                    quoteListTab = "us";
                    activeSource = "us";
                    activeItem = si;
                    activeQuote = MarketQuoteService.FetchQuote("us", cd, si.kind);
                }
                else if (!string.IsNullOrEmpty(variant))
                {
                    SearchItem si = new SearchItem();
                    si.code = variant; si.name = variant;
                    if (variant.StartsWith("sh") || variant.StartsWith("sz")) { si.market = variant.Substring(0, 2); si.code = variant.Substring(2); si.kind = si.code.StartsWith("51") || si.code.StartsWith("15") ? "etf" : "index"; si.typeLabel = si.kind == "etf" ? "ETF" : "指数"; }
                    else { si.market = "jj"; si.kind = "fund"; si.typeLabel = "场外基金"; }
                    activeSource = "search";
                    activeItem = si;
                    activeQuote = MarketQuoteService.FetchQuote(si.market, si.code, si.kind);
                }
                else if (activeItem != null && activeQuote == null) TrySyncQuoteForShot();
            }
            if (page == 3) { reviewLoaded = false; reviewDirty = true; }
            curOffscreen = true;
            try { V22PrepareShot(variant); } catch { }
            using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                Render(g, w, h, true);
                bmp.Save(path, ImageFormat.Png);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            float k = dpiScale;
            g.ScaleTransform(k, k);
            int w = (int)Math.Round(ClientSize.Width / k);
            int h = (int)Math.Round(ClientSize.Height / k);
            Render(g, w, h, false);
        }

        void Render(Graphics g, int W, int H, bool offscreen)
        {
            curW = W; curH = H; curOffscreen = offscreen;
            V22EnsureInit();
            hits.Clear();
            hitScrollOffset = 0;
            Palette p = palette;
            using (SolidBrush b = new SolidBrush(p.page)) g.FillRectangle(b, 0, 0, W, H);
            DrawSidebar(g, p, W, H);
            DrawTopbar(g, p, W, H);
            float cx = SW + 24f;
            float cy = TB + 18f;
            float cw = W - SW - 48f;
            float ch = H - TB - 18f - 24f;
            if (cw > 200 && ch > 100 && page >= 0 && page <= 6)
            {
                GraphicsState state = g.Save();
                g.SetClip(new RectangleF(SW, TB, W - SW, H - TB));
                g.TranslateTransform(0, -scrollY);
                hitScrollOffset = scrollY;
                float bottom = 0;
                if (page == 0) bottom = DrawOverview(g, p, cx, cy, cw, ch);
                else if (page == 1) bottom = V22DrawQuotes(g, p, cx, cy, cw, ch, offscreen);
                else if (page == 2) bottom = DrawHoldings(g, p, cx, cy, cw, ch);
                else if (page == 3) bottom = DrawReview(g, p, cx, cy, cw, ch);
                else if (page == 4) bottom = V22DrawPlan(g, p, cx, cy, cw, ch);
                else if (page == 5) bottom = DrawNews(g, p, cx, cy, cw, ch);
                else if (page == 6) bottom = DrawSettings(g, p, cx, cy, cw, ch);
                hitScrollOffset = 0;
                g.Restore(state);
                maxScroll = Math.Max(0, (int)Math.Ceiling(bottom + 24f - ch));
                if (scrollY > maxScroll) scrollY = maxScroll;
            }
            DrawToast(g, p, W, H);
        }

        void DrawToast(Graphics g, Palette p, float W, float H)
        {
            if (string.IsNullOrEmpty(toast) || DateTime.Now > toastUntil) return;
            float tw = Math.Max(160, DrawKit.Measure(g, toast, f13b) + 40);
            float x = W - 24 - tw;
            float y = H - 24 - 42;
            DrawKit.FillRound(g, new RectangleF(x, y, tw, 42), 12, p.tip);
            Color fg = p.dark ? Color.White : Color.FromArgb(245, 245, 248);
            DrawKit.Center(g, toast, f13b, fg, x, y, tw, 42, false);
        }

        void DrawSidebar(Graphics g, Palette p, float W, float H)
        {
            using (SolidBrush b = new SolidBrush(p.side)) g.FillRectangle(b, 0, 0, SW, H);
            using (Pen pen = new Pen(p.line, 1f)) g.DrawLine(pen, SW - 0.5f, 0, SW - 0.5f, H);

            // logo
            RectangleF logo = new RectangleF(18, 16, 32, 32);
            bool drewIcon = false;
            if (appIcon != null)
            {
                try
                {
                    using (Bitmap bmp = appIcon.ToBitmap())
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(bmp, logo);
                        drewIcon = true;
                    }
                }
                catch { drewIcon = false; }
            }
            if (!drewIcon)
            {
                DrawKit.FillRound(g, logo, 9, p.accent);
                using (Pen pen = new Pen(Color.White, 2f))
                {
                    g.DrawLine(pen, logo.X + 8, logo.Y + 20, logo.X + 8, logo.Y + 12);
                    g.DrawLine(pen, logo.X + 15, logo.Y + 20, logo.X + 15, logo.Y + 8);
                    g.DrawLine(pen, logo.X + 22, logo.Y + 20, logo.X + 22, logo.Y + 15);
                    g.DrawLine(pen, logo.X + 5, logo.Y + 23, logo.X + 27, logo.Y + 23);
                }
            }
            DrawKit.Left(g, "枢机", f15b, p.ink, 58, 14, 120, 22, false);
            DrawKit.Left(g, "QuantPivot 2.3", f10, p.muted, 58, 35, 120, 16, false);

            string[] nav = { "总览", "行情", "持仓", "复盘", "操作", "资讯", "设置" };
            int[] navTargets = { 0, 1, 2, 3, 4, 5, 6 };
            float navY = 86;
            for (int i = 0; i < nav.Length; i++)
            {
                int target = navTargets[i];
                RectangleF r = new RectangleF(12, navY + i * 44, SW - 24, 40);
                bool sel = page == target;
                bool hov = hoverKey == ("nav|" + target);
                if (sel) DrawKit.FillRound(g, r, 10, p.accentSoft);
                else if (hov) DrawKit.FillRound(g, r, 10, p.soft);
                if (sel) DrawKit.FillRound(g, new RectangleF(12, r.Y + 11, 3, 18), 1.5f, p.accent);
                Color ic = sel ? p.accent : p.ink2;
                DrawNavIcon(g, target, 28, r.Y + 20, ic);
                DrawKit.Left(g, nav[i], sel ? f14b : f14, sel ? p.accent : p.ink2, 52, r.Y, 112, 40, false);
                AddHit(r.X, r.Y, r.Width, r.Height, "nav", target.ToString());
            }

            // bottom status
            string ths = snapshot == null ? "等待数据" : (string.IsNullOrEmpty(snapshot.thsStatus) ? "未配置" : snapshot.thsStatus);
            bool thsOk = ths == "正常" || ths == "可用";
            Color dot = snapshot == null ? p.muted : (thsOk ? p.live : (snapshot.thsStatus == "认证失败" || snapshot.thsStatus == "密钥无效" ? p.warn : p.muted));
            using (SolidBrush b = new SolidBrush(dot)) g.FillEllipse(b, 20, H - 58, 8, 8);
            DrawKit.Left(g, "同花顺 " + ths, f12, p.ink2, 34, H - 64, 140, 20, true);
            DrawKit.Left(g, "数据源 东财/新浪/腾讯/备Tushare", f10, p.muted, 20, H - 40, 162, 18, true);
        }

        void DrawNavIcon(Graphics g, int idx, float cx, float cy, Color c)
        {
            using (Pen pen = new Pen(c, 1.6f))
            using (SolidBrush b = new SolidBrush(c))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                if (idx == 0)
                {
                    for (int i = 0; i < 2; i++)
                        for (int j = 0; j < 2; j++)
                            DrawKit.StrokeRound(g, new RectangleF(cx - 8 + j * 9, cy - 8 + i * 9, 6.5f, 6.5f), 2, c, 1.4f);
                }
                else if (idx == 1)
                {
                    g.DrawEllipse(pen, cx - 8, cy - 8, 11, 11);
                    g.DrawLine(pen, cx + 1.5f, cy + 1.5f, cx + 7.5f, cy + 7.5f);
                }
                else if (idx == 2)
                {
                    DrawKit.StrokeRound(g, new RectangleF(cx - 8, cy - 6, 16, 12), 3, c, 1.5f);
                    g.DrawLine(pen, cx - 8, cy - 1, cx + 8, cy - 1);
                    g.FillEllipse(b, cx - 2, cy + 1, 3, 3);
                }
                else if (idx == 3)
                {
                    g.DrawLine(pen, cx - 8, cy + 7, cx + 8, cy + 7);
                    g.DrawLine(pen, cx - 5, cy + 7, cx - 5, cy - 1);
                    g.DrawLine(pen, cx, cy + 7, cx, cy - 7);
                    g.DrawLine(pen, cx + 5, cy + 7, cx + 5, cy + 2);
                }
                else if (idx == 4)
                {
                    // plan / checklist icon
                    DrawKit.StrokeRound(g, new RectangleF(cx - 8, cy - 8, 16, 16), 3, c, 1.5f);
                    g.DrawLine(pen, cx - 4.5f, cy - 3, cx - 2, cy - 0.5f);
                    g.DrawLine(pen, cx - 2, cy - 0.5f, cx + 3.5f, cy - 6);
                    g.DrawLine(pen, cx - 4.5f, cy + 3.5f, cx + 4.5f, cy + 3.5f);
                }
                else if (idx == 5)
                {
                    // news / newspaper icon
                    DrawKit.StrokeRound(g, new RectangleF(cx - 8, cy - 7, 16, 14), 2.5f, c, 1.5f);
                    g.DrawLine(pen, cx - 4.5f, cy - 2.5f, cx + 4.5f, cy - 2.5f);
                    g.DrawLine(pen, cx - 4.5f, cy + 1.5f, cx + 4.5f, cy + 1.5f);
                    g.DrawLine(pen, cx - 4.5f, cy + 5, cx + 1.5f, cy + 5);
                }
                else
                {
                    // settings sliders
                    g.DrawLine(pen, cx - 8, cy - 5, cx + 8, cy - 5);
                    g.DrawLine(pen, cx - 8, cy, cx + 8, cy);
                    g.DrawLine(pen, cx - 8, cy + 5, cx + 8, cy + 5);
                    g.FillEllipse(b, cx - 4, cy - 7.5f, 5, 5);
                    g.FillEllipse(b, cx + 1, cy - 2.5f, 5, 5);
                    g.FillEllipse(b, cx - 5, cy + 2.5f, 5, 5);
                }
            }
        }

        void DrawTopbar(Graphics g, Palette p, float W, float H)
        {
            hitScrollOffset = 0;
            string[] titles = { "总览", "行情", "持仓", "复盘", "操作", "资讯", "设置" };
            DrawKit.Left(g, titles[page], f22b, p.ink, SW + 24, 10, 300, 38, false);

            float bx = W - 24 - 62;
            DrawBtn(g, p, "刷新", bx, 16, 62, 32, "ghost", "refresh", "");
            float xt = bx - 12;
            string upd = snapshot == null ? "加载中" : (lastUpdate == DateTime.MinValue ? "快照" : "更新 " + lastUpdate.ToString("HH:mm:ss"));
            DrawKit.Right(g, upd, f12, p.muted, xt - 130, 16, 130, 32, false);
            xt -= 142;

            string phase = PhaseNow(snapshot);
            bool trading = phase == "交易中" || phase == "集合竞价";
            string ptext = phase;
            float pw = Math.Max(64, DrawKit.Measure(g, ptext, f12b) + 34);
            RectangleF pr = new RectangleF(xt - pw, 18, pw, 28);
            DrawKit.FillRound(g, pr, 14, snapshot == null ? p.soft : (trading ? p.liveSoft : p.soft));
            Color pc = snapshot == null ? p.muted : (trading ? p.live : p.ink2);
            using (SolidBrush b = new SolidBrush(pc)) g.FillEllipse(b, pr.X + 11, pr.Y + 10, 8, 8);
            DrawKit.Left(g, ptext, f12b, pc, pr.X + 24, pr.Y, pw - 28, pr.Height, false);
            if (!string.IsNullOrEmpty(snapshot != null ? snapshot.warnings : "") && snapshot.dataComplete < 5)
            {
                float wx = pr.X - 10;
                float ww = PillWidth(g, "数据缺失");
                DrawPill(g, p, "数据缺失", p.warn, p.warnSoft, wx - ww, 21, 22);
            }
        }

        float PillWidth(Graphics g, string text)
        {
            return Math.Max(34f, DrawKit.Measure(g, text, f11b) + 16f);
        }

        float DrawPill(Graphics g, Palette p, string text, Color fg, Color bg, float x, float y, float h)
        {
            float w = PillWidth(g, text);
            DrawKit.FillRound(g, new RectangleF(x, y, w, h), h / 2f, bg);
            DrawKit.Center(g, text, f11b, fg, x, y, w, h, false);
            return w;
        }

        void DrawBtn(Graphics g, Palette p, string label, float x, float y, float w, float h, string style, string action, string tag)
        {
            string key = action + "|" + (tag ?? "");
            bool hov = hoverKey == key;
            Color bg, fg, border;
            if (style == "accent")
            {
                bg = hov ? UiTheme.Mix(p.accent, Color.Black, 0.12f) : p.accent;
                fg = Color.White; border = Color.Transparent;
            }
            else if (style == "soft")
            {
                bg = hov ? UiTheme.Mix(p.soft, p.ink, 0.08f) : p.soft;
                fg = p.ink; border = Color.Transparent;
            }
            else if (style == "danger")
            {
                bg = hov ? UiTheme.Mix(p.fallSoft, p.fall, 0.14f) : p.fallSoft;
                fg = p.fall; border = Color.Transparent;
            }
            else if (style == "warn")
            {
                bg = hov ? UiTheme.Mix(p.warnSoft, p.warn, 0.12f) : p.warnSoft;
                fg = p.warn; border = Color.Transparent;
            }
            else
            {
                bg = hov ? p.soft : Color.Transparent;
                fg = hov ? p.ink : p.ink2;
                border = hov ? p.strong : p.line;
            }
            RectangleF r = new RectangleF(x, y, w, h);
            if (bg.A > 0) DrawKit.FillRound(g, r, Math.Min(10, h / 2f), bg);
            if (border.A > 0) DrawKit.StrokeRound(g, new RectangleF(x + 0.5f, y + 0.5f, w - 1f, h - 1f), Math.Min(10, h / 2f), border, 1f);
            DrawKit.Center(g, label, f12b, fg, x, y, w, h, false);
            if (!string.IsNullOrEmpty(action)) AddHit(x, y, w, h, action, tag);
        }

        void DrawSpark(Graphics g, List<double> vals, RectangleF r, Color line, Color soft)
        {
            using (Pen pen = new Pen(soft, 1f)) g.DrawLine(pen, r.X, r.Y + r.Height * 0.75f, r.Right, r.Y + r.Height * 0.75f);
            if (vals == null || vals.Count < 2) return;
            double mn = double.MaxValue, mx = double.MinValue;
            for (int i = 0; i < vals.Count; i++) { if (vals[i] < mn) mn = vals[i]; if (vals[i] > mx) mx = vals[i]; }
            if (mx - mn < 1e-6) { mx += 1; mn -= 1; }
            PointF[] pts = new PointF[vals.Count];
            for (int i = 0; i < vals.Count; i++)
            {
                float x = r.X + r.Width * i / (vals.Count - 1);
                float y = r.Bottom - 2 - (float)((vals[i] - mn) / (mx - mn)) * (r.Height - 4);
                pts[i] = new PointF(x, y);
            }
            using (Pen pen = new Pen(line, 1.6f))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, pts);
            }
        }

        // ======================= overview =======================

        List<AttentionItem> BuildAttention()
        {
            List<AttentionItem> list = new List<AttentionItem>();
            if (snapshot == null) return list;
            QuoteSnapshot s = snapshot;
            if (s.scTotal >= 0)
            {
                if (s.scTotal < 50)
                    list.Add(Att(2, "防守档 · " + s.scTotal + " 分", "低于 50 · 控制仓位", "nav", "3"));
                else if (s.scTotal >= 70)
                    list.Add(Att(1, "进攻档 · " + s.scTotal + " 分", "≥ 70 · 加仓窗口", "nav", "2"));
                else
                    list.Add(Att(0, "中性档 · " + s.scTotal + " 分", "50–70 · 以持仓为主", "nav", "3"));
            }
            if (config.alertCut && Ok(s.shPrice) && Ok(s.prevLow))
            {
                if (s.shPrice < s.prevLow)
                    list.Add(Att(2, "已跌破减仓线", "上证 " + Num(s.shPrice, "F2") + " < 昨低 " + Num(s.prevLow, "F2"), "nav", "2"));
                else
                    list.Add(Att(0, "减仓线 " + Num(s.prevLow, "F2"), "上证 " + Num(s.shPrice, "F2") + " · 未跌破", "nav", "2"));
            }
            if (config.alertAdd && Ok(s.shPrice) && Ok(s.ma20) && Ok(s.estAmount))
            {
                bool met = s.shPrice > s.ma20 && s.estAmount >= s.targetAmount;
                string detail = "量能 " + Num(s.estAmount / Math.Max(1, s.targetAmount), "F2") + "× · 20日线 " + Num(s.ma20, "F2");
                if (met) list.Add(Att(1, "加仓条件已满足", detail, "nav", "2"));
                else list.Add(Att(0, "加仓条件未达", detail, "nav", "2"));
            }
            if (config.alert1445 && s.tradingDay)
            {
                DateTime now = DateTime.Now;
                bool after = now.Hour > 14 || (now.Hour == 14 && now.Minute >= 45);
                if (after && s.phase == "交易中")
                    list.Add(Att(2, "14:45 复核", "检查量能、档位与持仓", "nav", "2"));
                else
                    list.Add(Att(0, "14:45 复核", "未到复核时点", "nav", "2"));
            }
            if (config.alertFund && s.funds != null && s.funds.Count > 0)
            {
                int n = 0; FundRow top = null; double topAbs = 0;
                foreach (FundRow f in s.funds)
                {
                    if (f == null || !Ok(f.pct)) continue;
                    if (Math.Abs(f.pct) >= config.fundAlertPct)
                    {
                        n++;
                        if (Math.Abs(f.pct) > topAbs) { topAbs = Math.Abs(f.pct); top = f; }
                    }
                }
                if (n > 0)
                    list.Add(Att(2, "持仓异动 " + n + " 只", (top == null ? "" : top.name + " " + PctText(top.pct)) + " · 阈值 ±" + config.fundAlertPct.ToString("F1", CultureInfo.InvariantCulture) + "%", "nav", "2"));
                else
                    list.Add(Att(0, "持仓异动 0 只", "阈值 ±" + config.fundAlertPct.ToString("F1", CultureInfo.InvariantCulture) + "%", "nav", "2"));
            }
            if (s.dataComplete < 5)
                list.Add(Att(2, "数据缺失 " + s.dataComplete + "/5", string.IsNullOrEmpty(s.dataMissing) ? "查看数据源" : s.dataMissing, "nav", "6"));
            else
                list.Add(Att(0, "数据完整 5/5", "行情与估值已齐", "nav", "6"));
            list.Sort(delegate(AttentionItem a, AttentionItem b) { return b.Level.CompareTo(a.Level); });
            return list;
        }

        AttentionItem Att(int level, string title, string detail, string action, string tag)
        {
            AttentionItem a = new AttentionItem();
            a.Level = level; a.Title = title; a.Detail = detail; a.Action = action; a.Tag = tag;
            return a;
        }

        float DrawOverview(Graphics g, Palette p, float cx, float cy, float cw, float ch)
        {
            float rightW = 288f;
            float gap = 14f;
            float leftW = cw - rightW - gap;
            float cardH = 150f, cardGap = 12f;
            float cardW = (leftW - cardGap * 2) / 3f;
            QuoteSnapshot s = snapshot;
            double target = config.targetAmount > 0 ? config.targetAmount : 13000;
            if (!curOffscreen && usList.Count == 0 && !usLoading) StartUsFetch();

            for (int i = 0; i < 6; i++)
            {
                float x = cx + (i % 3) * (cardW + cardGap);
                float y = cy + (i / 3) * (cardH + cardGap);
                RectangleF r = new RectangleF(x, y, cardW, cardH);
                DrawKit.Card(g, p, x, y, cardW, cardH);
                float lx = x + 18, ly = y + 14;

                if (i == 0)
                {
                    DrawKit.Left(g, "总分 / 档位", f13, p.muted, lx, ly, 120, 20, false);
                    string score = (s == null || s.scTotal < 0) ? "—" : s.scTotal.ToString(CultureInfo.InvariantCulture);
                    DrawKit.Left(g, score, f36b, p.ink, lx, y + 30, 110, 48, false);
                    if (s != null && !string.IsNullOrEmpty(s.band))
                    {
                        Color bc = s.band == "进攻" ? p.rise : (s.band == "防守" ? p.fall : p.warn);
                        Color bgs = s.band == "进攻" ? p.riseSoft : (s.band == "防守" ? p.fallSoft : p.warnSoft);
                        float pw = PillWidth(g, s.band);
                        DrawPill(g, p, s.band, bc, bgs, x + cardW - 18 - pw, ly - 2, 22);
                    }
                    string news = s == null ? "等待数据" : ("消息面 " + (s.scNews > 0 ? "+" : "") + s.scNews);
                    DrawKit.Left(g, news, f12, p.muted, lx, y + 86, cardW - 36, 18, true);
                    float trackX = lx, trackW = cardW - 36, trackY = y + 114;
                    DrawKit.FillRound(g, new RectangleF(trackX, trackY, trackW, 6), 3, p.soft);
                    if (s != null)
                    {
                        float sc = Math.Max(0, Math.Min(100, s.scTotal));
                        float fw = trackW * sc / 100f;
                        DrawKit.FillRound(g, new RectangleF(trackX, trackY, Math.Max(4, fw), 6), 3, s.scTotal < 50 ? p.fall : (s.scTotal >= 70 ? p.rise : p.warn));
                        float mx = trackX + trackW * 0.5f, m2 = trackX + trackW * 0.7f;
                        using (Pen pen = new Pen(p.card, 1.5f)) { g.DrawLine(pen, mx, trackY - 2, mx, trackY + 8); g.DrawLine(pen, m2, trackY - 2, m2, trackY + 8); }
                        DrawKit.Left(g, "50", f11, p.muted, mx - 8, trackY + 8, 22, 16, false);
                        DrawKit.Left(g, "70", f11, p.muted, m2 - 8, trackY + 8, 22, 16, false);
                    }
                }
                else if (i == 1)
                {
                    bool narrow = cardW < 200;
                    DrawKit.Left(g, "上证指数", f13, p.muted, lx, ly, 110, 20, false);
                    double sh = s == null ? double.NaN : s.shPrice;
                    if (s != null) DrawKit.Right(g, PctText(s.shPct), f13b, UpDownColor(p, s.shPct), x + cardW - 92, ly - 1, 74, 22, false);
                    DrawKit.Left(g, Num(sh, "F2"), narrow ? f24b : f28b, p.ink, lx, y + 34, cardW - 36, 40, false);
                    string lowLine = s == null ? "昨低 — · 20日线 —" : (narrow ? ("昨低 " + Num(s.prevLow, "F2") + " · 20线 " + Num(s.ma20, "F2")) : ("昨低 " + Num(s.prevLow, "F2") + " · 20日线 " + Num(s.ma20, "F2")));
                    DrawKit.Left(g, lowLine, narrow ? f11 : f12, p.muted, lx, y + 82, cardW - 36, 18, true);
                    double spMn = double.MaxValue, spMx = double.MinValue;
                    for (int si = 0; si < shSeries.Count; si++) { if (shSeries[si] < spMn) spMn = shSeries[si]; if (shSeries[si] > spMx) spMx = shSeries[si]; }
                    if (shSeries.Count >= 3 && spMx - spMn > 0.01)
                        DrawSpark(g, shSeries, new RectangleF(lx, y + 106, cardW - 36, 30), s != null ? UpDownColor(p, s.shPct) : p.muted, p.line);
                    else
                        DrawKit.Left(g, "分时轨迹待积累（≥3 点）", f10, p.muted, lx, y + 114, cardW - 36, 16, true);
                }
                else if (i == 2)
                {
                    DrawKit.Left(g, "量能", f13, p.muted, lx, ly, 120, 20, false);
                    double est = s == null ? double.NaN : s.estAmount;
                    DrawKit.Left(g, FmtAmount(est), f24b, p.ink, lx, y + 34, cardW - 36, 34, true);
                    double ratio = (s != null && target > 0 && Ok(est)) ? est / target : double.NaN;
                    string sub = Ok(ratio) ? (ratio.ToString("F2", CultureInfo.InvariantCulture) + "× 目标") : "等待数据";
                    DrawKit.Left(g, sub, f12, p.muted, lx, y + 82, cardW - 36, 18, false);
                    float trackX = lx, trackW = cardW - 36, trackY = y + 114;
                    DrawKit.FillRound(g, new RectangleF(trackX, trackY, trackW, 6), 3, p.soft);
                    if (Ok(ratio))
                    {
                        float fr = (float)Math.Max(0, Math.Min(1.05, ratio / 1.05));
                        DrawKit.FillRound(g, new RectangleF(trackX, trackY, Math.Max(4, trackW * fr), 6), 3, p.accent);
                        float mx = trackX + trackW / 1.05f;
                        using (Pen pen = new Pen(p.card, 1.5f)) g.DrawLine(pen, mx, trackY - 2, mx, trackY + 8);
                    }
                    DrawKit.Right(g, "目标 " + FmtAmount(target), f11, p.muted, trackX, trackY + 10, trackW, 16, false);
                }
                else if (i == 3)
                {
                    DrawKit.Left(g, "赚钱效应", f13, p.muted, lx, ly, 120, 20, false);
                    double up = s == null ? 0 : s.up, down = s == null ? 0 : s.down;
                    bool has = up + down > 0;
                    double ratio = has ? up / (up + down) * 100.0 : double.NaN;
                    DrawKit.Left(g, has ? ratio.ToString("F0", CultureInfo.InvariantCulture) + "%" : "—", f28b, p.ink, lx, y + 32, 110, 42, false);
                    string udText = !has ? "涨跌家数暂缺" : (cardW < 200 ? ("涨 " + up.ToString("N0", CultureInfo.InvariantCulture) + " · 跌 " + down.ToString("N0", CultureInfo.InvariantCulture)) : ("涨 " + up.ToString("N0", CultureInfo.InvariantCulture) + " 家 · 跌 " + down.ToString("N0", CultureInfo.InvariantCulture) + " 家"));
                    DrawKit.Left(g, udText, f12, p.muted, lx, y + 82, cardW - 36, 18, true);
                    float trackX = lx, trackW = cardW - 36, trackY = y + 114;
                    DrawKit.FillRound(g, new RectangleF(trackX, trackY, trackW, 6), 3, p.fallSoft);
                    if (has)
                    {
                        float fw = trackW * (float)(up / (up + down));
                        DrawKit.FillRound(g, new RectangleF(trackX, trackY, Math.Max(3, fw), 6), 3, p.rise);
                    }
                    using (Pen pen = new Pen(p.card, 1.5f)) g.DrawLine(pen, trackX + trackW * 0.5f, trackY - 2, trackX + trackW * 0.5f, trackY + 8);
                }
                else if (i == 4)
                {
                    DrawKit.Left(g, "涨跌停 / 情绪", f13, p.muted, lx, ly, 120, 20, false);
                    DrawKit.Right(g, "明细 →", f11, p.accent, x + cardW - 66, ly + 1, 48, 18, false);
                    if (hoverKey == "open_limit_pool|") DrawKit.StrokeRound(g, new RectangleF(x + 0.5f, y + 0.5f, cardW - 1, cardH - 1), 16, p.accent, 1.2f);
                    AddHit(x, y, cardW, cardH, "open_limit_pool", "");
                    double zt = s == null ? double.NaN : s.zt;
                    double dt = s == null ? double.NaN : s.dt;
                    float colW = (cardW - 36) / 2f;
                    DrawKit.Left(g, "涨停", f12, p.muted, lx, y + 42, colW - 8, 18, false);
                    DrawKit.Left(g, Num(zt, "F0"), f24b, Ok(zt) ? p.rise : p.muted, lx, y + 58, colW - 8, 30, false);
                    using (Pen pen = new Pen(p.line, 1f)) g.DrawLine(pen, lx + colW - 7, y + 44, lx + colW - 7, y + 84);
                    DrawKit.Left(g, "跌停", f12, p.muted, lx + colW, y + 42, colW, 18, false);
                    DrawKit.Left(g, Num(dt, "F0"), f24b, Ok(dt) ? p.fall : p.muted, lx + colW, y + 58, colW, 30, false);
                    string sub = s == null ? "等待数据" : ("情绪分 " + s.scMood + "/15 · 四线 " + s.scLines + "/15");
                    DrawKit.Left(g, sub, f11, p.muted, lx, y + 95, cardW - 36, 18, true);
                    float trackX = lx, trackW = cardW - 36, trackY = y + 124;
                    DrawKit.FillRound(g, new RectangleF(trackX, trackY, trackW, 6), 3, p.soft);
                    if (s != null)
                    {
                        float fw = trackW * Math.Max(0, Math.Min(1f, s.scMood / 15f));
                        DrawKit.FillRound(g, new RectangleF(trackX, trackY, Math.Max(4, fw), 6), 3, p.accent);
                    }
                }
                else if (i == 5)
                {
                    DrawKit.Left(g, "持仓", f13, p.muted, lx, ly, 120, 20, false);
                    double total = pstate.TotalAmount;
                    DrawKit.Left(g, Money(total), f24b, p.ink, lx, y + 34, cardW - 36, 34, true);
                    double today = s == null ? double.NaN : s.fundsTodayPnl;
                    double pct = double.NaN;
                    if (Ok(today) && Ok(total))
                    {
                        double baseV = total - today;
                        if (baseV > 0.01) pct = today / baseV * 100.0;
                    }
                    Color tc = UpDownColor(p, today);
                    string line = Ok(today) ? ("今日 " + Signed(today, 2) + " (" + PctText(pct) + ")") : "今日 —";
                    DrawKit.Left(g, line, f12, tc, lx, y + 82, cardW - 36, 18, true);
                    // allocation bar
                    float trackX = lx, trackW = cardW - 36, trackY = y + 114;
                    DrawKit.FillRound(g, new RectangleF(trackX, trackY, trackW, 6), 3, p.soft);
                    if (total > 0.005 && pstate.ActiveFunds.Count > 0)
                    {
                        Color[] shades = { p.accent, p.accent2, UiTheme.A(p.accent, 120), p.muted, p.strong };
                        float xcur = trackX;
                        for (int k = 0; k < pstate.ActiveFunds.Count && k < 8; k++)
                        {
                            FundPosition fp = PortfolioStore.GetPosition(pstate, pstate.ActiveFunds[k].code);
                            if (fp == null) continue;
                            float fw = trackW * (float)(fp.amount / total);
                            if (fw < 1.5f) continue;
                            using (SolidBrush b = new SolidBrush(shades[k % shades.Length]))
                                g.FillRectangle(b, xcur, trackY, Math.Max(1f, fw - 1f), 6);
                            xcur += fw;
                        }
                    }
                    DrawKit.Left(g, cardW < 200 ? "今日估算 · 点击查看" : "今日估算 · 点击查看持仓", f11, p.muted, lx, trackY + 10, trackW, 16, false);
                    AddHit(x, y, cardW, cardH, "goto", "holdings");
                }
            }

            // attention card
            float ax = cx + leftW + gap, ay = cy, aw = rightW, ah = 252f;
            DrawKit.Card(g, p, ax, ay, aw, ah);
            DrawKit.Left(g, "今日关注", f15b, p.ink, ax + 18, ay + 14, 120, 24, false);
            DrawBtn(g, p, "操作单 →", ax + 92, ay + 11, 62, 26, "ghost", "goto", "plan");
            List<AttentionItem> atts = BuildAttention();
            int warns = 0;
            foreach (AttentionItem a in atts) if (a.Level >= 2) warns++;
            if (atts.Count == 0)
            {
                DrawKit.Center(g, "等待首次刷新", f13, p.muted, ax, ay + 90, aw, 60, false);
            }
            else
            {
                string pill = warns > 0 ? (warns + " 项预警") : "暂无预警";
                Color pfg = warns > 0 ? p.warn : p.muted;
                Color pbg = warns > 0 ? p.warnSoft : p.soft;
                float pw = PillWidth(g, pill);
                DrawPill(g, p, pill, pfg, pbg, ax + aw - 18 - pw, ay + 15, 22);
                int show = Math.Min(4, atts.Count);
                float ry = ay + 50;
                float rh = (ah - 62) / 4f;
                for (int i = 0; i < show; i++)
                {
                    AttentionItem a = atts[i];
                    RectangleF rr = new RectangleF(ax + 10, ry + i * rh, aw - 20, rh - 4);
                    bool hov = hoverKey == (a.Action + "|" + a.Tag);
                    if (hov) DrawKit.FillRound(g, rr, 10, p.soft);
                    Color dot = a.Level >= 2 ? p.warn : (a.Level == 1 ? p.accent : p.muted);
                    using (SolidBrush b = new SolidBrush(dot)) g.FillEllipse(b, ax + 18, ry + i * rh + 16, 8, 8);
                    DrawKit.Left(g, a.Title, f13b, p.ink, ax + 34, ry + i * rh + 6, aw - 62, 20, true);
                    DrawKit.Left(g, a.Detail, f11, p.muted, ax + 34, ry + i * rh + 26, aw - 58, 18, true);
                    if (!string.IsNullOrEmpty(a.Action)) AddHit(rr.X, rr.Y, rr.Width, rr.Height, a.Action, a.Tag);
                }
            }

            // US market card (between attention and data source)
            float ux = ax, uy = ay + ah + 12f, uw = rightW, uh = 184f;
            DrawKit.Card(g, p, ux, uy, uw, uh);
            DrawKit.Left(g, "美股市场", f15b, p.ink, ux + 18, uy + 14, 130, 24, false);
            DrawKit.Right(g, "美东 · 腾讯行情", f11, p.muted, ux + uw - 168, uy + 17, 150, 20, true);
            string[] uic = { "NDX", "SPX", "DJI" };
            for (int k = 0; k < uic.Length; k++)
            {
                string cd = uic[k];
                UsQuote u = FindUs(cd);
                string nm = UsMarketService.NameOf(cd);
                float ry = uy + 44 + k * 30f;
                string stag = "us|" + cd + "|" + nm + "|index|美股指数|0";
                if (hoverKey == ("open_security|" + stag)) DrawKit.FillRound(g, new RectangleF(ux + 10, ry, uw - 20, 28), 8, p.soft);
                DrawKit.Left(g, nm, f13, p.ink2, ux + 18, ry, 100, 28, false);
                DrawKit.Right(g, u == null ? "—" : Num(u.price, u.price >= 1000 ? "F2" : "F2"), f13b, p.ink, ux + 122, ry, 92, 28, false);
                double upct = u == null ? double.NaN : u.pct;
                DrawKit.Right(g, PctText(upct), f13b, UpDownColor(p, upct), ux + uw - 82, ry, 64, 28, false);
                AddHit(ux + 10, ry, uw - 20, 28, "open_security", stag);
            }
            string[] ust = { "NVDA", "AAPL", "TSLA" };
            float chipW = (uw - 36 - 12) / 3f;
            for (int k = 0; k < ust.Length; k++)
            {
                string cd = ust[k];
                UsQuote u = FindUs(cd);
                string nm = UsMarketService.NameOf(cd);
                float chx = ux + 18 + k * (chipW + 6), chy = uy + 144;
                string stag = "us|" + cd + "|" + nm + "|stock|美股|0";
                bool hov = hoverKey == ("open_security|" + stag);
                DrawKit.FillRound(g, new RectangleF(chx, chy, chipW, 28), 9, hov ? p.accentSoft : p.soft);
                double upct = u == null ? double.NaN : u.pct;
                string ct = nm + " " + PctText(upct);
                DrawKit.Center(g, ct, f11b, UpDownColor(p, upct), chx, chy, chipW, 28, false);
                AddHit(chx, chy, chipW, 28, "open_security", stag);
            }

            // score breakdown
            float sy = cy + (cardH * 2 + cardGap) + 14f;
            float scH = 146f;
            DrawKit.Card(g, p, cx, sy, leftW, scH);
            DrawKit.Left(g, "分数拆解", f15b, p.ink, cx + 18, sy + 14, 120, 24, false);
            string note = (s != null && s.dataComplete < 5) ? ("缺失 " + s.dataMissing) : "满分 100";
            DrawKit.Right(g, note, f11, p.muted, cx + leftW - 250, sy + 16, 232, 22, true);
            if (s != null && s.scTotal >= 0)
            {
                string[] labels = { "趋势", "量能", "赚钱", "情绪", "四线", "消息" };
                double[] vals = { s.scTrend, s.scVol, s.scBreadth, s.scMood, s.scLines, s.scNews };
                int[] maxs = { 25, 25, 20, 15, 15, 15 };
                float cellW = (leftW - 36 - 24) / 3f;
                for (int i = 0; i < 6; i++)
                {
                    float cxp = cx + 18 + (i % 3) * (cellW + 12);
                    float cyp = sy + 46 + (i / 3) * 50;
                    DrawKit.Left(g, labels[i], f13, p.ink2, cxp, cyp, 70, 20, false);
                    string vt = i == 5 ? ((vals[i] > 0 ? "+" : "") + vals[i].ToString("F0", CultureInfo.InvariantCulture)) : vals[i].ToString("F0", CultureInfo.InvariantCulture) + " / " + maxs[i];
                    DrawKit.Right(g, vt, f13b, p.ink, cxp + cellW - 90, cyp, 90, 20, false);
                    float tx = cxp, tw = cellW, ty = cyp + 28;
                    DrawKit.FillRound(g, new RectangleF(tx, ty, tw, 6), 3, p.soft);
                    if (i == 5)
                    {
                        float center = tx + tw / 2f;
                        using (Pen pen = new Pen(p.line, 1f)) g.DrawLine(pen, center, ty - 2, center, ty + 8);
                        float frac = (float)Math.Max(-1f, Math.Min(1f, vals[i] / 15.0));
                        float fw = Math.Abs(frac) * tw / 2f;
                        if (fw > 1)
                            DrawKit.FillRound(g, new RectangleF(frac >= 0 ? center : center - fw, ty, Math.Max(2, fw), 6), 3, frac >= 0 ? p.rise : p.fall);
                    }
                    else
                    {
                        float frac = (float)Math.Max(0, Math.Min(1, vals[i] / maxs[i]));
                        if (frac > 0.005f)
                            DrawKit.FillRound(g, new RectangleF(tx, ty, Math.Max(4, tw * frac), 6), 3, p.accent);
                    }
                }
            }
            else
            {
                DrawKit.Center(g, "等待数据", f13, p.muted, cx, sy + 70, leftW, 60, false);
            }

            // message card sits between score breakdown and boards (visible on first screen)
            float my = sy + scH + 12f;
            DrawOverviewMessage(g, p, cx, my, leftW);

            // boards
            float by = my + 128f + 12f;
            float bh = 204f;
            DrawKit.Card(g, p, cx, by, leftW, bh);
            DrawKit.Left(g, "行业与概念", f15b, p.ink, cx + 18, by + 14, 140, 24, false);
            string bs = s != null && !string.IsNullOrEmpty(s.boardSource) ? s.boardSource : "行业板块";
            DrawKit.Right(g, bs, f11, p.muted, cx + leftW - 220, by + 16, 202, 22, true);
            DrawBoardsColumns(g, p, s, cx + 18, by + 44, leftW - 36);

            // right bottom: data + top5
            float dx = ax, dy = uy + uh + 12f, dw = rightW, dh = 380f;
            DrawKit.Card(g, p, dx, dy, dw, dh);
            DrawKit.Left(g, "数据源与持仓 Top 5", f15b, p.ink, dx + 18, dy + 14, dw - 36, 24, false);
            float infoY = dy + 48;
            string completeTxt = s == null ? "—" : (s.dataComplete + " / 5");
            DrawInfoRow(g, p, dx + 18, infoY, dw - 36, "完整度", completeTxt, s != null && s.dataComplete < 5 ? p.warn : p.ink2);
            infoY += 22;
            DrawInfoRow(g, p, dx + 18, infoY, dw - 36, "来源", s == null ? "—" : s.sourceSummary, p.ink2);
            infoY += 22;
            DrawInfoRow(g, p, dx + 18, infoY, dw - 36, "同花顺", s == null ? "—" : s.thsStatus, p.ink2);
            infoY += 22;
            DrawInfoRow(g, p, dx + 18, infoY, dw - 36, "警告", (s == null || string.IsNullOrEmpty(s.warnings)) ? "无" : s.warnings, (s != null && !string.IsNullOrEmpty(s.warnings)) ? p.warn : p.muted);
            DrawKit.HLine(g, p.line, dx + 18, dy + 146, dx + dw - 18);
            DrawKit.Left(g, "持仓 Top 5", f12, p.muted, dx + 18, dy + 156, 120, 20, false);

            List<PortfolioFund> sorted = new List<PortfolioFund>(pstate.ActiveFunds);
            sorted.Sort(delegate(PortfolioFund a, PortfolioFund b)
            {
                FundPosition pa = PortfolioStore.GetPosition(pstate, a.code);
                FundPosition pb = PortfolioStore.GetPosition(pstate, b.code);
                return (pb == null ? 0 : pb.amount).CompareTo(pa == null ? 0 : pa.amount);
            });
            if (sorted.Count == 0)
            {
                DrawKit.Center(g, "还没有持仓", f13, p.muted, dx, dy + 230, dw, 60, false);
            }
            else
            {
                float ty = dy + 178;
                float rh = 38f;
                for (int i = 0; i < sorted.Count && i < 5; i++)
                {
                    PortfolioFund f = sorted[i];
                    FundPosition fp = PortfolioStore.GetPosition(pstate, f.code);
                    FundRow fr = FindFundRow(f.code);
                    RectangleF rr = new RectangleF(dx + 10, ty + i * rh, dw - 20, rh - 4);
                    bool hov = hoverKey == ("overview_fund|" + f.code);
                    if (hov) DrawKit.FillRound(g, rr, 10, p.soft);
                    DrawKit.Left(g, f.name, f13, p.ink, dx + 18, ty + i * rh + 1, dw - 160, 20, true);
                    DrawKit.Left(g, f.code + " · " + BasisText(fr, f), f11, p.muted, dx + 18, ty + i * rh + 19, dw - 160, 16, true);
                    DrawKit.Right(g, fp == null ? "—" : fp.amount.ToString("N2", CultureInfo.InvariantCulture), f12b, p.ink, dx + dw - 142, ty + i * rh + 10, 72, 22, false);
                    double pct = fr == null ? double.NaN : fr.pct;
                    DrawKit.Right(g, PctText(pct), f12b, UpDownColor(p, pct), dx + dw - 68, ty + i * rh + 10, 56, 22, false);
                    AddHit(dx + 10, ty + i * rh, dw - 20, rh - 4, "overview_fund", f.code);
                }
            }
            return Math.Max(by + bh, dy + dh);
        }

        UsQuote FindUs(string code)
        {
            for (int i = 0; i < usList.Count; i++)
                if (string.Equals(usList[i].code, code, StringComparison.OrdinalIgnoreCase)) return usList[i];
            return null;
        }

        void DrawInfoRow(Graphics g, Palette p, float x, float y, float w, string label, string value, Color vc)
        {
            DrawKit.Left(g, label, f11, p.muted, x, y, 48, 20, false);
            DrawKit.Left(g, value, f12, vc, x + 52, y, w - 52, 20, true);
        }

        void DrawBoardsColumns(Graphics g, Palette p, QuoteSnapshot s, float x, float y, float w)
        {
            float colW = (w - 16) / 2f;
            for (int col = 0; col < 2; col++)
            {
                float cxp = x + col * (colW + 16);
                string head = col == 0 ? "行业" : "概念";
                DrawKit.Left(g, head, f11, p.muted, cxp, y, 80, 18, false);
                List<BoardRow> top = s == null ? null : (col == 0 ? s.indTop : s.conTop);
                List<BoardRow> bot = s == null ? null : (col == 0 ? s.indBot : s.conBot);
                List<BoardRow> rows = new List<BoardRow>();
                if (top != null) for (int i = 0; i < top.Count && i < 3; i++) rows.Add(top[i]);
                if (bot != null) for (int i = 0; i < bot.Count && rows.Count < 5; i++) rows.Add(bot[i]);
                if (rows.Count == 0)
                {
                    DrawKit.Left(g, "暂无板块数据", f12, p.muted, cxp, y + 24, colW, 20, false);
                    continue;
                }
                for (int i = 0; i < rows.Count && i < 5; i++)
                {
                    BoardRow r = rows[i];
                    float ry = y + 22 + i * 26;
                    DrawKit.Left(g, r.name, f12, p.ink2, cxp, ry, colW - 66, 20, true);
                    DrawKit.Right(g, PctText(r.pct), f12b, UpDownColor(p, r.pct), cxp + colW - 62, ry, 62, 20, false);
                }
            }
        }

        // ======================= holdings =======================

        float DrawHoldings(Graphics g, Palette p, float cx, float cy, float cw, float ch)
        {
            QuoteSnapshot s = snapshot;
            float kg = 12f, kh = 88f;
            float kw = (cw - kg * 3) / 4f;
            double total = pstate.TotalAmount;
            double today = s == null ? double.NaN : s.fundsTodayPnl;
            double profit = pstate.TotalProfit;
            double yesterday = pstate.TotalYesterday;
            double todayPct = double.NaN;
            if (Ok(today) && Ok(total) && total - today > 0.01) todayPct = today / (total - today) * 100.0;
            double profitPct = (total - profit) > 0.01 ? profit / (total - profit) * 100.0 : double.NaN;
            string baseDate = string.IsNullOrEmpty(config.holdingsBaseDate) ? portfolio.openingDate : config.holdingsBaseDate;

            for (int i = 0; i < 4; i++)
            {
                float x = cx + i * (kw + kg);
                DrawKit.Card(g, p, x, cy, kw, kh);
                DrawKit.Left(g, new string[] { "总金额", "今日估算", "持有收益", "昨日收益" }[i], f12, p.muted, x + 16, cy + 10, kw - 32, 18, false);
                string val = "—"; Color vc = p.ink; string sub = "";
                if (i == 0)
                {
                    val = Money(total);
                    sub = pstate.ActiveFunds.Count + " 只 · 基准 " + baseDate;
                }
                else if (i == 1)
                {
                    if (s != null && pstate.ActiveFunds.Count > 0) { val = Signed(today, 2); vc = UpDownColor(p, today); sub = PctText(todayPct) + " · 盘中估算"; }
                    else sub = "等待数据";
                }
                else if (i == 2)
                {
                    val = Signed(profit, 2); vc = UpDownColor(p, profit);
                    sub = "收益率 " + PctText(profitPct);
                }
                else
                {
                    val = Signed(yesterday, 2); vc = UpDownColor(p, yesterday); sub = "基准口径";
                }
                DrawKit.Left(g, val, f24b, vc, x + 16, cy + 30, kw - 32, 32, true);
                DrawKit.Left(g, sub, f11, p.muted, x + 16, cy + 62, kw - 32, 16, true);
            }

            int n = pstate.ActiveFunds.Count;
            float listH = Math.Max(612f, 104f + n * 42f + 12f);
            float top = cy + kh + 14f;
            float gap = 14f;
            float leftW = (float)Math.Floor(cw * 0.45f);
            if (leftW < 390f) leftW = 390f;
            if (leftW > cw - 330f) leftW = cw - 330f;
            if (leftW < 300f) leftW = cw * 0.45f;
            float rightW = cw - leftW - gap;
            DrawHoldingsList(g, p, cx, top, leftW, listH);
            DrawHoldingDetail(g, p, cx + leftW + gap, top, rightW, listH);
            float extraY = top + listH + 14f;
            V22DrawHoldingsExtra(g, p, cx, extraY, cw);
            return extraY + 318f;
        }

        void DrawHoldingsList(Graphics g, Palette p, float x, float y, float w, float h)
        {
            DrawKit.Card(g, p, x, y, w, h);
            DrawKit.Left(g, "持仓列表", f15b, p.ink, x + 18, y + 14, 90, 24, false);
            float cx0 = x + 18 + DrawKit.Measure(g, "持仓列表", f15b) + 8;
            DrawPill(g, p, pstate.ActiveFunds.Count.ToString(CultureInfo.InvariantCulture), p.muted, p.soft, cx0, y + 15, 22);

            float addW = 96f, archW = 88f;
            DrawBtn(g, p, "＋ 添加基金", x + w - 18 - addW, y + 12, addW, 30, "accent", "fund_add", "");
            DrawBtn(g, p, "归档 " + pstate.ArchivedFunds.Count, x + w - 18 - addW - 8 - archW, y + 12, archW, 30, "ghost", "archive_manage", "");

            if (pstate.ActiveFunds.Count == 0)
            {
                DrawKit.Center(g, "还没有持仓", f15b, p.ink2, x, y + 150, w, 30, false);
                DrawKit.Center(g, "点击右上角「添加基金」录入支付宝持仓", f12, p.muted, x, y + 184, w, 24, false);
                DrawBtn(g, p, "添加基金", x + w / 2f - 50, y + 224, 100, 34, "accent", "fund_add", "");
                return;
            }

            // allocation bar by group
            double total = pstate.TotalAmount;
            List<string> groups = new List<string>();
            List<double> sums = new List<double>();
            foreach (PortfolioFund f in pstate.ActiveFunds)
            {
                FundPosition fp = PortfolioStore.GetPosition(pstate, f.code);
                if (fp == null) continue;
                string grp = string.IsNullOrEmpty(f.group) ? "其他" : f.group;
                int idx = groups.IndexOf(grp);
                if (idx < 0) { groups.Add(grp); sums.Add(fp.amount); }
                else sums[idx] += fp.amount;
            }
            // aggregate beyond top 4 into 其他
            if (groups.Count > 4)
            {
                double rest = 0;
                for (int i = 4; i < sums.Count; i++) rest += sums[i];
                groups.RemoveRange(4, groups.Count - 4);
                sums.RemoveRange(4, sums.Count - 4);
                int oi = groups.IndexOf("其他");
                if (oi >= 0) sums[oi] += rest;
                else { groups.Add("其他"); sums.Add(rest); }
            }
            // sort desc
            for (int i = 0; i < groups.Count; i++)
                for (int j = i + 1; j < groups.Count; j++)
                    if (sums[j] > sums[i])
                    {
                        double ts = sums[i]; sums[i] = sums[j]; sums[j] = ts;
                        string tg = groups[i]; groups[i] = groups[j]; groups[j] = tg;
                    }
            Color[] shades = { p.accent, p.accent2, UiTheme.A(p.accent, 120), p.muted, UiTheme.A(p.muted, 110) };
            float barX = x + 18, barY = y + 58, barW = w - 36;
            if (total > 0.005)
            {
                float cur = barX;
                for (int i = 0; i < groups.Count; i++)
                {
                    float fw = barW * (float)(sums[i] / total);
                    if (fw < 1f) continue;
                    float drawW = Math.Max(1f, fw - (i < groups.Count - 1 ? 2f : 0f));
                    DrawKit.FillRound(g, new RectangleF(cur, barY, drawW, 10), 5, shades[i % shades.Length]);
                    cur += fw;
                }
            }
            float legX = barX, legY = y + 74;
            for (int i = 0; i < groups.Count; i++)
            {
                double pct = total > 0.005 ? sums[i] / total * 100.0 : 0;
                string txt = groups[i] + " " + pct.ToString("F0", CultureInfo.InvariantCulture) + "%";
                float tw = DrawKit.Measure(g, txt, f11) + 14;
                if (legX + tw > x + w - 14) break;
                using (SolidBrush b = new SolidBrush(shades[i % shades.Length])) g.FillEllipse(b, legX, legY + 6, 6, 6);
                DrawKit.Left(g, txt, f11, p.muted, legX + 10, legY, tw, 18, false);
                legX += tw + 8;
            }

            float startY = y + 102;
            float rowH = 42f;
            for (int i = 0; i < pstate.ActiveFunds.Count; i++)
            {
                PortfolioFund f = pstate.ActiveFunds[i];
                FundPosition fp = PortfolioStore.GetPosition(pstate, f.code);
                FundRow fr = FindFundRow(f.code);
                float ry = startY + i * rowH;
                RectangleF rr = new RectangleF(x + 10, ry, w - 20, rowH - 2);
                bool sel = selectedFund == f.code;
                bool hov = hoverKey == ("select_fund|" + f.code);
                if (sel) DrawKit.FillRound(g, rr, 10, p.accentSoft);
                else if (hov) DrawKit.FillRound(g, rr, 10, p.soft);
                DrawKit.Left(g, f.name, f13b, p.ink, x + 18, ry + 3, w - 202, 20, true);
                string sub = f.code + " · " + BasisText(fr, f);
                DrawKit.Left(g, sub, f11, p.muted, x + 18, ry + 20, w - 202, 18, true);
                double amt = fp == null ? 0 : fp.amount;
                DrawKit.Right(g, amt.ToString("N2", CultureInfo.InvariantCulture), f12b, p.ink, x + w - 166, ry + 5, 78, 20, false);
                double pct = fr == null ? double.NaN : fr.pct;
                // mini pct bar
                float mbX = x + w - 164, mbY = ry + 26, mbW = 76, mbH = 5;
                DrawKit.FillRound(g, new RectangleF(mbX, mbY, mbW, mbH), 2.5f, p.soft);
                if (Ok(pct))
                {
                    float frac = (float)Math.Max(-1, Math.Min(1, pct / 5.0));
                    float center = mbX + mbW / 2f;
                    float fw = Math.Abs(frac) * mbW / 2f;
                    if (fw > 1) DrawKit.FillRound(g, new RectangleF(frac >= 0 ? center : center - fw, mbY, fw, mbH), 2.5f, frac >= 0 ? p.rise : p.fall);
                    using (Pen pen = new Pen(p.card, 1f)) g.DrawLine(pen, center, mbY - 1, center, mbY + mbH + 1);
                }
                // pct pill
                Color pc = UpDownColor(p, pct);
                Color pbg = !Ok(pct) || Math.Abs(pct) < 0.0001 ? p.soft : (pct > 0 ? p.riseSoft : p.fallSoft);
                RectangleF pr = new RectangleF(x + w - 78, ry + 8, 66, 22);
                DrawKit.FillRound(g, pr, 11, pbg);
                DrawKit.Center(g, PctText(pct), f12b, pc, pr.X, pr.Y, pr.Width, pr.Height, false);
                AddHit(x + 10, ry, w - 20, rowH - 2, "select_fund", f.code);
            }
        }

        void DrawHoldingDetail(Graphics g, Palette p, float x, float y, float w, float h)
        {
            DrawKit.Card(g, p, x, y, w, h);
            PortfolioFund fund = PortfolioStore.FindFund(portfolio, selectedFund);
            if (fund == null)
            {
                DrawKit.Center(g, "选择一只基金查看穿透与交易", f15, p.muted, x, y + 180, w, 30, false);
                return;
            }
            FundPosition pos = PortfolioStore.GetPosition(pstate, fund.code);
            FundRow row = FindFundRow(fund.code);
            double amt = pos == null ? 0 : pos.amount;
            double hp = pos == null ? 0 : pos.holdingProfit;

            DrawKit.Left(g, fund.name, f18b, p.ink, x + 20, y + 14, w - 40, 28, true);
            DrawKit.Left(g, fund.code + " · " + (string.IsNullOrEmpty(fund.group) ? "其他" : fund.group), f12, p.muted, x + 20, y + 44, w - 40, 18, true);
            float bx = x + 20, by = y + 64;
            DrawBtn(g, p, "加仓", bx, by, 54, 30, "accent", "trade_buy", fund.code); bx += 62;
            DrawBtn(g, p, "减仓", bx, by, 54, 30, "soft", "trade_sell", fund.code); bx += 62;
            DrawBtn(g, p, "卖出", bx, by, 54, 30, "soft", "trade_sellall", fund.code); bx += 62;
            DrawBtn(g, p, "编辑", bx, by, 48, 30, "ghost", "fund_edit", fund.code); bx += 56;
            DrawBtn(g, p, "交易记录", bx, by, 78, 30, "ghost", "fund_history", fund.code);
            DrawKit.HLine(g, p.line, x + 20, y + 104, x + w - 20);

            double pct = row == null ? double.NaN : row.pct;
            double today = Ok(pct) ? amt * pct / 100.0 : double.NaN;
            DrawKit.Left(g, "盘中估算", f12, p.muted, x + 20, y + 112, 120, 18, false);
            Color pc = UpDownColor(p, pct);
            DrawKit.Left(g, PctText(pct), f36b, Ok(pct) ? pc : p.muted, x + 20, y + 130, 230, 46, false);
            DrawKit.Left(g, Ok(today) ? (Signed(today, 2) + " 元") : "—", f14b, Ok(today) ? pc : p.muted, x + 20, y + 178, 230, 22, false);
            float ix = x + w - 246;
            DrawKit.Right(g, "持仓金额", f11, p.muted, ix, y + 116, 100, 18, false);
            DrawKit.Left(g, Money(amt), f13b, p.ink, ix + 106, y + 114, 120, 22, false);
            DrawKit.Right(g, "持有收益", f11, p.muted, ix, y + 140, 100, 18, false);
            DrawKit.Left(g, Signed(hp, 2), f13b, UpDownColor(p, hp), ix + 106, y + 138, 120, 22, false);
            DrawKit.Right(g, "估值来源", f11, p.muted, ix, y + 164, 100, 18, false);
            DrawKit.Left(g, BasisText(row, fund), f11, p.ink2, ix + 106, y + 162, 120, 20, true);
            DrawKit.HLine(g, p.line, x + 20, y + 208, x + w - 20);

            DrawKit.Left(g, "前十大持仓", f14b, p.ink, x + 20, y + 218, 140, 24, false);
            HoldingsEntry he = GetHoldings(fund.lookthroughCode);
            string report = he != null && !string.IsNullOrEmpty(he.reportDate) ? ("报告期 " + he.reportDate) : "";
            DrawKit.Right(g, report, f11, p.muted, x + w - 200, y + 220, 180, 20, true);
            float ty = y + 248;
            if (he != null && he.items != null && he.items.Count > 0)
            {
                double sumW = 0;
                for (int i = 0; i < he.items.Count; i++) sumW += he.items[i].weight;
                for (int i = 0; i < he.items.Count && i < 10; i++)
                {
                    HoldingItem it = he.items[i];
                    float iy = ty + i * 21;
                    string smk = StockMarketFor(it.code);
                    string stag = smk == null ? "" : (smk + "|" + it.code + "|" + it.name + "|stock|A股|2");
                    if (smk != null)
                    {
                        if (hoverKey == ("open_security|" + stag)) DrawKit.FillRound(g, new RectangleF(x + 14, iy, w - 28, 20), 6, p.soft);
                        AddHit(x + 14, iy, w - 28, 20, "open_security", stag);
                    }
                    DrawKit.Left(g, it.code, f10, p.muted, x + 20, iy, 56, 18, false);
                    DrawKit.Left(g, it.name, f12, p.ink2, x + 76, iy, w - 300, 20, true);
                    DrawKit.Right(g, it.weight.ToString("F2", CultureInfo.InvariantCulture) + "%", f12, p.ink, x + w - 230, iy, 56, 20, false);
                    float barX = x + w - 164, barW = 146;
                    DrawKit.FillRound(g, new RectangleF(barX, iy + 8, barW, 5), 2.5f, p.soft);
                    float fw = barW * (float)Math.Max(0, Math.Min(1, it.weight / 15.0));
                    if (fw > 1) DrawKit.FillRound(g, new RectangleF(barX, iy + 8, Math.Max(2, fw), 5), 2.5f, p.accent);
                }
                DrawKit.HLine(g, p.line, x + 20, y + 500, x + w - 20);
                DrawKit.Left(g, "覆盖权重 " + sumW.ToString("F2", CultureInfo.InvariantCulture) + "%" + (!string.IsNullOrEmpty(fund.etfCode) ? " · 场内回退 " + fund.etfCode : ""), f11, p.muted, x + 20, y + 474, w - 40, 18, true);
            }
            else
            {
                string emptyTxt;
                if (fund.code == "016452") emptyTxt = "纳指100 QDII · 按纳指指数代理估算，无个股穿透";
                else if (string.IsNullOrEmpty(fund.lookthroughCode) && !string.IsNullOrEmpty(fund.etfCode)) emptyTxt = "按场内 ETF 实时涨跌估算，无个股穿透";
                else emptyTxt = "暂无前十大明细（下一次刷新自动抓取）";
                DrawKit.Left(g, emptyTxt, f12, p.muted, x + 20, ty + 8, w - 40, 20, true);
                if (!string.IsNullOrEmpty(fund.etfCode))
                    DrawKit.Left(g, "场内回退 " + fund.etfCode + (string.IsNullOrEmpty(fund.etfName) ? "" : " · " + fund.etfName), f11, p.muted, x + 20, ty + 32, w - 40, 18, true);
                DrawKit.HLine(g, p.line, x + 20, y + 500, x + w - 20);
            }

            DrawKit.Left(g, "最近交易", f13b, p.ink, x + 20, y + 508, 120, 22, false);
            List<TradeRecord> trades = new List<TradeRecord>();
            foreach (TradeRecord t in portfolio.trades) if (t != null && t.code == fund.code) trades.Add(t);
            trades.Sort(delegate(TradeRecord a, TradeRecord b)
            {
                int c = string.CompareOrdinal(b.date ?? "", a.date ?? "");
                if (c != 0) return c;
                return b.createdAt.CompareTo(a.createdAt);
            });
            if (trades.Count == 0)
            {
                DrawKit.Left(g, "期初基准 " + (string.IsNullOrEmpty(portfolio.openingDate) ? "—" : portfolio.openingDate) + " · 暂无交易流水", f12, p.muted, x + 20, y + 536, w - 40, 20, true);
            }
            else
            {
                for (int i = 0; i < trades.Count && i < 3; i++)
                {
                    TradeRecord t = trades[i];
                    string line = t.date + "  " + TradeTypeName(t.type) + "  " + (t.type == "calibrate" ? ("校准 ¥" + t.amount.ToString("N2", CultureInfo.InvariantCulture)) : ("¥" + t.amount.ToString("N2", CultureInfo.InvariantCulture))) + (string.IsNullOrEmpty(t.note) ? "" : "  · " + t.note);
                    DrawKit.Left(g, line, f12, p.ink2, x + 20, y + 534 + i * 22, w - 40, 20, true);
                }
            }
        }

        static string TradeTypeName(string type)
        {
            if (type == "buy") return "买入/加仓";
            if (type == "sell") return "卖出/减仓";
            if (type == "dividend") return "分红再投";
            if (type == "calibrate") return "校准持仓";
            return type ?? "";
        }

        // ======================= quotes =======================

        float DrawQuotesLegacy(Graphics g, Palette p, float cx, float cy, float cw, float ch, bool offscreen)
        {
            float leftW = QuotesLeftWidth(cw);
            float gap = 14f;
            float rightW = cw - leftW - gap;
            int resultShown = quoteQuery.Length > 0 ? Math.Min(8, searchResults.Count) : 0;
            if (quoteQuery.Length > 0 && !searchLoading && searchResults.Count > 8) resultShown = 8;
            float needLeft = 66f;
            if (quoteQuery.Length > 0) needLeft += 24f + Math.Max(1, searchLoading ? 1 : resultShown) * 50f + 10f + (searchResults.Count > 8 && !searchLoading ? 20f : 0f);
            needLeft += 28f + 44f + (watchlist.Count == 0 ? 44f : Math.Min(12, watchlist.Count) * 44f) + 12f;
            float cardH = Math.Max(714f, needLeft);

            DrawKit.Card(g, p, cx, cy, leftW, cardH);
            RectangleF sr = new RectangleF(cx + 16, cy + 16, leftW - 32, 38);
            bool focused = !offscreen && searchBox != null && searchBox.Focused;
            DrawKit.FillRound(g, sr, 12, p.soft);
            DrawKit.StrokeRound(g, new RectangleF(sr.X + 0.5f, sr.Y + 0.5f, sr.Width - 1, sr.Height - 1), 12, focused ? p.accent : p.line, focused ? 1.5f : 1f);
            using (Pen pen = new Pen(p.muted, 1.5f))
            {
                g.DrawEllipse(pen, sr.X + 14, sr.Y + 11, 11, 11);
                g.DrawLine(pen, sr.X + 23, sr.Y + 20, sr.X + 29, sr.Y + 26);
            }
            if (offscreen)
            {
                string shown = string.IsNullOrEmpty(quoteQuery) ? "搜索股票 / ETF / 基金 / 代码" : quoteQuery;
                DrawKit.Left(g, shown, f14, string.IsNullOrEmpty(quoteQuery) ? p.muted : p.ink, sr.X + 40, sr.Y, sr.Width - 50, sr.Height, true);
            }
            AddHit(sr.X, sr.Y, sr.Width, sr.Height, "focus_search", "");

            float y = cy + 68;
            if (quoteQuery.Length > 0)
            {
                DrawKit.Left(g, "搜索结果", f12, p.muted, cx + 18, y, 100, 20, false);
                string right = searchLoading ? "搜索中…" : ("共 " + searchResults.Count + " 项");
                DrawKit.Right(g, right, f11, p.muted, cx + leftW - 120, y, 104, 20, true);
                y += 24;
                if (searchLoading)
                {
                    DrawKit.Left(g, "搜索中…", f12, p.muted, cx + 22, y + 10, leftW - 44, 22, false);
                    y += 50;
                }
                else if (searchResults.Count == 0)
                {
                    DrawKit.Left(g, "未找到匹配结果", f12, p.muted, cx + 22, y + 10, leftW - 44, 22, false);
                    y += 50;
                }
                else
                {
                    for (int i = 0; i < resultShown; i++)
                    {
                        SearchItem it = searchResults[i];
                        float ry = y + i * 50;
                        RectangleF rr = new RectangleF(cx + 10, ry, leftW - 20, 48);
                        bool sel = activeSource == "search" && activeItem != null && activeItem.code == it.code && activeItem.market == it.market;
                        bool hov = hoverKey == ("select_search|" + i);
                        if (sel) DrawKit.FillRound(g, rr, 10, p.accentSoft);
                        else if (hov) DrawKit.FillRound(g, rr, 10, p.soft);
                        DrawKit.Left(g, it.name, f14, sel ? p.accent : p.ink, cx + 18, ry + 5, leftW - 100, 22, true);
                        DrawKit.Left(g, it.code + " · " + it.typeLabel, f11, p.muted, cx + 18, ry + 25, leftW - 100, 18, true);
                        if (IsWatched(it.market, it.code))
                        {
                            float pw = PillWidth(g, "自选");
                            DrawPill(g, p, "自选", p.muted, p.soft, cx + leftW - 16 - pw, ry + 13, 22);
                        }
                        AddHit(cx + 10, ry, leftW - 20, 48, "select_search", i.ToString());
                    }
                    y += resultShown * 50;
                    if (searchResults.Count > 8) { DrawKit.Left(g, "输入更精确关键词可缩小范围", f10, p.muted, cx + 18, y + 2, leftW - 36, 16, false); y += 20; }
                }
                y += 10;
            }

            DrawKit.Left(g, "自选", f12, p.muted, cx + 18, y, 80, 20, false);
            DrawKit.Right(g, watchlist.Count.ToString(CultureInfo.InvariantCulture), f11, p.muted, cx + leftW - 60, y, 44, 20, false);
            y += 28;
            if (watchlist.Count == 0)
            {
                DrawKit.Left(g, "还没有自选 · 搜索后点击「＋ 自选」", f12, p.muted, cx + 22, y + 10, leftW - 44, 22, true);
                y += 44;
            }
            else
            {
                int wc = Math.Min(12, watchlist.Count);
                for (int i = 0; i < wc; i++)
                {
                    WatchItem wi = watchlist[i];
                    float ry = y + i * 44;
                    RectangleF rr = new RectangleF(cx + 10, ry, leftW - 20, 42);
                    bool sel = activeSource == "watch" && activeItem != null && activeItem.code == wi.code && activeItem.market == wi.market;
                    bool hov = hoverKey == ("select_watch|" + i);
                    if (sel) DrawKit.FillRound(g, rr, 10, p.accentSoft);
                    else if (hov) DrawKit.FillRound(g, rr, 10, p.soft);
                    DrawKit.Left(g, wi.name, f13, sel ? p.accent : p.ink, cx + 18, ry + 2, leftW - 100, 20, true);
                    DrawKit.Left(g, wi.code + " · " + wi.typeLabel, f11, p.muted, cx + 18, ry + 21, leftW - 100, 17, true);
                    AddHit(cx + 10, ry, leftW - 20, 42, "select_watch", i.ToString());
                    DrawBtn(g, p, "×", cx + leftW - 42, ry + 10, 24, 22, "ghost", "watch_remove", i.ToString());
                }
                y += wc * 44;
            }

            float rx = cx + leftW + gap;
            float rh = cardH;
            DrawKit.Card(g, p, rx, cy, rightW, rh);
            if (activeItem == null)
            {
                DrawKit.Center(g, "搜索并选择一只标的", f16b, p.ink2, rx, cy + 240, rightW, 30, false);
                DrawKit.Center(g, "A股 · ETF · 指数 · 场外基金", f12, p.muted, rx, cy + 278, rightW, 24, false);
                return cy + cardH;
            }
            string nm = activeQuote != null && activeQuote.ok && !string.IsNullOrEmpty(activeQuote.name) ? activeQuote.name : activeItem.name;
            bool watched = IsWatched(activeItem.market, activeItem.code);
            bool isFund = activeItem.kind == "fund";
            PortfolioFund pf = isFund ? PortfolioStore.FindFund(portfolio, activeItem.code) : null;
            bool held = pf != null && !pf.archived && (PortfolioStore.GetPosition(pstate, pf.code) != null && PortfolioStore.GetPosition(pstate, pf.code).amount > 0.005);

            float btnX = rx + rightW - 24;
            if (isFund)
            {
                float fw = 88f;
                btnX -= fw;
                DrawBtn(g, p, held ? "查看持仓" : "加入持仓", btnX, cy + 20, fw, 32, held ? "soft" : "accent", held ? "quote_goto_holdings" : "quote_add_fund", activeItem.code);
                btnX -= 8;
            }
            float ww = 84f;
            btnX -= ww;
            DrawBtn(g, p, watched ? "已自选" : "＋ 自选", btnX, cy + 20, ww, 32, watched ? "soft" : "ghost", "watch_toggle", activeItem.code);

            float hx = rx + 24;
            float maxNameW = Math.Max(120, btnX - hx - 12);
            DrawKit.Left(g, nm, f22b, p.ink, hx, cy + 18, maxNameW, 32, true);
            string sub = activeItem.code + " · " + activeItem.typeLabel + " · " + activeItem.market.ToUpperInvariant();
            DrawKit.Left(g, sub, f12, p.muted, hx, cy + 54, rightW - 48, 20, true);

            if (activeQuoteLoading)
            {
                DrawKit.Center(g, "加载中…", f15, p.muted, rx, cy + 220, rightW, 40, false);
                return cy + cardH;
            }
            if (activeQuote == null || !activeQuote.ok)
            {
                DrawKit.Left(g, "—", f42b, p.muted, hx, cy + 112, 240, 56, false);
                DrawKit.Left(g, activeQuote == null ? "未获取到行情" : ("获取失败：" + activeQuote.error), f13, p.muted, hx, cy + 190, rightW - 48, 24, true);
                return cy + cardH;
            }
            QuoteDetail q = activeQuote;
            double pct = isFund ? q.pct : q.pct;
            Color pcol = UpDownColor(p, pct);
            string clock = q.statusText + " " + q.timeText;
            DrawKit.Left(g, clock, f12, p.muted, hx, cy + 92, rightW - 48, 18, true);
            if (isFund)
            {
                DrawKit.Left(g, Num(q.nav, "F4"), f42b, p.ink, hx, cy + 114, 240, 56, false);
                float px = hx + 230;
                DrawPill(g, p, PctText(pct), pcol, pct > 0.0001 ? p.riseSoft : (pct < -0.0001 ? p.fallSoft : p.soft), px, cy + 128, 28);
                DrawKit.Left(g, Signed(q.change, 4), f13b, pcol, px, cy + 162, 120, 22, false);
                DrawKit.Left(g, "净值日期 " + q.navDate + " · 前净值 " + Num(q.prevClose, "F4"), f12, p.muted, hx, cy + 178, rightW - 48, 20, true);
                DrawInfoStrip(g, p, hx, cy + 214, rightW - 48, "数据来源 " + q.source + " · 最新净值 " + q.navDate + "（场外基金每日更新）");

                // held / not held section
                float sy = cy + 276;
                DrawKit.FillRound(g, new RectangleF(hx, sy, rightW - 48, 134), 14, p.soft);
                if (held)
                {
                    FundRow fr = FindFundRow(activeItem.code);
                    FundPosition fp = PortfolioStore.GetPosition(pstate, activeItem.code);
                    DrawKit.Left(g, "持仓与盘中估算", f13b, p.ink, hx + 16, sy + 10, 200, 22, false);
                    DrawKit.Left(g, "持仓金额", f11, p.muted, hx + 16, sy + 44, 80, 18, false);
                    DrawKit.Left(g, Money(fp == null ? 0 : fp.amount), f14b, p.ink, hx + 96, sy + 42, 140, 22, false);
                    DrawKit.Left(g, "持有收益", f11, p.muted, hx + 250, sy + 44, 80, 18, false);
                    DrawKit.Left(g, Signed(fp == null ? 0 : fp.holdingProfit, 2), f14b, UpDownColor(p, fp == null ? 0 : fp.holdingProfit), hx + 330, sy + 42, 140, 22, false);
                    double ep = fr == null ? double.NaN : fr.pct;
                    DrawKit.Left(g, "盘中估算", f11, p.muted, hx + 16, sy + 78, 80, 18, false);
                    DrawKit.Left(g, PctText(ep), f14b, UpDownColor(p, ep), hx + 96, sy + 76, 100, 22, false);
                    DrawKit.Left(g, fr == null ? "等待下一次刷新" : BasisText(fr, pf), f11, p.muted, hx + 180, sy + 78, rightW - 250, 20, true);
                    DrawKit.Left(g, "盘中估算按持仓金额 × 估算涨跌幅计算，非官方净值。", f11, p.muted, hx + 16, sy + 106, rightW - 80, 18, true);
                }
                else
                {
                    DrawKit.Left(g, "未加入持仓", f13b, p.ink, hx + 16, sy + 12, 200, 22, false);
                    DrawKit.Left(g, "加入后可查看持仓金额、收益与穿透明细", f12, p.muted, hx + 16, sy + 42, rightW - 80, 20, true);
                    DrawBtn(g, p, "加入持仓", hx + 16, sy + 78, 88, 32, "accent", "quote_add_fund", activeItem.code);
                }
            }
            else
            {
                DrawKit.Left(g, Num(q.price, "F2"), f42b, p.ink, hx, cy + 114, 250, 56, false);
                float px = hx + 250;
                DrawPill(g, p, PctText(pct), pcol, pct > 0.0001 ? p.riseSoft : (pct < -0.0001 ? p.fallSoft : p.soft), px, cy + 128, 28);
                DrawKit.Left(g, Signed(q.change, 2), f13b, pcol, px, cy + 162, 140, 22, false);
                DrawKit.Left(g, "昨收 " + Num(q.prevClose, "F2") + " · 今开 " + Num(q.open, "F2"), f12, p.muted, hx, cy + 178, rightW - 48, 20, true);
                float gy = cy + 216;
                float cellW = (rightW - 48 - 24) / 3f;
                double amp = (Ok(q.high) && Ok(q.low) && Ok(q.prevClose) && q.prevClose > 0) ? (q.high - q.low) / q.prevClose * 100.0 : double.NaN;
                string[] labs = { "最高", "最低", "成交额", "成交量", "振幅", "行情源" };
                string[] vals = { Num(q.high, "F2"), Num(q.low, "F2"), FmtShareAmount(q.amount), Ok(q.volume) ? (q.volume >= 10000 ? (q.volume / 10000).ToString("F2", CultureInfo.InvariantCulture) + " 万手" : q.volume.ToString("N0", CultureInfo.InvariantCulture) + " 手") : "—", PctText(amp), q.source };
                for (int i = 0; i < 6; i++)
                {
                    float mx = hx + (i % 3) * (cellW + 12);
                    float my = gy + (i / 3) * 62;
                    DrawKit.Left(g, labs[i], f11, p.muted, mx, my, cellW, 18, false);
                    DrawKit.Left(g, vals[i], f14b, p.ink, mx, my + 20, cellW, 24, true);
                }
                DrawInfoStrip(g, p, hx, cy + 362, rightW - 48, "数据来源 " + q.source + " · " + q.timeText + " · " + q.statusText);
            }
            return cy + cardH;
        }

        void DrawInfoStrip(Graphics g, Palette p, float x, float y, float w, string text)
        {
            DrawKit.FillRound(g, new RectangleF(x, y, w, 42), 12, p.soft);
            DrawKit.Left(g, text, f12, p.ink2, x + 14, y, w - 28, 42, true);
        }

        // ======================= review =======================

        void EnsureReviewData()
        {
            if (reviewLoaded && !reviewDirty) return;
            List<string> dates = HistoryStore.ListDates();
            if (string.IsNullOrEmpty(reviewDate) || dates.IndexOf(reviewDate) < 0)
                reviewDate = dates.Count > 0 ? dates[0] : "";
            reviewSnap = string.IsNullOrEmpty(reviewDate) ? null : HistoryStore.LoadDate(reviewDate);
            reviewPoints = HistoryStore.LoadPoints();
            reviewLoaded = true;
            reviewDirty = false;
        }

        float DrawReview(Graphics g, Palette p, float cx, float cy, float cw, float ch)
        {
            EnsureReviewData();
            float barH = 52f;
            DrawKit.Card(g, p, cx, cy, cw, barH);
            DrawBtn(g, p, "←", cx + 12, cy + 10, 32, 32, "ghost", "review_prev", "");
            DrawKit.Left(g, reviewDate.Length > 0 ? reviewDate : "暂无日期", f16b, p.ink, cx + 56, cy, 160, barH, false);
            string sub = "";
            DateTime dt;
            if (DateTime.TryParse(reviewDate, out dt))
            {
                string[] wk = { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };
                sub = wk[(int)dt.DayOfWeek];
            }
            DrawKit.Left(g, sub, f12, p.muted, cx + 164, cy, 80, barH, false);
            DrawBtn(g, p, "→", cx + 214, cy + 10, 32, 32, "ghost", "review_next", "");
            DrawBtn(g, p, "最新", cx + cw - 80, cy + 10, 66, 32, "soft", "review_latest", "");

            if (reviewSnap == null)
            {
                float ey = cy + barH + 14;
                DrawKit.Card(g, p, cx, ey, cw, 300);
                DrawKit.Center(g, "暂无历史复盘数据", f16b, p.ink2, cx, ey + 110, cw, 30, false);
                DrawKit.Center(g, "程序刷新行情后会自动落盘当日快照", f12, p.muted, cx, ey + 146, cw, 24, false);
                return ey + 300;
            }

            QuoteSnapshot s = reviewSnap;
            float ky = cy + barH + 14f;
            float kg = 10f, kw = (cw - kg * 4) / 5f, kh = 84f;
            for (int i = 0; i < 5; i++)
            {
                float x = cx + i * (kw + kg);
                DrawKit.Card(g, p, x, ky, kw, kh);
                if (i == 0)
                {
                    DrawKit.Left(g, "总分", f11, p.muted, x + 14, ky + 10, 80, 18, false);
                    DrawKit.Left(g, s.scTotal >= 0 ? s.scTotal.ToString(CultureInfo.InvariantCulture) : "—", f26b, p.ink, x + 14, ky + 28, 80, 34, false);
                    if (!string.IsNullOrEmpty(s.band))
                    {
                        Color bc = s.band == "进攻" ? p.rise : (s.band == "防守" ? p.fall : p.warn);
                        Color bg = s.band == "进攻" ? p.riseSoft : (s.band == "防守" ? p.fallSoft : p.warnSoft);
                        float pw = PillWidth(g, s.band);
                        DrawPill(g, p, s.band, bc, bg, x + kw - 12 - pw, ky + 30, 22);
                    }
                    DrawKit.Left(g, "消息面 " + (s.scNews > 0 ? "+" : "") + s.scNews, f10, p.muted, x + 14, ky + 62, kw - 28, 16, true);
                }
                else if (i == 1)
                {
                    DrawKit.Left(g, "上证指数", f11, p.muted, x + 14, ky + 10, 80, 18, false);
                    DrawKit.Left(g, Num(s.shPrice, "F2"), f22b, p.ink, x + 14, ky + 28, kw - 28, 30, false);
                    DrawKit.Left(g, PctText(s.shPct), f12b, UpDownColor(p, s.shPct), x + 14, ky + 58, kw - 28, 18, false);
                }
                else if (i == 2)
                {
                    DrawKit.Left(g, "预估成交", f11, p.muted, x + 14, ky + 10, 80, 18, false);
                    DrawKit.Left(g, FmtAmount(s.estAmount), f20b, p.ink, x + 14, ky + 28, kw - 28, 30, true);
                    DrawKit.Left(g, "目标 " + FmtAmount(s.targetAmount), f10, p.muted, x + 14, ky + 58, kw - 28, 18, true);
                }
                else if (i == 3)
                {
                    DrawKit.Left(g, "涨跌家数", f11, p.muted, x + 14, ky + 10, 80, 18, false);
                    DrawKit.Left(g, "涨 " + s.up.ToString("N0", CultureInfo.InvariantCulture), f15b, p.rise, x + 14, ky + 28, kw / 2f - 14, 26, true);
                    DrawKit.Right(g, "跌 " + s.down.ToString("N0", CultureInfo.InvariantCulture), f15b, p.fall, x + kw / 2f, ky + 28, kw / 2f - 14, 26, true);
                    DrawKit.Left(g, "涨停 " + Num(s.zt, "F0") + " · 跌停 " + Num(s.dt, "F0"), f10, p.muted, x + 14, ky + 58, kw - 28, 18, true);
                }
                else
                {
                    DrawKit.Left(g, "持仓估算", f11, p.muted, x + 14, ky + 10, 80, 18, false);
                    DrawKit.Left(g, Money(s.fundsTotal), f20b, p.ink, x + 14, ky + 28, kw - 28, 30, true);
                    DrawKit.Left(g, "今日 " + Signed(s.fundsTodayPnl, 2), f11b, UpDownColor(p, s.fundsTodayPnl), x + 14, ky + 58, kw - 28, 18, true);
                }
            }

            float y2 = ky + kh + 14f;
            float rightW = 296f, gap = 14f;
            float leftW = cw - rightW - gap;
            float chartH = 240f;
            DrawKit.Card(g, p, cx, y2, leftW, chartH);
            DrawKit.Left(g, "总分走势", f15b, p.ink, cx + 18, y2 + 14, 120, 24, false);
            DrawKit.Right(g, "0–100 · 50 / 70 阈值", f11, p.muted, cx + leftW - 220, y2 + 16, 202, 20, false);
            DrawReviewChart(g, p, cx + 46, y2 + 58, leftW - 64, chartH - 94, reviewPoints);

            List<FundRow> rfunds = s.funds ?? new List<FundRow>();
            float holdH = Math.Max(260f, 54f + rfunds.Count * 22f + 14f);
            float y3 = y2 + chartH + 14f;
            DrawKit.Card(g, p, cx, y3, leftW, holdH);
            DrawKit.Left(g, "当日持仓估算", f15b, p.ink, cx + 18, y3 + 14, 180, 24, false);
            DrawKit.Right(g, "合计 " + Money(s.fundsTotal), f12, p.muted, cx + leftW - 240, y3 + 16, 222, 22, true);
            if (rfunds.Count == 0)
            {
                DrawKit.Left(g, "当日无持仓估算记录", f12, p.muted, cx + 18, y3 + 58, leftW - 36, 20, false);
            }
            else
            {
                DrawKit.Left(g, "名称", f10, p.muted, cx + 18, y3 + 44, 200, 16, false);
                DrawKit.Right(g, "估算涨跌", f10, p.muted, cx + leftW - 160, y3 + 44, 70, 16, false);
                DrawKit.Right(g, "金额（元）", f10, p.muted, cx + leftW - 86, y3 + 44, 74, 16, false);
                for (int i = 0; i < rfunds.Count; i++)
                {
                    FundRow f = rfunds[i];
                    float ry = y3 + 62 + i * 22;
                    DrawKit.Left(g, f.name, f12, p.ink2, cx + 18, ry, leftW - 180, 20, true);
                    DrawKit.Right(g, PctText(f.pct), f12b, UpDownColor(p, f.pct), cx + leftW - 160, ry, 70, 20, false);
                    DrawKit.Right(g, f.amount.ToString("N2", CultureInfo.InvariantCulture), f12, p.ink, cx + leftW - 86, ry, 74, 20, false);
                }
            }

            float leftBottom = y3 + holdH;
            float rx = cx + cw - rightW;
            float rh = leftBottom - y2;
            DrawKit.Card(g, p, rx, y2, rightW, rh);
            DrawKit.Left(g, "当日拆解", f15b, p.ink, rx + 18, y2 + 14, 140, 24, false);
            string[] labs = { "趋势", "量能", "赚钱", "情绪", "四线", "消息" };
            int[] vals = { s.scTrend, s.scVol, s.scBreadth, s.scMood, s.scLines, s.scNews };
            int[] maxs = { 25, 25, 20, 15, 15, 15 };
            for (int i = 0; i < 6; i++)
            {
                float ry = y2 + 46 + i * 24;
                DrawKit.Left(g, labs[i], f12, p.muted, rx + 18, ry, 70, 20, false);
                string vt = i == 5 ? ((vals[i] > 0 ? "+" : "") + vals[i] + " / ±15") : (vals[i] + " / " + maxs[i]);
                DrawKit.Right(g, vt, f12b, p.ink, rx + rightW - 110, ry, 92, 20, false);
                float tx = rx + 98, tw = rightW - 98 - 110 - 12, ty = ry + 8;
                DrawKit.FillRound(g, new RectangleF(tx, ty, tw, 5), 2.5f, p.soft);
                if (i == 5)
                {
                    float c = tx + tw / 2f;
                    float frac = (float)Math.Max(-1, Math.Min(1, vals[i] / 15.0));
                    float fw = Math.Abs(frac) * tw / 2f;
                    if (fw > 1) DrawKit.FillRound(g, new RectangleF(frac >= 0 ? c : c - fw, ty, fw, 5), 2.5f, frac >= 0 ? p.rise : p.fall);
                }
                else
                {
                    float frac = (float)Math.Max(0, Math.Min(1, vals[i] / (double)maxs[i]));
                    if (frac > 0.005f) DrawKit.FillRound(g, new RectangleF(tx, ty, Math.Max(2, tw * frac), 5), 2.5f, p.accent);
                }
            }
            float ly = y2 + 46 + 6 * 24 + 8;
            DrawKit.HLine(g, p.line, rx + 18, ly, rx + rightW - 18);
            DrawKit.Left(g, "触发与数据", f12, p.muted, rx + 18, ly + 10, 120, 20, false);
            ly += 36;
            bool cut = Ok(s.shPrice) && Ok(s.prevLow) && s.shPrice < s.prevLow;
            bool add = Ok(s.shPrice) && Ok(s.ma20) && Ok(s.estAmount) && s.shPrice > s.ma20 && s.estAmount >= s.targetAmount;
            int fundHit = 0;
            if (s.funds != null) foreach (FundRow f in s.funds) if (f != null && Ok(f.pct) && Math.Abs(f.pct) >= config.fundAlertPct) fundHit++;
            string[] keys = { "档位", "减仓线", "加仓条件", "14:45 复核", "持仓异动", "数据完整度", "数据源", "警告" };
            string[] svals = {
                string.IsNullOrEmpty(s.band) ? "—" : s.band + " · " + s.scTotal + " 分",
                cut ? "已触发" : (Ok(s.shPrice) && Ok(s.prevLow) ? "未触发" : "—"),
                add ? "已满足" : (Ok(s.shPrice) && Ok(s.ma20) ? "未满足" : "—"),
                s.tradingDay ? (s.phase == "交易中" ? "盘中" : "已收盘") : "非交易日",
                fundHit > 0 ? (fundHit + " 只") : "0 只",
                s.dataComplete + " / 5",
                string.IsNullOrEmpty(s.sourceSummary) ? "—" : s.sourceSummary,
                string.IsNullOrEmpty(s.warnings) ? "无" : s.warnings
            };
            for (int i = 0; i < keys.Length; i++)
            {
                if (ly + 22 > y2 + rh - 10) break;
                DrawKit.Left(g, keys[i], f11, p.muted, rx + 18, ly, 80, 20, false);
                Color vc = p.ink2;
                if (keys[i] == "减仓线" && cut) vc = p.warn;
                if (keys[i] == "加仓条件" && add) vc = p.accent;
                if (keys[i] == "持仓异动" && fundHit > 0) vc = p.warn;
                if (keys[i] == "警告" && !string.IsNullOrEmpty(s.warnings)) vc = p.warn;
                DrawKit.Left(g, svals[i], f11, vc, rx + 96, ly, rightW - 96 - 18, 20, true);
                ly += 22;
            }
            return leftBottom;
        }

        void DrawReviewChart(Graphics g, Palette p, float x, float y, float w, float h, List<HistoryPoint> pts)
        {
            // y 0..100; grid
            for (int i = 0; i <= 4; i++)
            {
                float gy = y + h * i / 4f;
                DrawKit.HLine(g, p.line, x, gy, x + w);
                if (i == 0) DrawKit.Right(g, "100", f10, p.muted, x - 34, gy - 8, 26, 16, false);
                else if (i == 4) DrawKit.Right(g, "0", f10, p.muted, x - 34, gy - 8, 26, 16, false);
            }
            using (Pen pen50 = new Pen(p.warn, 1f)) { pen50.DashStyle = DashStyle.Dash; g.DrawLine(pen50, x, y + h * 0.5f, x + w, y + h * 0.5f); }
            using (Pen pen70 = new Pen(p.accent, 1f)) { pen70.DashStyle = DashStyle.Dash; g.DrawLine(pen70, x, y + h * 0.3f, x + w, y + h * 0.3f); }
            DrawKit.Right(g, "50", f10, p.warn, x - 34, y + h * 0.5f - 8, 26, 16, false);
            DrawKit.Right(g, "70", f10, p.accent, x - 34, y + h * 0.3f - 8, 26, 16, false);

            List<HistoryPoint> valid = new List<HistoryPoint>();
            if (pts != null) foreach (HistoryPoint hp in pts) if (hp != null && hp.score >= 0) valid.Add(hp);
            if (valid.Count == 0)
            {
                DrawKit.Center(g, "暂无走势", f12, p.muted, x, y + h / 2f - 12, w, 24, false);
                return;
            }
            if (valid.Count > 30) valid.RemoveRange(0, valid.Count - 30);
            PointF[] arr = new PointF[valid.Count];
            for (int i = 0; i < valid.Count; i++)
            {
                float px = valid.Count == 1 ? x + w / 2f : x + w * i / (valid.Count - 1);
                float py = y + h - (float)(Math.Max(0, Math.Min(100, valid[i].score)) / 100.0) * h;
                arr[i] = new PointF(px, py);
            }
            if (arr.Length >= 2)
            {
                using (Pen pen = new Pen(p.accent, 2f))
                {
                    pen.LineJoin = LineJoin.Round; pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                    g.DrawLines(pen, arr);
                }
            }
            for (int i = 0; i < arr.Length; i++)
            {
                using (SolidBrush b = new SolidBrush(p.card)) g.FillEllipse(b, arr[i].X - 4.5f, arr[i].Y - 4.5f, 9, 9);
                using (SolidBrush b = new SolidBrush(p.accent)) g.FillEllipse(b, arr[i].X - 2.8f, arr[i].Y - 2.8f, 5.6f, 5.6f);
            }
            // x labels: first/last
            string d0 = DateShort(valid[0].date), d1 = DateShort(valid[valid.Count - 1].date);
            DrawKit.Left(g, d0, f10, p.muted, x, y + h + 6, 80, 16, false);
            DrawKit.Right(g, d1, f10, p.muted, x + w - 80, y + h + 6, 80, 16, false);
            if (valid.Count == 1) DrawKit.Center(g, DateShort(valid[0].date), f10, p.muted, x, y + h + 6, w, 16, false);
        }

        static string DateShort(string date)
        {
            if (string.IsNullOrEmpty(date)) return "";
            return date.Length >= 10 ? date.Substring(5) : date;
        }

        // ======================= settings =======================

        float DrawSettings(Graphics g, Palette p, float cx, float cy, float cw, float ch)
        {
            float sw = Math.Min(cw, 840f);
            float x = cx + (cw - sw) / 2f;
            float y = cy;
            float gap = 14f;
            float rowH = 40f;
            float card1H = 46f + 7 * rowH + 14f;
            DrawKit.Card(g, p, x, y, sw, card1H);
            DrawKit.Left(g, "数据源与刷新", f15b, p.ink, x + 20, y + 14, 220, 24, false);
            float ry = y + 46;
            string note = string.IsNullOrEmpty(config.newsNote) ? "未填写" : config.newsNote.Replace("\r", " ").Replace("\n", " ");
            DrawSettingRow(g, p, x, ry, sw, "消息面偏置", (config.newsBias > 0 ? "+" : "") + config.newsBias + " / ±15 · " + note, "编辑", "set_news", ""); ry += rowH;
            DrawSettingRow(g, p, x, ry, sw, "量能目标与刷新", (config.targetAmount / 10000.0).ToString("F2", CultureInfo.InvariantCulture) + " 万亿 · " + config.refreshSec + " 秒", "编辑", "set_news", ""); ry += rowH;
            DrawSettingRow(g, p, x, ry, sw, "A股 / 板块数据", "腾讯指数（兜底） · 新浪 K 线 · 东财涨跌停池", "", "", ""); ry += rowH;
            DrawSettingRow(g, p, x, ry, sw, "美股 / 全球数据", "腾讯美股报价（NDX/SPX/DJI + 个股） · 新浪美股日 K", "", "", ""); ry += rowH;
            string thsText = ThsKeyStore.GetSource() + (snapshot == null ? "" : " · " + snapshot.thsStatus);
            DrawSettingRow(g, p, x, ry, sw, "同花顺 API Key", thsText, "管理", "set_ths", ""); ry += rowH;
            DrawSettingRow(g, p, x, ry, sw, "Tushare Token", TushareBrief(), "管理", "set_tushare", ""); ry += rowH;
            DrawSettingRow(g, p, x, ry, sw, "数据目录", Store.DataRoot, "打开", "set_folder", "");

            y += card1H + gap;
            float card2H = 46f + 6 * rowH + 14f;
            DrawKit.Card(g, p, x, y, sw, card2H);
            DrawKit.Left(g, "提醒规则", f15b, p.ink, x + 20, y + 14, 160, 24, false);
            DrawBtn(g, p, "编辑", x + sw - 20 - 64, y + 12, 64, 28, "ghost", "set_alert", "");
            ry = y + 46;
            DrawSettingRow(g, p, x, ry, sw, "减仓线提醒", config.alertCut ? "开启" : "关闭", "", "", ""); ry += rowH;
            DrawSettingRow(g, p, x, ry, sw, "加仓条件提醒", config.alertAdd ? "开启" : "关闭", "", "", ""); ry += rowH;
            DrawSettingRow(g, p, x, ry, sw, "14:45 复核", config.alert1445 ? "开启" : "关闭", "", "", ""); ry += rowH;
            DrawSettingRow(g, p, x, ry, sw, "档位切换提醒", config.alertBand ? "开启" : "关闭", "", "", ""); ry += rowH;
            DrawSettingRow(g, p, x, ry, sw, "持仓异动提醒", config.alertFund ? ("开启 · 阈值 ±" + config.fundAlertPct.ToString("F1", CultureInfo.InvariantCulture) + "%") : "关闭", "", "", ""); ry += rowH;
            DrawSettingRow(g, p, x, ry, sw, "提示音", config.soundEnabled ? "开启" : "关闭", "", "", "");

            y += card2H + gap;
            float card3H = 46f + rowH + 14f;
            DrawKit.Card(g, p, x, y, sw, card3H);
            DrawKit.Left(g, "外观", f15b, p.ink, x + 20, y + 14, 120, 24, false);
            string mode = config.theme ?? "system";
            DrawKit.Left(g, "主题", f13, p.ink, x + 20, y + 48, 120, 36, false);
            string modeLabel = mode == "light" ? "浅色" : (mode == "dark" ? "深色" : "跟随系统");
            DrawKit.Left(g, modeLabel + (mode == "system" && palette.dark ? "（当前深色）" : (mode == "system" ? "（当前浅色）" : "")), f12, p.muted, x + 140, y + 48, 300, 36, false);
            string[] tags = { "system", "light", "dark" };
            string[] names = { "跟随", "浅色", "深色" };
            float tx = x + sw - 20 - (3 * 64 + 16);
            for (int i = 0; i < 3; i++)
            {
                DrawBtn(g, p, names[i], tx + i * 70, y + 52, 64, 28, mode == tags[i] ? "accent" : "soft", "set_theme", tags[i]);
            }

            y += card3H + gap;
            float card4H = 46f + 2 * rowH + 14f;
            DrawKit.Card(g, p, x, y, sw, card4H);
            DrawKit.Left(g, "持仓管理", f15b, p.ink, x + 20, y + 14, 140, 24, false);
            ry = y + 46;
            string bd = string.IsNullOrEmpty(config.holdingsBaseDate) ? portfolio.openingDate : config.holdingsBaseDate;
            DrawSettingRow(g, p, x, ry, sw, "持仓基金", pstate.ActiveFunds.Count + " 只 · 基准 " + bd, "添加", "fund_add", ""); ry += rowH;
            DrawSettingRow(g, p, x, ry, sw, "归档与清仓", pstate.ArchivedFunds.Count + " 只", "管理", "archive_manage", "");

            y += card4H + gap;
            float card5H = 46f + rowH + 14f;
            DrawKit.Card(g, p, x, y, sw, card5H);
            DrawKit.Left(g, "关于", f15b, p.ink, x + 20, y + 14, 100, 24, false);
            DrawSettingRow(g, p, x, y + 46, sw, "枢机", "v2.3.0 · 行情/资讯/持仓/量化，不自动交易", "", "", "");
            return y + card5H;
        }

        void DrawSettingRow(Graphics g, Palette p, float x, float y, float w, string label, string value, string btn, string action, string tag)
        {
            DrawKit.HLine(g, p.line, x + 20, y, x + w - 20);
            DrawKit.Left(g, label, f13, p.ink, x + 20, y + 2, 150, 36, false);
            float bx = x + w - 20;
            if (!string.IsNullOrEmpty(btn))
            {
                float bw = 64f;
                DrawBtn(g, p, btn, bx - bw, y + 6, bw, 28, "ghost", action, tag);
                bx -= bw + 10;
            }
            DrawKit.Left(g, value, f13, p.ink2, x + 176, y + 2, Math.Max(40, bx - (x + 176)), 36, true);
        }
    }
}
