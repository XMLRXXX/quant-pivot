using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace QuantPivot
{
    // ======================= 独立定投计划 =======================
    class DcaPlan
    {
        public string id { get; set; }
        public string code { get; set; }
        public string name { get; set; }
        public double amount { get; set; }
        public int day { get; set; }             // 每月 1-28 日
        public string startDate { get; set; }
        public bool enabled { get; set; }
        public string note { get; set; }
        public long createdAt { get; set; }
        public DcaPlan() { id = ""; code = ""; name = ""; amount = 0; day = 1; startDate = ""; enabled = true; note = ""; }
    }

    class DcaRun
    {
        public string id { get; set; }
        public string planId { get; set; }
        public string period { get; set; }       // yyyy-MM
        public string date { get; set; }
        public double amount { get; set; }
        public double nav { get; set; }
        public double shares { get; set; }
        public string tradeId { get; set; }
        public string note { get; set; }
        public DcaRun() { id = ""; planId = ""; period = ""; date = ""; amount = 0; nav = 0; shares = 0; tradeId = ""; note = ""; }
    }

    static class QpDca
    {
        public static DateTime NextDueDate(DcaPlan p, PlanConfig cfg, DateTime now)
        {
            DateTime start = now.Date;
            if (p != null && !string.IsNullOrEmpty(p.startDate))
            {
                DateTime s;
                if (DateTime.TryParseExact(p.startDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out s)) start = s.Date;
            }
            int day = p == null ? 1 : Math.Max(1, Math.Min(28, p.day));
            int y = now.Year, m = now.Month;
            Func<int, int, DateTime> make = delegate(int yy, int mm)
            {
                int d = Math.Min(day, DateTime.DaysInMonth(yy, mm));
                return new DateTime(yy, mm, d);
            };
            DateTime due = make(y, m);
            int guard = 0;
            while (due < start && guard++ < 36) { m++; if (m > 12) { m = 1; y++; } due = make(y, m); }
            guard = 0;
            while (HasRun(p, cfg, due) && guard++ < 36) { m++; if (m > 12) { m = 1; y++; } due = make(y, m); }
            return due;
        }

        public static bool HasRun(DcaPlan p, PlanConfig cfg, DateTime due)
        {
            if (p == null || cfg == null || cfg.dcaRuns == null) return false;
            string period = due.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            foreach (DcaRun r in cfg.dcaRuns) if (r != null && r.planId == p.id && r.period == period) return true;
            return false;
        }

        public static string PeriodOf(DcaPlan p, PlanConfig cfg, DateTime now)
        {
            return NextDueDate(p, cfg, now).ToString("yyyy-MM", CultureInfo.InvariantCulture);
        }

        public static void Totals(DcaPlan p, PlanConfig cfg, PortfolioState st, out int count, out double invested, out double shares, out int knownShares, out double estProfit, out bool hasProfit)
        {
            count = 0; invested = 0; shares = 0; knownShares = 0; estProfit = 0; hasProfit = false;
            if (p == null || cfg == null || cfg.dcaRuns == null) return;
            foreach (DcaRun r in cfg.dcaRuns)
            {
                if (r == null || r.planId != p.id) continue;
                count++; invested += r.amount; shares += r.shares; if (r.nav > 0) knownShares++;
            }
            if (st != null && st.ActiveHoldings != null && invested > 0)
            {
                foreach (HoldingConfig h in st.ActiveHoldings)
                {
                    if (h == null || h.code != p.code) continue;
                    double cost = h.amount - h.holdingProfit;
                    if (cost > 0.01) { estProfit = h.holdingProfit * invested / cost; hasProfit = true; }
                    break;
                }
            }
        }

        public static DcaRun Record(string planId, double nav, AppConfig config, PortfolioData data, PlanConfig cfg, out string error)
        {
            error = "";
            DateTime now = DateTime.Now;
            string today = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            DcaPlan p = null;
            if (cfg != null && cfg.dcaPlans != null) foreach (DcaPlan x in cfg.dcaPlans) if (x != null && x.id == planId) p = x;
            if (p == null) { error = "定投计划不存在"; return null; }
            if (!p.enabled) { error = "计划已暂停，请先启用"; return null; }
            DateTime due = NextDueDate(p, cfg, now);
            if (now.Date < due) { error = "未到扣款日（" + due.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "），届时再记一期"; return null; }
            PortfolioState st = PortfolioStore.BuildState(data);
            PortfolioFund f = PortfolioStore.FindFund(data, p.code);
            if (f == null) { error = "持仓中未找到该基金"; return null; }
            if (f.exchangeTraded) { error = "场内基金不适用场外定投记录"; return null; }
            if (f.purchasePaused) { error = "该基金已暂停申购（以基金公告为准），本次不记账"; return null; }
            if (f.maxDailyBuy > 0 && p.amount > f.maxDailyBuy + 0.005) { error = "每期 " + p.amount.ToString("N2", CultureInfo.InvariantCulture) + " 超过单日限购 ¥" + f.maxDailyBuy.ToString("N2", CultureInfo.InvariantCulture) + "，请调整金额或分笔"; return null; }
            if (nav < 0) { error = "确认净值需为大于 0 的数字，或留空"; return null; }
            string period = due.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            double fee = Math.Round(QpFeeGuard.BuyFeeAmount(f, p.amount), 2);
            TradeRecord t = PortfolioStore.AddTrade(data, p.code, "buy", Math.Round(p.amount, 2), 0, today, "定投 " + p.name + " " + period);
            t.status = "confirmed";
            t.fee = fee;
            t.confirmDate = QpFeeGuard.EstimateConfirmDate(f, now).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (cfg.dcaRuns == null) cfg.dcaRuns = new List<DcaRun>();
            DcaRun run = new DcaRun();
            run.id = Guid.NewGuid().ToString("N"); run.planId = p.id; run.period = period; run.date = today;
            run.amount = Math.Round(p.amount, 2); run.nav = nav; run.shares = nav > 0 ? Math.Round(Math.Max(0, p.amount - fee) / nav, 4) : 0;
            run.tradeId = t.id; run.note = "定投扣款";
            cfg.dcaRuns.Add(run);
            return run;
        }
    }

    class DcaDialog : DialogBase
    {
        readonly AppConfig config;
        readonly PortfolioData data;
        readonly PlanConfig cfg;
        readonly Action afterChange;
        readonly List<PortfolioFund> funds = new List<PortfolioFund>();
        readonly QpCombo planCombo, fundCombo;
        readonly QpNumBox amountNum, dayNum, navNum;
        readonly QpDateBox startDate;
        readonly QpText noteBox;
        readonly Label summary, totals, hint;
        bool suppress;
        int selectedPlan = -1;

        public DcaDialog(AppConfig config, PortfolioData data, PlanConfig planConfig, Action afterChange)
            : base("定投计划", 760, 690, config)
        {
            this.config = config; this.data = data; this.cfg = planConfig; this.afterChange = afterChange;
            if (cfg.dcaPlans == null) cfg.dcaPlans = new List<DcaPlan>();
            if (cfg.dcaRuns == null) cfg.dcaRuns = new List<DcaRun>();
            SetSubtitle("独立于每日操作单 · 每月扣款日、每期金额、累计投入、份额与收益估算");

            LblMuted("选择计划（或新建）", 24, 12, 300, 22);
            planCombo = Combo(24, 36, 660, new string[] { "＋ 新建定投计划" }, 0);
            summary = Lbl("", 24, 78, 660, 46);
            summary.Font = BaseFont;
            summary.ForeColor = P.muted;

            Section("计划参数", 24, 130, 300);
            LblMuted("持仓基金", 24, 158, 200, 20);
            fundCombo = Combo(24, 180, 660, new string[0], 0);
            LblMuted("每期金额（元）", 24, 222, 180, 20);
            amountNum = Num(24, 244, 180, 0, 100000000, 0, 2);
            LblMuted("每月扣款日（1–28）", 220, 222, 120, 20);
            dayNum = Num(220, 244, 110, 1, 28, 1, 0);
            LblMuted("起始日期", 346, 222, 170, 20);
            startDate = DatePicker(346, 244, 170, DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            LblMuted("备注（可选）", 532, 222, 154, 20);
            noteBox = Tb(532, 244, 154, "", false);
            hint = LblMuted("扣款日遇周末/节假日按平台规则处理；到扣款日点「记一期」写入已确认买入流水。", 24, 286, 660, 34);

            Section("执行概览", 24, 326, 300);
            totals = Lbl("", 24, 352, 660, 54);
            totals.Font = BaseFont;
            totals.ForeColor = P.ink2;
            LblMuted("确认净值（选填，有净值才累计份额）", 24, 418, 300, 20);
            navNum = Num(24, 440, 180, 0, 1000000, 0, 4);
            LblMuted("收益估算按当前持仓收益率折算，实际以销售平台确认单为准。", 220, 446, 460, 24);

            planCombo.SelectedIndexChanged += delegate { if (!suppress) OnSelectPlan(); };
            BuildFundCombo("");
            Button btnSave = Btn("保存计划", 0, 0, 92, 36, true); PlaceFooterLeft(btnSave, 24); btnSave.Click += delegate { SavePlan(); };
            Button btnRecord = Btn("记一期", 0, 0, 88, 36, false); PlaceFooterLeft(btnRecord, 124); btnRecord.Click += delegate { RecordRun(); };
            Button btnToggle = Btn("启用/暂停", 0, 0, 92, 36, false); PlaceFooterLeft(btnToggle, 220); btnToggle.Click += delegate { TogglePlan(); };
            Button btnDelete = DangerBtn("删除", 0, 0, 76, 36); PlaceFooterLeft(btnDelete, 320); btnDelete.Click += delegate { DeletePlan(); };
            Button btnClose = Btn("关闭", 0, 0, 76, 36, false); PlaceFooterLeft(btnClose, 404); btnClose.Click += delegate { DialogResult = DialogResult.OK; Close(); };
            RefreshPlanCombo(-1);
            LoadPlan(-1);
        }

        void BuildFundCombo(string selectCode)
        {
            funds.Clear();
            PortfolioState st = PortfolioStore.BuildState(data);
            List<string> names = new List<string>();
            int sel = 0;
            foreach (HoldingConfig h in st.ActiveHoldings)
            {
                PortfolioFund f = PortfolioStore.FindFund(data, h.code);
                if (f != null) funds.Add(f); else { f = new PortfolioFund(); f.code = h.code; f.name = h.name; funds.Add(f); }
                if (h.code == selectCode) sel = names.Count;
                names.Add(h.name + " · " + h.code);
            }
            suppress = true;
            fundCombo.SetItems(names, funds.Count == 0 ? 0 : sel);
            suppress = false;
        }

        void RefreshPlanCombo(int select)
        {
            List<string> items = new List<string>();
            items.Add("＋ 新建定投计划");
            foreach (DcaPlan p in cfg.dcaPlans)
            {
                DcaPlan x = p;
                items.Add((x.enabled ? "" : "[暂停] ") + x.name + " · " + x.code + " · 每期¥" + x.amount.ToString("N0", CultureInfo.InvariantCulture) + " · 每月" + x.day + "日");
            }
            suppress = true;
            planCombo.SetItems(items, Math.Max(0, Math.Min(items.Count - 1, select)));
            suppress = false;
        }

        void OnSelectPlan()
        {
            int idx = planCombo.SelectedIndex - 1;
            LoadPlan(idx);
        }

        void LoadPlan(int idx)
        {
            selectedPlan = idx >= 0 && idx < cfg.dcaPlans.Count ? idx : -1;
            if (selectedPlan >= 0)
            {
                DcaPlan p = cfg.dcaPlans[selectedPlan];
                BuildFundCombo(p.code);
                amountNum.Value = (decimal)Math.Max(0, p.amount);
                dayNum.Value = Math.Max(1, Math.Min(28, p.day));
                DateTime sd;
                if (!DateTime.TryParseExact(p.startDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out sd)) sd = DateTime.Today;
                startDate.Value = sd;
                noteBox.Text = p.note ?? "";
            }
            else
            {
                BuildFundCombo("");
                amountNum.Value = 0; dayNum.Value = 1; startDate.Value = DateTime.Today; noteBox.Text = "";
            }
            UpdateSummary();
        }

        void UpdateSummary()
        {
            DateTime now = DateTime.Now;
            PortfolioState st = PortfolioStore.BuildState(data);
            if (selectedPlan < 0)
            {
                summary.Text = "新建计划：填写基金、每期金额与每月扣款日（1–28），保存后从起始日期开始计算扣款日。";
                totals.Text = "累计投入 — · 累计份额 — · 收益估算 —";
                hint.Text = "扣款日遇周末/节假日按平台规则处理；到扣款日点「记一期」写入已确认买入流水。";
                return;
            }
            DcaPlan p = cfg.dcaPlans[selectedPlan];
            DateTime due = QpDca.NextDueDate(p, cfg, now);
            bool isDue = now.Date >= due;
            summary.Text = (p.enabled ? "启用中" : "已暂停") + " · " + (isDue ? (now.Date > due ? "已过扣款日 " : "今日待扣款 ") : "下次扣款 ") + due.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " · 起始 " + p.startDate + (string.IsNullOrEmpty(p.note) ? "" : " · " + p.note);
            int cnt, known; double invested, shares, est; bool has;
            QpDca.Totals(p, cfg, st, out cnt, out invested, out shares, out known, out est, out has);
            totals.Text = "累计投入 ¥" + invested.ToString("N2", CultureInfo.InvariantCulture) + "（" + cnt + " 期） · 累计份额 " + (known > 0 ? shares.ToString("F4", CultureInfo.InvariantCulture) + "（已录净值 " + known + " 期）" : "—") + " · 收益估算 " + (has ? ((est >= 0 ? "+" : "") + "¥" + est.ToString("N2", CultureInfo.InvariantCulture)) : "—");
            hint.Text = "扣款日按每月 " + p.day + " 日（遇周末/节假日按平台规则处理）；记一期写入已确认买入流水。";
        }

        void SavePlan()
        {
            if (funds.Count == 0 || fundCombo.SelectedIndex < 0 || fundCombo.SelectedIndex >= funds.Count) { MessageBox.Show(this, "请先添加持仓基金。", "定投计划", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            double amount = (double)amountNum.Value;
            if (amount <= 0) { MessageBox.Show(this, "每期金额需大于 0。", "定投计划", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            PortfolioFund f = funds[fundCombo.SelectedIndex];
            DcaPlan p;
            if (selectedPlan >= 0) p = cfg.dcaPlans[selectedPlan];
            else { p = new DcaPlan(); p.id = Guid.NewGuid().ToString("N"); p.createdAt = DateTime.Now.Ticks; cfg.dcaPlans.Add(p); }
            p.code = f.code; p.name = f.name; p.amount = Math.Round(amount, 2); p.day = (int)dayNum.Value;
            p.startDate = startDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); p.note = noteBox.Text.Trim();
            PlanStore.SaveConfig(cfg);
            int newIdx = cfg.dcaPlans.IndexOf(p) + 1;
            RefreshPlanCombo(newIdx);
            LoadPlan(newIdx - 1);
            if (afterChange != null) afterChange();
        }

        void RecordRun()
        {
            if (selectedPlan < 0) { MessageBox.Show(this, "请先选择已有计划；新建计划请先点「保存计划」。", "定投计划", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            DcaPlan p = cfg.dcaPlans[selectedPlan];
            double nav = (double)navNum.Value;
            string err;
            DcaRun run = QpDca.Record(p.id, nav, config, data, cfg, out err);
            if (run == null) { MessageBox.Show(this, err, "定投计划", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            PlanStore.SaveConfig(cfg);
            PortfolioStore.Save(data);
            navNum.Value = 0;
            UpdateSummary();
            if (afterChange != null) afterChange();
            MessageBox.Show(this, "已记定投 " + run.period + "：¥" + run.amount.ToString("N2", CultureInfo.InvariantCulture) + "，确认日 " + QpFeeGuard.EstimateConfirmDate(PortfolioStore.FindFund(data, p.code), DateTime.Now).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "。", "定投计划", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        void TogglePlan()
        {
            if (selectedPlan < 0) return;
            DcaPlan p = cfg.dcaPlans[selectedPlan];
            p.enabled = !p.enabled;
            PlanStore.SaveConfig(cfg);
            int newIdx = selectedPlan + 1;
            RefreshPlanCombo(newIdx);
            LoadPlan(newIdx - 1);
            if (afterChange != null) afterChange();
        }

        void DeletePlan()
        {
            if (selectedPlan < 0) return;
            if (MessageBox.Show(this, "删除该定投计划？历史交易流水与执行记录保留。", "定投计划", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            cfg.dcaPlans.RemoveAt(selectedPlan);
            PlanStore.SaveConfig(cfg);
            RefreshPlanCombo(-1);
            LoadPlan(-1);
            if (afterChange != null) afterChange();
        }
    }

    // ======================= 基金公告：限购 / 暂停申赎 / 巨额赎回 =======================
    class QpAnnouncementItem { public string ID { get; set; } public string TITLE { get; set; } public string PUBLISHDATEDesc { get; set; } public string PUBLISHDate { get; set; } }
    class QpAnnouncementList { public List<QpAnnouncementItem> Data { get; set; } }
    class QpAnnouncementContent { public string notice_content { get; set; } }
    class QpAnnouncementContentResp { public QpAnnouncementContent data { get; set; } }

    class QpAnnouncementResult
    {
        public bool ok;
        public string purchase = "", redeem = "";
        public bool giant;
        public string giantDate = "";
        public double limitAmount;
        public bool limitUnknown;
        public bool scopeLimited;
        public string date = "", title = "", artCode = "", error = "";
    }

    static class QpFundAnnouncements
    {
        static string Clean(string s)
        {
            if (s == null) return "";
            s = Regex.Replace(s, "<[^>]+>", " ");
            s = s.Replace("&nbsp;", " ").Replace("&amp;", "&");
            return Regex.Replace(s, "\\s+", " ").Trim();
        }

        public static double ParseLimitAmount(string content)
        {
            string s = Regex.Replace(Clean(content), "\\s+", "");
            if (s.Length == 0) return 0;
            Match m = Regex.Match(s, "金额[（(]单位[：:]\\s*(万元|元)[）)]\\s*([\\d,]+(?:\\.\\d+)?)");
            if (m.Success)
            {
                double n;
                if (double.TryParse(m.Groups[2].Value.Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out n) && n > 0)
                    return m.Groups[1].Value == "万元" ? n * 10000 : n;
            }
            string[] pats = new string[]
            {
                "(?:限制|调整)[^。；]{0,100}?金额[^0-9]{0,40}?([\\d,]+(?:\\.\\d+)?)(万元|元)",
                "(?:申购|定投|转换转入)[^。；]{0,60}?(?:不超过|上限为|限额为|限制为)[^0-9]{0,20}?([\\d,]+(?:\\.\\d+)?)(万元|元)",
                "(?:限制|调整)[^。；]{0,100}?([\\d,]+(?:\\.\\d+)?)(万元|元)[^。；]{0,20}(?:申购|定投|转换转入)"
            };
            foreach (string pat in pats)
            {
                m = Regex.Match(s, pat);
                if (!m.Success) continue;
                double n;
                if (double.TryParse(m.Groups[1].Value.Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out n) && n > 0)
                    return m.Groups[2].Value == "万元" ? n * 10000 : n;
            }
            return 0;
        }

        static bool ScopedOnly(string title)
        {
            string t = Clean(title);
            if (t.Length == 0) return false;
            if (Regex.IsMatch(t, "(?:直销|代销|销售|特定|部分|个别)[^。；]{0,8}机构[^。；]{0,20}暂停")) return true;
            if (t.Contains("非港股通交易日")) return true;
            if (t.Contains("港股通交易日") && t.Contains("暂停")) return true;
            if (Regex.IsMatch(t, "仅[^。；]{0,16}(?:直销|代销|销售|特定|部分|个别)[^。；]{0,8}(?:机构|渠道)")) return true;
            return false;
        }

        public static string ClassifyPurchase(string title)
        {
            string t = Clean(title);
            if (t.Length == 0) return "";
            if (ScopedOnly(t)) return "";
            if (Regex.IsMatch(t, "终止.*(?:销售|代销|办理)|销售业务|代销机构|销售机构") && !Regex.IsMatch(t, "暂停.*赎回|恢复.*申购")) return "";
            Match pm = Regex.Match(t, "暂停([^。；]{0,20}?)申购");
            if (pm.Success && !t.Contains("恢复")) return pm.Groups[1].Value.Contains("大额") ? "limit" : "pause";
            if (Regex.IsMatch(t, "限制[^。；]{0,24}?(?:申购|定投|转换转入)|限制申购|暂停大额申购|调整[^。；]{0,24}?大额申购") && !t.Contains("恢复")) return "limit";
            if (Regex.IsMatch(t, "恢复[^。；]{0,24}?(?:申购|定投|转换转入)|取消[^。；]{0,24}?(?:大额)?申购限制")) return "resume";
            return "";
        }

        public static string ClassifyRedeem(string title)
        {
            string t = Clean(title);
            if (t.Length == 0) return "";
            if (ScopedOnly(t)) return "";
            if (Regex.IsMatch(t, "暂停[^。；]{0,24}?赎回") && !t.Contains("恢复")) return "pause";
            if (Regex.IsMatch(t, "恢复[^。；]{0,24}?赎回")) return "resume";
            return "";
        }

        public static bool IsScoped(string title)
        {
            return ScopedOnly(title) && (Clean(title).Contains("暂停") || Clean(title).Contains("限制"));
        }

        public static bool IsGiant(string title)
        {
            return Clean(title).Contains("巨额赎回");
        }

        static bool Relevant(string title)
        {
            return ClassifyPurchase(title).Length > 0 || ClassifyRedeem(title).Length > 0 || IsGiant(title);
        }

        static string DateOf(QpAnnouncementItem a)
        {
            if (a == null) return "";
            string s = a.PUBLISHDATEDesc ?? a.PUBLISHDate ?? "";
            return s.Length >= 10 ? s.Substring(0, 10) : s;
        }

        public static QpAnnouncementResult Fetch(PortfolioFund fund)
        {
            QpAnnouncementResult r = new QpAnnouncementResult();
            string code = fund == null ? "" : (fund.code ?? "").Trim();
            if (!Regex.IsMatch(code, "^\\d{6}$")) { r.error = "基金代码无效"; return r; }
            try
            {
                string listUrl = "https://api.fund.eastmoney.com/f10/JJGG?callback=&fundcode=" + code + "&pageIndex=1&pageSize=10&type=5";
                string txt = Api.GetText(listUrl, Encoding.UTF8, "https://fundf10.eastmoney.com/");
                QpAnnouncementList list = Api.Deserialize<QpAnnouncementList>(txt);
                List<QpAnnouncementItem> items = list == null || list.Data == null ? new List<QpAnnouncementItem>() : list.Data;
                QpAnnouncementItem chosen = null, giant = null, latest = null, scoped = null;
                string purchase = "", redeem = "";
                foreach (QpAnnouncementItem a in items)
                {
                    if (a == null) continue;
                    if (IsScoped(a.TITLE))
                    {
                        if (scoped == null) scoped = a;
                        if (latest == null) latest = a;
                        continue;
                    }
                    if (latest == null && Relevant(a.TITLE)) latest = a;
                    if (purchase.Length == 0)
                    {
                        string c = ClassifyPurchase(a.TITLE);
                        if (c.Length > 0) { purchase = c; if (c == "limit" && chosen == null) chosen = a; }
                    }
                    if (redeem.Length == 0)
                    {
                        string c = ClassifyRedeem(a.TITLE);
                        if (c.Length > 0) redeem = c;
                    }
                    if (giant == null && IsGiant(a.TITLE)) { giant = a; if (chosen == null) chosen = a; }
                    if (purchase.Length > 0 && redeem.Length > 0 && giant != null) break;
                }
                string content = "";
                if (chosen != null && !string.IsNullOrEmpty(chosen.ID))
                {
                    try
                    {
                        string cu = "https://np-cnotice-fund.eastmoney.com/api/content/ann?art_code=" + Uri.EscapeDataString(chosen.ID) + "&client_source=web&page_index=1";
                        string ct = Api.GetText(cu, Encoding.UTF8, "https://fundf10.eastmoney.com/");
                        QpAnnouncementContentResp cr = Api.Deserialize<QpAnnouncementContentResp>(ct);
                        if (cr != null && cr.data != null) content = cr.data.notice_content ?? "";
                    }
                    catch { }
                }
                if (purchase == "limit") { r.limitAmount = ParseLimitAmount(content); r.limitUnknown = r.limitAmount <= 0; }
                QpAnnouncementItem top = chosen ?? latest;
                r.ok = true; r.purchase = purchase; r.redeem = redeem; r.giant = giant != null;
                r.scopeLimited = scoped != null;
                r.giantDate = giant == null ? "" : DateOf(giant);
                r.date = top == null ? "" : DateOf(top); r.title = top == null ? "" : (top.TITLE ?? ""); r.artCode = top == null ? "" : (top.ID ?? "");
                return r;
            }
            catch (Exception ex) { r.ok = false; r.error = ex.Message; return r; }
        }

        public static bool Apply(PortfolioFund fund, QpAnnouncementResult r, DateTime now)
        {
            if (fund == null || r == null || !r.ok) return false;
            string today = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            string prevNote = fund.annNote ?? "";
            if (r.purchase == "resume") { fund.purchasePaused = false; if (fund.annLimit) fund.maxDailyBuy = 0; fund.annLimit = false; fund.annApproxLimit = false; }
            else if (r.purchase == "pause") { fund.purchasePaused = true; if (fund.annLimit) fund.maxDailyBuy = 0; fund.annLimit = false; fund.annApproxLimit = false; }
            else if (r.purchase == "limit")
            {
                fund.purchasePaused = false; fund.annLimit = true;
                if (r.limitAmount > 0) { fund.maxDailyBuy = r.limitAmount; fund.annApproxLimit = false; }
                else { if (!(fund.maxDailyBuy > 0)) fund.maxDailyBuy = 1000; fund.annApproxLimit = true; }
            }
            if (r.redeem == "pause") fund.redeemPaused = true; else if (r.redeem == "resume") fund.redeemPaused = false;
            // 旧版会把“仅直销机构暂停/非港股通交易日暂停”误记为全渠道暂停；刷新到限定范围公告时撤销该自动标记。
            if (r.scopeLimited && r.purchase.Length == 0 && fund.purchasePaused && prevNote.IndexOf("暂停申购", StringComparison.Ordinal) >= 0)
            { fund.purchasePaused = false; fund.annLimit = false; fund.annApproxLimit = false; fund.maxDailyBuy = 0; }
            if (r.scopeLimited && r.redeem.Length == 0 && fund.redeemPaused && prevNote.IndexOf("暂停赎回", StringComparison.Ordinal) >= 0) fund.redeemPaused = false;
            DateTime gd, td;
            if (r.giant && !string.IsNullOrEmpty(r.giantDate) && DateTime.TryParseExact(r.giantDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out gd)
                && DateTime.TryParseExact(today, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out td) && (td.Date - gd.Date).TotalDays <= 30)
                fund.giantRedemptionDate = r.giantDate;
            fund.annUpdatedAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            fund.annDate = r.date ?? ""; fund.annTitle = r.title ?? ""; fund.annCode = r.artCode ?? "";
            List<string> parts = new List<string>();
            if (fund.purchasePaused) parts.Add("暂停申购");
            else if (fund.maxDailyBuy > 0) parts.Add("限购¥" + fund.maxDailyBuy.ToString("N0", CultureInfo.InvariantCulture) + (fund.annApproxLimit ? "（公告限额未解析，保守估算）" : ""));
            if (fund.redeemPaused) parts.Add("暂停赎回");
            if (!string.IsNullOrEmpty(fund.giantRedemptionDate)) parts.Add(r.giantDate + " 巨额赎回");
            if (parts.Count > 0) fund.annNote = string.Join(" · ", parts.ToArray());
            else if (r.scopeLimited) fund.annNote = "仅限特定渠道/日期（直销机构、非港股通日等）暂停；常规申赎不受影响";
            else fund.annNote = "最近销售类公告未涉及申赎限制";
            return true;
        }
    }
}
