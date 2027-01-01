using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace QuantPivot
{
    // v4.1 因子中心：因子台账 / 双源核验 / 因子体检 / 官方数据源
    class QpFactorForm : Form
    {
        AppConfig cfg;
        QuoteSnapshot snap;
        PortfolioState st;
        PortfolioData pf;
        List<WatchItem> watch;
        PlanResult pr;
        TabControl tabs;
        TextBox boxFactors, boxCross, boxResearch, boxSources;
        Label status;
        Button btnOfficial, btnCross, btnResearch, btnCopy, btnClose;
        volatile bool busy;

        public QpFactorForm(AppConfig cfg, QuoteSnapshot s, PortfolioState st, PortfolioData pf, List<WatchItem> watch, PlanResult pr)
        {
            this.cfg = cfg; this.snap = s; this.st = st; this.pf = pf; this.watch = watch; this.pr = pr;
            Text = "因子中心 · 枢机 QuantPivot";
            StartPosition = FormStartPosition.CenterParent;
            MinimumSize = new Size(980, 580);
            Size = new Size(1040, 720);
            BackColor = Color.FromArgb(246, 248, 252);
            Font = new Font("Microsoft YaHei UI", 10f);
            MaximizeBox = true;
            MinimizeBox = false;
            ShowInTaskbar = false;

            Panel top = new Panel();
            top.Dock = DockStyle.Top;
            top.Height = 70;
            top.BackColor = Color.White;
            Label lb = new Label();
            lb.Text = "因子中心";
            lb.Font = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold);
            lb.ForeColor = Color.FromArgb(24, 34, 48);
            lb.AutoSize = false;
            lb.SetBounds(18, 9, 320, 28);
            top.Controls.Add(lb);
            status = new Label();
            status.Text = "只读报告 · 不修改账本/操作单/评分权重";
            status.Font = new Font("Microsoft YaHei UI", 9f);
            status.ForeColor = Color.FromArgb(95, 108, 125);
            status.AutoSize = false;
            status.SetBounds(18, 38, 360, 20);
            status.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            top.Controls.Add(status);

            btnClose = MakeTopButton("关闭", 80, true);
            btnCopy = MakeTopButton("复制本页", 112, false);
            btnResearch = MakeTopButton("更新体检", 100, false);
            btnCross = MakeTopButton("重新核验", 100, false);
            btnOfficial = MakeTopButton("刷新官方源", 124, false);
            top.Controls.Add(btnOfficial); top.Controls.Add(btnCross); top.Controls.Add(btnResearch); top.Controls.Add(btnCopy); top.Controls.Add(btnClose);
            top.Resize += delegate { LayoutTopButtons(top); };
            LayoutTopButtons(top);
            btnClose.Click += delegate { Close(); };
            btnCopy.Click += delegate { CopyCurrent(); };
            btnOfficial.Click += delegate { RunOfficial(); };
            btnCross.Click += delegate { RunCrossCheck(); };
            btnResearch.Click += delegate { RunResearch(); };

            Panel line = new Panel();
            line.Dock = DockStyle.Top;
            line.Height = 1;
            line.BackColor = Color.FromArgb(226, 232, 240);

            tabs = new TabControl();
            tabs.Dock = DockStyle.Fill;
            tabs.Font = new Font("Microsoft YaHei UI", 10f);
            tabs.Appearance = TabAppearance.Normal;
            tabs.Padding = new Point(14, 5);
            tabs.TabPages.Add(MakePage("因子清单", out boxFactors));
            tabs.TabPages.Add(MakePage("双源核验", out boxCross));
            tabs.TabPages.Add(MakePage("因子体检", out boxResearch));
            tabs.TabPages.Add(MakePage("官方数据源", out boxSources));

            Panel wrap = new Panel();
            wrap.Dock = DockStyle.Fill;
            wrap.Padding = new Padding(14, 10, 14, 14);
            wrap.BackColor = Color.FromArgb(246, 248, 252);
            wrap.Controls.Add(tabs);

            Controls.Add(wrap);
            Controls.Add(line);
            Controls.Add(top);
            LoadAllTexts();
            KeyPreview = true;
            KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Escape && !busy) Close(); };
        }

        void LayoutTopButtons(Panel p)
        {
            int right = p.ClientSize.Width - 18;
            Place(btnClose, ref right);
            Place(btnCopy, ref right);
            Place(btnResearch, ref right);
            Place(btnCross, ref right);
            Place(btnOfficial, ref right);
        }

        public void SelectTab(int index)
        {
            if (tabs != null && index >= 0 && index < tabs.TabPages.Count) tabs.SelectedIndex = index;
        }

        Button MakeTopButton(string text, int width, bool primary)
        {
            Button b = new Button();
            b.Text = text;
            b.Width = width; b.Height = 34; b.Top = 17;
            b.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            b.FlatStyle = FlatStyle.Flat;
            b.Font = new Font("Microsoft YaHei UI", 9.5f);
            if (primary)
            {
                b.FlatAppearance.BorderColor = Color.FromArgb(47, 92, 148);
                b.BackColor = Color.FromArgb(29, 78, 216);
                b.ForeColor = Color.White;
            }
            else
            {
                b.FlatAppearance.BorderColor = Color.FromArgb(200, 210, 224);
                b.BackColor = Color.White;
                b.ForeColor = Color.FromArgb(38, 52, 72);
            }
            return b;
        }

        static void Place(Button b, ref int right)
        {
            b.Left = right - b.Width;
            right = b.Left - 8;
        }

        TabPage MakePage(string title, out TextBox box)
        {
            TabPage p = new TabPage(title);
            p.BackColor = Color.White;
            p.Padding = new Padding(8);
            box = new TextBox();
            box.Multiline = true;
            box.ReadOnly = true;
            box.ScrollBars = ScrollBars.Both;
            box.WordWrap = false;
            box.BorderStyle = BorderStyle.None;
            box.BackColor = Color.White;
            box.ForeColor = Color.FromArgb(28, 38, 54);
            box.Font = new Font("Microsoft YaHei UI", 10f);
            box.Dock = DockStyle.Fill;
            box.TabStop = false;
            p.Controls.Add(box);
            return p;
        }

        void LoadAllTexts()
        {
            try { boxFactors.Text = QpFactorRegistry.BuildReport(cfg, snap, st, pf, pr); }
            catch (Exception ex) { boxFactors.Text = "因子台账生成失败：" + ex.Message; }
            try { boxCross.Text = QpCrossCheckService.BuildReport(QpCrossCheckService.LoadLatest()); }
            catch (Exception ex) { boxCross.Text = "双源核验报告读取失败：" + ex.Message; }
            try { boxResearch.Text = QpFactorResearchService.ReportForCurrentCache(st, pf); }
            catch (Exception ex) { boxResearch.Text = "因子体检生成失败：" + ex.Message; }
            try { boxSources.Text = QpP2SourceService.BuildReport(QpP2SourceService.LoadLatest()); }
            catch (Exception ex) { boxSources.Text = "官方数据源报告读取失败：" + ex.Message; }
        }

        void CopyCurrent()
        {
            try
            {
                string t = "";
                if (tabs.SelectedIndex == 0) t = boxFactors.Text;
                else if (tabs.SelectedIndex == 1) t = boxCross.Text;
                else if (tabs.SelectedIndex == 2) t = boxResearch.Text;
                else t = boxSources.Text;
                Clipboard.SetText(t ?? "");
                status.Text = "已复制当前页内容";
            }
            catch (Exception ex) { status.Text = "复制失败：" + ex.Message; }
        }

        void SetBusy(bool b, string msg)
        {
            busy = b;
            try { btnOfficial.Enabled = !b; btnCross.Enabled = !b; btnResearch.Enabled = !b; } catch { }
            try { status.Text = msg ?? ""; } catch { }
        }

        void DoneOnUi(string msg, Action after)
        {
            if (IsDisposed) return;
            try
            {
                if (InvokeRequired) BeginInvoke((Action)delegate { DoneOnUi(msg, after); });
                else
                {
                    SetBusy(false, msg);
                    if (after != null) after();
                }
            }
            catch { }
        }

        void RunCrossCheck()
        {
            if (busy) return;
            SetBusy(true, "正在双源核验（后台进行，不阻塞界面）...");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string msg;
                try
                {
                    QpCrossCheckReport r = QpCrossCheckService.RunAndSave(st, true);
                    msg = "双源核验完成：" + r.SummaryText();
                }
                catch (Exception ex) { msg = "双源核验失败：" + ex.Message; }
                DoneOnUi(msg, delegate
                {
                    try { boxCross.Text = QpCrossCheckService.BuildReport(QpCrossCheckService.LoadLatest()); } catch { }
                    try { boxFactors.Text = QpFactorRegistry.BuildReport(cfg, snap, st, pf, pr); } catch { }
                    if (tabs.SelectedIndex < 2) tabs.SelectedIndex = 1;
                });
            });
        }

        void RunOfficial()
        {
            if (busy) return;
            SetBusy(true, "正在刷新官方数据源（后台进行，不阻塞界面）...");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string msg;
                try
                {
                    QpP2SourceReport r = QpP2SourceService.ProbeAndSave(st, pr);
                    int ok = 0;
                    if (r.items != null) foreach (QpP2SourceItem it in r.items) if (it != null && it.status == "OK") ok++;
                    msg = "官方数据源已刷新：" + ok + " / " + (r.items == null ? 0 : r.items.Count) + " 项正常";
                }
                catch (Exception ex) { msg = "官方数据源刷新失败：" + ex.Message; }
                DoneOnUi(msg, delegate
                {
                    try { boxSources.Text = QpP2SourceService.BuildReport(QpP2SourceService.LoadLatest()); } catch { }
                    try { boxFactors.Text = QpFactorRegistry.BuildReport(cfg, snap, st, pf, pr); } catch { }
                    tabs.SelectedIndex = 3;
                });
            });
        }

        void RunResearch()
        {
            if (busy) return;
            SetBusy(true, "正在更新因子体检（后台计算，不阻塞界面）...");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string msg;
                try
                {
                    string d = QpFactorResearchService.RecordDaily();
                    QpFactorEvalReport r = QpFactorResearchService.EvaluateFromCache();
                    QpFactorResearchService.SaveEvaluation(r);
                    msg = "因子体检已更新：快照日 " + (string.IsNullOrEmpty(d) ? "无" : d) + " · " + r.symbols + " 个标的 · " + r.tradingDays + " 个交易日";
                }
                catch (Exception ex) { msg = "因子体检更新失败：" + ex.Message; }
                DoneOnUi(msg, delegate
                {
                    try { boxResearch.Text = QpFactorResearchService.ReportForCurrentCache(st, pf); } catch { }
                    tabs.SelectedIndex = 2;
                });
            });
        }
    }

    static class QpV41Scheduler
    {
        static int busy = 0;
        static DateTime lastCheck = DateTime.MinValue;

        // 收盘后自动任务：15:15 双源核验与因子日快照；20:00 追加官方数据源与复验；全程后台，不打扰前台
        public static void MaybeRunInBackground(PortfolioState st, PlanResult pr)
        {
            try
            {
                DateTime now = DateTime.Now;
                if (now.DayOfWeek == DayOfWeek.Saturday || now.DayOfWeek == DayOfWeek.Sunday) return;
                try { if (!QpDataCalendar.IsTradingDay(now)) return; } catch { }
                if (now.TimeOfDay < new TimeSpan(15, 15, 0)) return;
                if ((now - lastCheck).TotalSeconds < 45) return;
                lastCheck = now;
                bool dueCross = QpCrossCheckService.IsDue(now);
                bool dueP2 = now.TimeOfDay >= new TimeSpan(20, 0, 0) && QpP2SourceService.IsDue(now);
                bool dueFactor = QpFactorResearchService.IsDailyDue(now);
                if (!dueCross && !dueP2 && !dueFactor) return;
                if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) return;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        if (dueCross)
                        {
                            QpCrossCheckReport r = QpCrossCheckService.Run(st, true);
                            QpCrossCheckService.SaveReport(r);
                        }
                        if (dueP2)
                        {
                            QpP2SourceReport p = QpP2SourceService.ProbeAll(st, pr);
                            QpP2SourceService.Save(p);
                        }
                        if (dueFactor || dueCross || dueP2)
                        {
                            QpFactorResearchService.RecordDaily();
                            QpFactorEvalReport ev = QpFactorResearchService.EvaluateFromCache();
                            QpFactorResearchService.SaveEvaluation(ev);
                        }
                    }
                    catch { }
                    finally { Interlocked.Exchange(ref busy, 0); }
                });
            }
            catch { }
        }
    }

    static class QpV41Cli
    {
        static string CombinedReport(AppConfig cfg, QuoteSnapshot s, PortfolioState st, PortfolioData pd, List<WatchItem> wl, PlanResult pr)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(QpFactorRegistry.BuildReport(cfg, s, st, pd, pr));
            sb.AppendLine("\n============================================================\n");
            sb.AppendLine(QpCrossCheckService.BuildReport(QpCrossCheckService.LoadLatest()));
            sb.AppendLine("\n============================================================\n");
            sb.AppendLine(QpP2SourceService.BuildReport(QpP2SourceService.LoadLatest()));
            sb.AppendLine("\n============================================================\n");
            sb.AppendLine(QpFactorResearchService.ReportForCurrentCache(st, pd));
            return sb.ToString();
        }

        public static void FactorReport(string path)
        {
            AppConfig cfg = ConfigStore.Load();
            PortfolioData data = PortfolioStore.LoadOrMigrate(cfg);
            PortfolioState st = PortfolioStore.BuildState(data);
            PortfolioStore.SyncConfig(data, cfg, st);
            List<WatchItem> wl = WatchStore.Load();
            QuoteSnapshot s = HistoryStore.LoadLatest();
            PlanResult pr = null;
            try { pr = PlanService.BuildNow(PlanStore.LoadConfig(data), data, st, s, false); } catch { }
            File.WriteAllText(path, CombinedReport(cfg, s, st, data, wl, pr), new UTF8Encoding(false));
        }

        public static void FactorResearch(string path)
        {
            File.WriteAllText(path, QpFactorResearchService.ReportForCurrentCache(), new UTF8Encoding(false));
        }

        public static void FactorRefresh(string path)
        {
            AppConfig cfg = ConfigStore.Load();
            PortfolioData data = PortfolioStore.LoadOrMigrate(cfg);
            PortfolioState st = PortfolioStore.BuildState(data);
            PortfolioStore.SyncConfig(data, cfg, st);
            List<WatchItem> wl = WatchStore.Load();
            QuoteSnapshot s = HistoryStore.LoadLatest();
            PlanResult pr = null;
            try { pr = PlanService.BuildNow(PlanStore.LoadConfig(data), data, st, s, false); } catch { }
            try { QpCrossCheckService.RunAndSave(st, true); } catch { }
            try { QpP2SourceService.ProbeAndSave(st, pr); } catch { }
            try { QpFactorResearchService.RecordDaily(); QpFactorResearchService.SaveEvaluation(QpFactorResearchService.EvaluateFromCache()); } catch { }
            File.WriteAllText(path, CombinedReport(cfg, s, st, data, wl, pr), new UTF8Encoding(false));
        }
    }
}
