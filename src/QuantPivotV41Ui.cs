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
        TextBox boxFactors, boxCross, boxResearch, boxSources, boxRobust, boxForward;
        Label status;
        Button btnOfficial, btnCross, btnResearch, btnNewLock, btnPromote, btnCopy, btnClose;
        volatile bool busy;

        public QpFactorForm(AppConfig cfg, QuoteSnapshot s, PortfolioState st, PortfolioData pf, List<WatchItem> watch, PlanResult pr)
        {
            this.cfg = cfg; this.snap = s; this.st = st; this.pf = pf; this.watch = watch; this.pr = pr;
            Text = "因子中心 · 枢机 QuantPivot";
            StartPosition = FormStartPosition.CenterParent;
            MinimumSize = new Size(1160, 640);
            Size = new Size(1180, 780);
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
            status.SetBounds(18, 38, 330, 20);
            status.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            top.Controls.Add(status);

            btnClose = MakeTopButton("关闭", 80, true);
            btnCopy = MakeTopButton("复制本页", 112, false);
            btnResearch = MakeTopButton("更新体检", 100, false);
            btnNewLock = MakeTopButton("新建锁箱", 96, false);
            btnPromote = MakeTopButton("晋升管理", 96, false);
            btnCross = MakeTopButton("重新核验", 100, false);
            btnOfficial = MakeTopButton("刷新官方源", 124, false);
            top.Controls.Add(btnOfficial); top.Controls.Add(btnCross); top.Controls.Add(btnPromote); top.Controls.Add(btnNewLock); top.Controls.Add(btnResearch); top.Controls.Add(btnCopy); top.Controls.Add(btnClose);
            top.Resize += delegate { LayoutTopButtons(top); };
            LayoutTopButtons(top);
            btnClose.Click += delegate { Close(); };
            btnCopy.Click += delegate { CopyCurrent(); };
            btnOfficial.Click += delegate { RunOfficial(); };
            btnCross.Click += delegate { RunCrossCheck(); };
            btnResearch.Click += delegate { RunResearch(); };
            btnNewLock.Click += delegate { RunNewLockbox(); };
            btnPromote.Click += delegate { OpenPromotion(); };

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
            tabs.TabPages.Add(MakePage("稳健性与过拟合", out boxRobust));
            tabs.TabPages.Add(MakePage("前向与归因", out boxForward));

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
            Place(btnNewLock, ref right);
            Place(btnPromote, ref right);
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

        static string ReadOr(string path, string fallback)
        {
            try { if (File.Exists(path)) { string t = File.ReadAllText(path, Encoding.UTF8); if (!string.IsNullOrEmpty(t)) return t; } } catch { }
            return fallback;
        }

        void LoadAllTexts()
        {
            try { boxFactors.Text = QpFactorRegistry.BuildReport(cfg, snap, st, pf, pr); }
            catch (Exception ex) { boxFactors.Text = "因子台账生成失败：" + ex.Message; }
            try { boxCross.Text = QpCrossCheckService.BuildReport(QpCrossCheckService.LoadLatest()); }
            catch (Exception ex) { boxCross.Text = "双源核验报告读取失败：" + ex.Message; }
            try
            {
                string v3Path = QpResearchV44Service.FactorReportPath;
                if (File.Exists(v3Path)) boxResearch.Text = File.ReadAllText(v3Path, Encoding.UTF8);
                else boxResearch.Text = QpFactorResearchService.ReportForCurrentCache(st, pf);
            }
            catch (Exception ex) { boxResearch.Text = "因子体检生成失败：" + ex.Message; }
            try { boxSources.Text = QpP2SourceService.BuildReport(QpP2SourceService.LoadLatest()); }
            catch (Exception ex) { boxSources.Text = "官方数据源报告读取失败：" + ex.Message; }
            boxRobust.Text = ReadOr(QpResearchV44Service.RobustReportPath, "尚无策略稳健性与组合回测报告。\r\n点击右上角「更新体检」生成（会联网补齐 54 只研究池与 7 大核心资产日K，缺失项明确标注、不补造；只读不改操作单/权重）。");
            boxForward.Text = ReadOr(QpResearchV44Service.ForwardReportPath, "尚无前向验证与因子归因报告。\r\n点击右上角「更新体检」生成；纸面模拟从 data\\paper 只读统计，样本不足时闸门保持未通过（不会自动调权）。");
        }

        void RefreshSavedTexts()
        {
            try { boxFactors.Text = QpFactorRegistry.BuildReport(cfg, snap, st, pf, pr); } catch { }
            boxResearch.Text = ReadOr(QpResearchV44Service.FactorReportPath, boxResearch.Text);
            boxRobust.Text = ReadOr(QpResearchV44Service.RobustReportPath, boxRobust.Text);
            boxForward.Text = ReadOr(QpResearchV44Service.ForwardReportPath, boxForward.Text);
        }

        void CopyCurrent()
        {
            try
            {
                string t = "";
                if (tabs.SelectedIndex == 0) t = boxFactors.Text;
                else if (tabs.SelectedIndex == 1) t = boxCross.Text;
                else if (tabs.SelectedIndex == 2) t = boxResearch.Text;
                else if (tabs.SelectedIndex == 3) t = boxSources.Text;
                else if (tabs.SelectedIndex == 4) t = boxRobust.Text;
                else t = boxForward.Text;
                Clipboard.SetText(t ?? "");
                status.Text = "已复制当前页内容";
            }
            catch (Exception ex) { status.Text = "复制失败：" + ex.Message; }
        }

        void SetBusy(bool b, string msg)
        {
            busy = b;
            try { btnOfficial.Enabled = !b; btnCross.Enabled = !b; btnResearch.Enabled = !b; btnNewLock.Enabled = !b; btnPromote.Enabled = !b; } catch { }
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
            SetBusy(true, "正在更新研究（54 池/中性化/稳健性/组合回测/前向，后台运行）...");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string msg;
                try
                {
                    QpResearchUpdateResult r = QpResearchV44Service.UpdateAll(st, pf, pr, null, true);
                    msg = "研究已更新：" + (r.snapshot != null ? (r.snapshot.universeLoaded + "/" + r.snapshot.universeTotal + " 池 · " + r.snapshot.symbols + " 标的 · " + r.snapshot.tradingDays + " 日") : "无数据") + (r.errors.Count > 0 ? (" · 异常：" + string.Join("；", r.errors.ToArray())) : "");
                }
                catch (Exception ex) { msg = "研究更新失败：" + ex.Message; }
                DoneOnUi(msg, delegate
                {
                    RefreshSavedTexts();
                    tabs.SelectedIndex = 2;
                });
            });
        }

        void RunNewLockbox()
        {
            if (busy) return;
            if (MessageBox.Show("新建锁箱会把当前最后 12 个月（不足则最后 20% 交易日）作为新的固定留出样本并打开一次；旧锁箱作废。\r\n锁箱规则冻结后只应跑一次，确定继续？", "新建锁箱", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
            SetBusy(true, "正在新建锁箱并一次性评估（后台运行）...");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string msg;
                try
                {
                    QpUniverseEnsureResult uni = QpFactorUniverseService.EnsureCache(true);
                    QpFactorPanel panel = QpFactorResearchService.BuildPanelFromCache();
                    QpLockboxResult lr = QpLockboxService.CreateNewLockbox(panel, QpResearchV44Service.RuleVersion, "界面人工新建");
                    QpResearchUpdateResult r = QpResearchV44Service.UpdateAll(st, pf, pr, null, true);
                    msg = lr.message;
                }
                catch (Exception ex) { msg = "新建锁箱失败：" + ex.Message; }
                DoneOnUi(msg, delegate { RefreshSavedTexts(); tabs.SelectedIndex = 4; });
            });
        }

        void OpenPromotion()
        {
            if (busy) return;
            using (QpPromotionForm dlg = new QpPromotionForm())
            {
                dlg.ShowDialog(this);
                RefreshSavedTexts();
            }
        }
    }

    // v4.4 因子晋升人工确认窗口：候选→观察→试用→启用→退役；禁止自动调权
    class QpPromotionForm : Form
    {
        ListBox list;
        TextBox boxApprovedBy, boxNote;
        Label status;
        QpPromotionDoc doc;

        public QpPromotionForm()
        {
            Text = "因子晋升管理 · 人工确认";
            StartPosition = FormStartPosition.CenterParent;
            MinimumSize = new Size(760, 520);
            Size = new Size(820, 580);
            BackColor = Color.FromArgb(246, 248, 252);
            Font = new Font("Microsoft YaHei UI", 10f);
            ShowInTaskbar = false;
            Label lb = new Label();
            lb.Text = "候选 → 观察 → 试用 → 启用 → 退役（必须人工确认；纸面模拟前向验证未通过时禁止启用）";
            lb.AutoSize = false; lb.Dock = DockStyle.Top; lb.Height = 30;
            lb.Padding = new Padding(12, 6, 0, 0);
            lb.ForeColor = Color.FromArgb(40, 54, 74);
            list = new ListBox();
            list.Dock = DockStyle.Fill;
            list.Font = new Font("Microsoft YaHei UI", 10f);
            list.IntegralHeight = false;
            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom; bottom.Height = 128; bottom.BackColor = Color.White;
            Label l1 = new Label(); l1.Text = "人工确认人（必填）"; l1.AutoSize = false; l1.SetBounds(12, 10, 150, 22); bottom.Controls.Add(l1);
            boxApprovedBy = new TextBox(); boxApprovedBy.SetBounds(168, 8, 160, 26); bottom.Controls.Add(boxApprovedBy);
            Label l2 = new Label(); l2.Text = "备注"; l2.AutoSize = false; l2.SetBounds(342, 10, 40, 22); bottom.Controls.Add(l2);
            boxNote = new TextBox(); boxNote.SetBounds(386, 8, 390, 26); boxNote.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; bottom.Controls.Add(boxNote);
            Button bAdv = MakeBtn("推进下一阶段", 130); bAdv.Left = 12; bAdv.Top = 46; bottom.Controls.Add(bAdv);
            Button bRet = MakeBtn("退役", 90); bRet.Left = 152; bRet.Top = 46; bottom.Controls.Add(bRet);
            Button bRef = MakeBtn("刷新", 80); bRef.Left = 252; bRef.Top = 46; bottom.Controls.Add(bRef);
            Button bClose = MakeBtn("关闭", 80); bClose.Left = 342; bClose.Top = 46; bottom.Controls.Add(bClose);
            status = new Label(); status.AutoSize = false; status.SetBounds(12, 86, 760, 32); status.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top; status.ForeColor = Color.FromArgb(70, 90, 115); bottom.Controls.Add(status);
            Controls.Add(list); Controls.Add(bottom); Controls.Add(lb);
            bAdv.Click += delegate { Advance(); };
            bRet.Click += delegate { Retire(); };
            bRef.Click += delegate { LoadDoc(); };
            bClose.Click += delegate { Close(); };
            LoadDoc();
        }

        Button MakeBtn(string text, int w)
        {
            Button b = new Button();
            b.Text = text; b.Width = w; b.Height = 30; b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Color.FromArgb(200, 210, 224); b.BackColor = Color.White;
            return b;
        }

        void LoadDoc()
        {
            doc = QpFactorPromotionService.Load();
            list.Items.Clear();
            if (doc.items == null || doc.items.Count == 0)
            {
                list.Items.Add("尚无生命周期记录；请先在主窗口点击「更新体检」生成研究结果。");
                return;
            }
            foreach (QpPromotionItem it in doc.items)
            {
                bool prod = QpFactorPromotionService.IsProduction(it.factorId);
                list.Items.Add(it.factorId + "  " + it.name + "  [" + QpFactorPromotionService.Label(it.state) + "]  证据:" + (it.evidencePassed ? "通过" : "未过") + "  前向:" + (it.forwardGatePassed ? "通过" : "未通过") + (prod ? "  (生产基线)" : "") + (string.IsNullOrEmpty(it.note) ? "" : "  · " + it.note));
            }
        }

        QpPromotionItem SelectedItem()
        {
            int idx = list.SelectedIndex;
            if (doc == null || doc.items == null || idx < 0 || idx >= doc.items.Count) return null;
            return doc.items[idx];
        }

        void Advance()
        {
            QpPromotionItem it = SelectedItem();
            if (it == null) { status.Text = "请先在列表中选择一个因子。"; return; }
            string approved = boxApprovedBy.Text.Trim();
            if (approved.Length == 0) { status.Text = "必须填写人工确认人后才能推进。"; return; }
            string msg;
            bool ok = QpFactorPromotionService.Advance(it.factorId, approved, boxNote.Text.Trim(), it.forwardGatePassed, out msg);
            status.Text = msg;
            if (ok) LoadDoc();
        }

        void Retire()
        {
            QpPromotionItem it = SelectedItem();
            if (it == null) { status.Text = "请先在列表中选择一个因子。"; return; }
            string approved = boxApprovedBy.Text.Trim();
            if (approved.Length == 0) { status.Text = "必须填写人工确认人后才能退役。"; return; }
            if (MessageBox.Show("确定将 " + it.factorId + " 标记为退役？该操作需要人工确认并写入历史。", "因子退役", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
            string msg;
            bool ok = QpFactorPromotionService.Retire(it.factorId, approved, boxNote.Text.Trim(), out msg);
            status.Text = msg;
            if (ok) LoadDoc();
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
                DateTime now = QpClock.Now;
                if (!QpTradeCalendar.IsTradingDay(now, null)) return;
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
                            PortfolioData pd = PortfolioStore.LoadOrMigrate(ConfigStore.Load());
                            PortfolioState st2 = PortfolioStore.BuildState(pd);
                            PortfolioStore.SyncConfig(pd, ConfigStore.Load(), st2);
                            QpResearchUpdateResult ur = QpResearchV44Service.UpdateAll(st2, pd, pr, null, true);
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
            sb.AppendLine("\n============================================================\n");
            try
            {
                if (File.Exists(QpResearchV44Service.FactorReportPath)) sb.AppendLine(File.ReadAllText(QpResearchV44Service.FactorReportPath, Encoding.UTF8));
                if (File.Exists(QpResearchV44Service.RobustReportPath)) sb.AppendLine(File.ReadAllText(QpResearchV44Service.RobustReportPath, Encoding.UTF8));
                if (File.Exists(QpResearchV44Service.ForwardReportPath)) sb.AppendLine(File.ReadAllText(QpResearchV44Service.ForwardReportPath, Encoding.UTF8));
            }
            catch { }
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
            try { QpResearchV44Service.UpdateAll(st, data, pr, PlanStore.LoadConfig(data), true); } catch { }
            File.WriteAllText(path, CombinedReport(cfg, s, st, data, wl, pr), new UTF8Encoding(false));
        }

        public static void ResearchUpdate(string path)
        {
            AppConfig cfg = ConfigStore.Load();
            PortfolioData data = PortfolioStore.LoadOrMigrate(cfg);
            PortfolioState st = PortfolioStore.BuildState(data);
            PortfolioStore.SyncConfig(data, cfg, st);
            QuoteSnapshot s = HistoryStore.LoadLatest();
            PlanResult pr = null;
            try { pr = PlanService.BuildNow(PlanStore.LoadConfig(data), data, st, s, false); } catch { }
            QpResearchUpdateResult r = QpResearchV44Service.UpdateAll(st, data, pr, PlanStore.LoadConfig(data), true);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(r.summary);
            if (r.errors.Count > 0) sb.AppendLine("errors=" + string.Join(" | ", r.errors.ToArray()));
            if (File.Exists(QpResearchV44Service.FactorReportPath)) sb.AppendLine(File.ReadAllText(QpResearchV44Service.FactorReportPath, Encoding.UTF8));
            if (File.Exists(QpResearchV44Service.RobustReportPath)) sb.AppendLine(File.ReadAllText(QpResearchV44Service.RobustReportPath, Encoding.UTF8));
            if (File.Exists(QpResearchV44Service.ForwardReportPath)) sb.AppendLine(File.ReadAllText(QpResearchV44Service.ForwardReportPath, Encoding.UTF8));
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        public static void LockboxNew(string path)
        {
            QpFactorUniverseService.EnsureCache(true);
            QpFactorPanel panel = QpFactorResearchService.BuildPanelFromCache();
            QpLockboxResult lr = QpLockboxService.CreateNewLockbox(panel, QpResearchV44Service.RuleVersion, "命令行人工新建");
            File.WriteAllText(path, lr.message, new UTF8Encoding(false));
        }

        public static void TrialAdd(string path, string module, string desc, string fields)
        {
            QpTrialEntry e = QpTrialRegistryService.RecordTrial(module, desc, fields, "命令行登记");
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("已登记试验：" + e.id + " " + e.module + " " + e.description + "（字段：" + string.Join(",", e.changedFields.ToArray()) + "）");
            sb.AppendLine(QpTrialRegistryService.SummaryText());
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        public static void Promote(string path, string factorId, string approvedBy, string note, bool retire)
        {
            string msg;
            bool ok;
            if (retire) ok = QpFactorPromotionService.Retire(factorId, approvedBy, note, out msg);
            else
            {
                QpPromotionDoc doc = QpFactorPromotionService.Load();
                bool fwd = false;
                if (doc.items != null) foreach (QpPromotionItem it in doc.items) if (it != null && it.factorId == factorId) { fwd = it.forwardGatePassed; break; }
                ok = QpFactorPromotionService.Advance(factorId, approvedBy, note, fwd, out msg);
            }
            File.WriteAllText(path, (ok ? "OK " : "FAIL ") + msg, new UTF8Encoding(false));
        }

        public static void ResearchReportFile(string path, string which)
        {
            string src = which == "robust" ? QpResearchV44Service.RobustReportPath : (which == "forward" ? QpResearchV44Service.ForwardReportPath : QpResearchV44Service.FactorReportPath);
            if (File.Exists(src)) File.WriteAllText(path, File.ReadAllText(src, Encoding.UTF8), new UTF8Encoding(false));
            else File.WriteAllText(path, "尚无对应报告；请先执行 --research 或 --factorrefresh。", new UTF8Encoding(false));
        }
    }
}
