using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace QuantPivot
{
    // 统一北京时间（UTC+8），不受 Windows 系统时区设置影响；返回的 DateTime 本地字段即北京时间。
    static class QpClock
    {
        static readonly TimeSpan BeijingOffset = TimeSpan.FromHours(8);
        public static DateTime Now
        {
            get { return DateTime.SpecifyKind(DateTimeOffset.UtcNow.ToOffset(BeijingOffset).DateTime, DateTimeKind.Unspecified); }
        }
        public static DateTime Today { get { return Now.Date; } }
        public static string DateStr() { return Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
        public static string TimeStr() { return Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture); }
    }

    // ======================= v3.0 native C# risk kernel =======================
    // Pure calculation helpers only: no UI, no clock reads by default, no network.

    class QpDataAudit
    {
        public string level = "PASS";          // PASS / WARN / FAIL
        public bool allowBuyExecutable = true;
        public bool allowSellExecutable = true;
        public bool stale = false;
        public List<string> reasons = new List<string>();
    }

    class PlanRiskContext
    {
        public bool hasSnapshot = true;
        public string snapshotDate = "";
        public string snapshotTradeDate = "";
        public int scTotal = 50;
        public int dataComplete = 5;
        public double scoreCoverage = 0; // 0–100，市场评分可用维度权重覆盖率
        public string dataMissing = "";
        public string sourceSummary = "";
        public string warnings = "";
        public bool tradingDayHint = true;
        public double drawdownPct = double.NaN;
        public double dailyPnlPct = double.NaN;
        public double weeklyPnlPct = double.NaN;
        public double monthlyPnlPct = double.NaN;
        public double highWater = double.NaN;
        public List<string> historyWarnings = new List<string>();
        public QpQualityReport quality;
    }

    static class QpTradeCalendar
    {
        // 沪深交易所 2025-2027 年休市安排（含周末调休休市；来源：上交所历年休市通知）
        static readonly string[] ClosedRanges = new string[]
        {
            "2025-01-01,2025-01-01", "2025-01-28,2025-02-04", "2025-04-04,2025-04-06", "2025-05-01,2025-05-05", "2025-05-31,2025-06-02", "2025-10-01,2025-10-08",
            "2026-01-01,2026-01-03", "2026-02-15,2026-02-23", "2026-04-04,2026-04-06", "2026-05-01,2026-05-05", "2026-06-19,2026-06-21", "2026-09-25,2026-09-27", "2026-10-01,2026-10-07",
            "2027-01-01,2027-01-03", "2027-02-05,2027-02-13", "2027-04-03,2027-04-05", "2027-05-01,2027-05-05", "2027-06-09,2027-06-09", "2027-09-15,2027-09-15", "2027-10-01,2027-10-07"
        };
        static readonly HashSet<string> Closed = BuildClosed();
        static HashSet<string> ExtraClosed = new HashSet<string>();
        public static void SetExtraClosed(IEnumerable<string> list)
        {
            HashSet<string> next = new HashSet<string>();
            if (list != null)
            {
                foreach (string raw in list)
                {
                    string x = (raw ?? "").Trim();
                    DateTime d;
                    if (DateTime.TryParseExact(x, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d))
                        next.Add(d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                }
            }
            ExtraClosed = next;
        }
        public static bool CalendarConfirmed(DateTime d)
        {
            return (d.Year >= 2025 && d.Year <= 2027) || QpDataCalendar.HasYear(d.Year);
        }
        public static string CalendarNote(DateTime d)
        {
            return CalendarConfirmed(d) ? "内置 2025–2027 休市表 + 自定义休市日" : (d.Year + " 年休市安排未公布：按工作日估算，可在 config 自定义休市日");
        }
        static HashSet<string> BuildClosed()
        {
            HashSet<string> set = new HashSet<string>();
            foreach (string r in ClosedRanges)
            {
                string[] p = r.Split(',');
                DateTime a, b;
                if (p.Length != 2) continue;
                if (!DateTime.TryParseExact(p[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out a)) continue;
                if (!DateTime.TryParseExact(p[1], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out b)) continue;
                for (DateTime d = a.Date; d <= b.Date; d = d.AddDays(1)) set.Add(d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            }
            return set;
        }

        public static bool IsWeekday(DateTime d)
        {
            return d.DayOfWeek != DayOfWeek.Saturday && d.DayOfWeek != DayOfWeek.Sunday;
        }

        public static bool IsHoliday(DateTime d)
        {
            string k = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return Closed.Contains(k) || ExtraClosed.Contains(k);
        }
        public static DateTime NextTradingDay(DateTime d)
        {
            DateTime cur = d.Date; int guard = 0;
            while (!(IsWeekday(cur) && !IsHoliday(cur)) && guard++ < 366) cur = cur.AddDays(1);
            return cur;
        }
        public static int CountTradingDays(DateTime from, DateTime to)
        {
            DateTime a = from.Date, b = to.Date;
            if (b <= a) return 0;
            int cnt = 0;
            for (DateTime d = a.AddDays(1); d <= b; d = d.AddDays(1))
                if (IsWeekday(d) && !IsHoliday(d)) cnt++;
            return cnt;
        }

        public static DateTime AddTradingDays(DateTime d, int n)
        {
            if (n == 0) return d.Date;
            int step = n > 0 ? 1 : -1;
            int left = Math.Abs(n);
            DateTime cur = d.Date;
            while (left > 0)
            {
                cur = cur.AddDays(step);
                if (IsWeekday(cur) && !IsHoliday(cur)) left--;
            }
            return cur;
        }

        public static int TradingDaysBetween(DateTime from, DateTime to)
        {
            DateTime a = from.Date, b = to.Date;
            if (b <= a) return 0;
            int cnt = 0;
            for (DateTime d = a.AddDays(1); d <= b; d = d.AddDays(1))
                if (IsWeekday(d) && !IsHoliday(d)) cnt++;
            return cnt;
        }

        public static bool IsTradingDay(DateTime d, PlanRiskContext ctx)
        {
            if (!IsWeekday(d) || IsHoliday(d)) return false;
            // 有同花顺交易日历缓存时优先按真实节假日判断；内置 2025-2027 休市表已覆盖当前年份。
            if (QpDataCalendar.HasYear(d.Year)) return QpDataCalendar.IsTradingDay(d);
            if (ctx != null && ctx.hasSnapshot && ctx.tradingDayHint == false) return false;
            return true;
        }

        public static string WindowStatus(DateTime now, PlanRiskContext ctx)
        {
            if (!IsTradingDay(now, ctx)) return "休市 · 仅供下一交易日预排";
            TimeSpan t = now.TimeOfDay;
            if (t < new TimeSpan(14, 30, 0)) return "14:30 前 · 预演（未到决策窗口）";
            if (t < new TimeSpan(15, 0, 0)) return "14:30–15:00 · 决策窗口（15:00 前可提交）";
            return "15:00 后 · 今日已截止，仅供下一交易日预排";
        }

        public static bool IsActionableWindow(DateTime now, PlanRiskContext ctx)
        {
            if (!IsTradingDay(now, ctx)) return false;
            TimeSpan t = now.TimeOfDay;
            return t >= new TimeSpan(14, 30, 0) && t < new TimeSpan(15, 0, 0);
        }
    }

    static class QpDataGate
    {
        static bool ContainsCore(string missing)
        {
            if (string.IsNullOrEmpty(missing)) return false;
            string[] keys = new string[] { "趋势", "量能", "赚钱", "情绪", "评分", "四线" };
            for (int i = 0; i < keys.Length; i++) if (missing.IndexOf(keys[i]) >= 0) return true;
            return false;
        }

        static bool HasQualityReason(QpDataAudit a)
        {
            if (a == null || a.reasons == null) return false;
            for (int i = 0; i < a.reasons.Count; i++)
                if (!string.IsNullOrEmpty(a.reasons[i]) && a.reasons[i].StartsWith("数据质量报告", StringComparison.Ordinal)) return true;
            return false;
        }

        public static QpDataAudit Evaluate(PlanRiskContext ctx, DateTime asOf, Dictionary<string, KlineSeries> series, PortfolioState st)
        {
            QpDataAudit a = new QpDataAudit();
            if (ctx == null)
            {
                // Pure engine call without market context (unit tests / legacy callers): keep explicit band.
                a.level = "PASS";
                return a;
            }
            if (!ctx.hasSnapshot)
            {
                a.level = "FAIL"; a.allowBuyExecutable = false; a.allowSellExecutable = false; a.stale = true;
                a.reasons.Add("无行情快照，按防守档处理并暂停可执行买单");
                return a;
            }
            string today = asOf.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (!string.IsNullOrEmpty(ctx.snapshotTradeDate))
            {
                if (string.CompareOrdinal(ctx.snapshotTradeDate, today) > 0)
                {
                    a.level = "FAIL"; a.allowBuyExecutable = false; a.allowSellExecutable = false; a.stale = true;
                    a.reasons.Add("行情快照日期晚于当前日期，PIT 防未来数据校验失败");
                }
                else if (ctx.snapshotTradeDate != today)
                {
                    a.stale = true;
                    if (asOf.TimeOfDay >= new TimeSpan(14, 30, 0))
                    {
                        a.level = "FAIL"; a.allowBuyExecutable = false; a.allowSellExecutable = false;
                        a.reasons.Add("行情快照日期 " + ctx.snapshotTradeDate + " 不是今日 " + today + "，14:30 后未刷新，按数据过期处理");
                    }
                    else
                    {
                        a.level = "WARN"; a.allowBuyExecutable = false;
                        a.reasons.Add("盘前旧快照（" + ctx.snapshotTradeDate + "），仅预演，14:30 后刷新再生成可执行单");
                    }
                }
            }
            if (ctx.scTotal < 0)
            {
                a.level = "FAIL"; a.allowBuyExecutable = false; a.allowSellExecutable = false;
                a.reasons.Add("市场总评分缺失（scTotal<0）");
            }
            if (ctx.dataComplete <= 2)
            {
                a.level = "FAIL"; a.allowBuyExecutable = false; a.allowSellExecutable = false;
                a.reasons.Add("核心数据完整度仅 " + ctx.dataComplete + "/5");
            }
            else if (!string.IsNullOrEmpty(ctx.dataMissing))
            {
                if (ContainsCore(ctx.dataMissing))
                {
                    a.level = "FAIL"; a.allowBuyExecutable = false; a.allowSellExecutable = false;
                    a.reasons.Add("核心数据缺失：" + ctx.dataMissing);
                }
                else if (a.level == "PASS")
                {
                    a.level = "WARN"; a.allowBuyExecutable = false;
                    a.reasons.Add("非核心数据缺失：" + ctx.dataMissing + "（仅允许卖出/风控单）");
                }
            }
            if (ctx.dataComplete < 5 && a.level == "PASS")
            {
                a.level = "WARN"; a.allowBuyExecutable = false;
                a.reasons.Add("数据完整度 " + ctx.dataComplete + "/5，买入仅可预演");
            }
            if (!string.IsNullOrEmpty(ctx.warnings) && ctx.quality == null)
            {
                string w = ctx.warnings;
                if (w.IndexOf("失败", StringComparison.Ordinal) >= 0 || w.IndexOf("降级", StringComparison.Ordinal) >= 0 || w.IndexOf("限流", StringComparison.Ordinal) >= 0)
                {
                    if (a.level == "PASS" || a.level == "WARN")
                    {
                        a.level = "WARN"; a.allowBuyExecutable = false;
                        a.reasons.Add("数据源降级/告警：" + w);
                    }
                }
            }
            if (st != null && st.ActiveFunds != null && series != null)
            {
                int covered = 0;
                foreach (PortfolioFund f in st.ActiveFunds)
                {
                    KlineSeries ks;
                    if (series.TryGetValue(f.code, out ks) && ks != null && ks.ok && ks.bars != null && ks.bars.Count >= 60) covered++;
                }
                if (st.ActiveFunds.Count > 0 && covered == 0 && a.level == "PASS")
                {
                    a.level = "WARN"; a.allowBuyExecutable = false;
                    a.reasons.Add("持仓代理K线历史不足60根或不完整，买入仅可预演");
                }
            }
            if (ctx.quality != null)
            {
                QpQualityReport q = ctx.quality;
                if (q.stale) a.stale = true;
                if (q.level == "FAIL")
                {
                    a.level = "FAIL"; a.allowBuyExecutable = false; a.allowSellExecutable = false;
                    if (!HasQualityReason(a)) a.reasons.Insert(0, "数据质量报告 FAIL：" + q.summary);
                }
                else if (q.level == "WARN")
                {
                    if (a.level == "PASS") a.level = "WARN";
                    a.allowBuyExecutable = false;
                    if (!HasQualityReason(a) && a.level != "FAIL") a.reasons.Insert(0, "数据质量报告 WARN：" + q.summary);
                }
                if (!q.allowSellExecutable)
                {
                    a.allowSellExecutable = false;
                    if (!HasQualityReason(a)) a.reasons.Add("数据质量报告要求卖单转人工复核");
                }
            }
            if (a.level == "FAIL") { a.allowBuyExecutable = false; a.allowSellExecutable = false; }
            if (a.level == "WARN") { a.allowBuyExecutable = false; }
            if (a.reasons.Count == 0) a.reasons.Add("数据审计通过");
            return a;
        }
    }

    class QpFeeCheck
    {
        public decimal totalHeld;
        public decimal eligible;
        public decimal requested;
        public double heldDays = double.NaN;
        public double feeRate;
        public decimal feeAmount;
        public bool locked;
        public bool snapshotHeld; // 全部持仓 lot 均来自期初快照（无真实买入日），按已满 7 天确认
        public string lockReason = "";
        public string feeNote = "";
        public int settlementDays = 2;
    }

    static class QpFeeGuard
    {
        public static string ShareClass(PortfolioFund f)
        {
            if (f == null) return "U";
            string sc = (f.shareClass ?? "").Trim().ToUpperInvariant();
            if (sc == "A" || sc == "C" || sc == "E" || sc == "I") return sc;
            string n = (f.name ?? "").Trim();
            if (n.EndsWith("A", StringComparison.OrdinalIgnoreCase) || n.IndexOf("A类", StringComparison.Ordinal) >= 0) return "A";
            if (n.EndsWith("C", StringComparison.OrdinalIgnoreCase) || n.IndexOf("C类", StringComparison.Ordinal) >= 0) return "C";
            if (n.EndsWith("E", StringComparison.OrdinalIgnoreCase) || n.IndexOf("E类", StringComparison.Ordinal) >= 0) return "E";
            if (n.EndsWith("I", StringComparison.OrdinalIgnoreCase) || n.IndexOf("I类", StringComparison.Ordinal) >= 0) return "I";
            return "U";
        }

        public static bool IsQdii(PortfolioFund f)
        {
            if (f == null) return false;
            if (f.qdii || string.Equals((f.fundType ?? "").Trim(), "qdii", StringComparison.OrdinalIgnoreCase)) return true;
            string ft = (f.fundType ?? "").Trim();
            if (ft.Length > 0 && !string.Equals(ft, "other", StringComparison.OrdinalIgnoreCase)) return false;
            // 兼容旧数据：未填写基金类型时才按名称提示；用户可在编辑基金里显式指定。
            string all = (f.name ?? "") + " " + (f.indexName ?? "") + " " + (f.etfName ?? "");
            return all.IndexOf("QDII", StringComparison.OrdinalIgnoreCase) >= 0
                || all.IndexOf("纳斯达克", StringComparison.Ordinal) >= 0 || all.IndexOf("纳指", StringComparison.Ordinal) >= 0
                || all.IndexOf("标普", StringComparison.Ordinal) >= 0 || all.IndexOf("道琼斯", StringComparison.Ordinal) >= 0
                || all.IndexOf("日经", StringComparison.Ordinal) >= 0 || all.IndexOf("德国", StringComparison.Ordinal) >= 0
                || all.IndexOf("法国", StringComparison.Ordinal) >= 0 || all.IndexOf("欧洲", StringComparison.Ordinal) >= 0
                || all.IndexOf("全球", StringComparison.Ordinal) >= 0 || all.IndexOf("海外", StringComparison.Ordinal) >= 0
                || all.IndexOf("美国", StringComparison.Ordinal) >= 0;
        }

        public static int ConfirmDays(PortfolioFund f)
        {
            if (f != null && f.confirmDays > 0) return f.confirmDays;
            return IsQdii(f) ? 2 : 1;
        }

        public static DateTime EstimateConfirmDate(PortfolioFund f, DateTime applyDate)
        {
            DateTime d = applyDate;
            if (d.TimeOfDay >= new TimeSpan(15, 0, 0)) d = d.Date.AddDays(1);
            return QpTradeCalendar.AddTradingDays(QpTradeCalendar.NextTradingDay(d), ConfirmDays(f));
        }
        public static int RedemptionArrivalDays(PortfolioFund f)
        {
            return IsQdii(f) ? 10 : 7;
        }
        public static DateTime EstimateRedeemArrival(PortfolioFund f, DateTime applyDate)
        {
            DateTime d = applyDate;
            if (d.TimeOfDay >= new TimeSpan(15, 0, 0)) d = d.Date.AddDays(1);
            DateTime baseDay = QpTradeCalendar.NextTradingDay(d);
            return QpTradeCalendar.AddTradingDays(baseDay, RedemptionArrivalDays(f));
        }
        public static string SettlementDatesText(PortfolioFund f, DateTime now)
        {
            return (IsQdii(f) ? "QDII" : "普通基金") + "：预计 " + EstimateConfirmDate(f, now).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " 确认（T+" + ConfirmDays(f) + "），赎回到账最迟 " + EstimateRedeemArrival(f, now).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "（T+" + RedemptionArrivalDays(f) + "，以销售机构为准）";
        }

        public static bool FeeConfigured(PortfolioFund f)
        {
            if (f == null) return false;
            return f.buyFeeRate >= 0 || f.redeemLt7 >= 0 || f.redeemLt30 >= 0 || f.redeemLt180 >= 0 || f.redeemGe180 >= 0;
        }

        // 按基金类型与份额类别补全默认费率；仅补五档全未配置的基金，不覆盖手工值。
        public static void DefaultFeeSchedule(PortfolioFund f, out double buy, out double r7, out double r30, out double r180, out double rge, out string note)
        {
            string ft = (f == null || string.IsNullOrEmpty(f.fundType)) ? "other" : f.fundType.Trim().ToLowerInvariant();
            string sc = (f == null || string.IsNullOrEmpty(f.shareClass)) ? "" : f.shareClass.Trim().ToUpperInvariant();
            if (f != null && f.exchangeTraded) { buy = 0; r7 = 0; r30 = 0; r180 = 0; rge = 0; note = "场内交易不适用场外申赎费"; return; }
            if (ft == "money") { buy = 0; r7 = 0; r30 = 0; r180 = 0; rge = 0; note = "货币基金通常无申赎费"; return; }
            if (sc == "C" || sc == "E" || sc == "I")
            {
                buy = 0;
                if (ft == "bond") { r7 = 0.015; r30 = 0; r180 = 0; rge = 0; note = "债券/C类默认：7天内1.5%，满7天0"; }
                else { r7 = 0.015; r30 = 0; r180 = 0; rge = 0; note = (IsQdii(f) ? "QDII/C类" : "权益/C类") + "默认：无申购费，7天内1.5%，满7天0"; }
                return;
            }
            if (ft == "bond") { buy = 0.0008; r7 = 0.015; r30 = 0.001; r180 = 0.0005; rge = 0; note = "债券/A类默认：申购0.08%，赎回7天1.5%/30天0.1%/180天0.05%"; return; }
            if (IsQdii(f) || ft == "qdii") { buy = 0.0015; r7 = 0.015; r30 = 0.005; r180 = 0.0025; rge = 0; note = "QDII/A类默认：申购0.15%，赎回7天1.5%/30天0.5%/180天0.25%"; return; }
            if (ft == "other" && sc.Length == 0 && !IsQdii(f)) { buy = 0.0015; r7 = 0.015; r30 = 0.01; r180 = 0.005; rge = 0; note = "未指定类型默认：申购0.15%，赎回7天1.5%/30天1%/180天0.5%"; return; }
            buy = 0.0015; r7 = 0.015; r30 = 0.0075; r180 = 0.005; rge = 0; note = "权益/指数/A类默认：申购0.15%，赎回7天1.5%/30天0.75%/180天0.5%";
        }
        public static bool AutoFillFundFees(PortfolioFund f)
        {
            if (f == null || FeeConfigured(f)) return false;
            double b, r7, r30, r180, rge; string note;
            DefaultFeeSchedule(f, out b, out r7, out r30, out r180, out rge, out note);
            f.buyFeeRate = b; f.redeemLt7 = r7; f.redeemLt30 = r30; f.redeemLt180 = r180; f.redeemGe180 = rge;
            f.feeAuto = true; f.feeSourceNote = note;
            return true;
        }
        public static int MissingFeeCount(PortfolioData data)
        {
            int n = 0;
            if (data != null && data.funds != null) foreach (PortfolioFund f in data.funds) if (f != null && !FeeConfigured(f)) n++;
            return n;
        }

        public static double BuyFeeRate(PortfolioFund f)
        {
            if (f != null && f.buyFeeRate >= 0) return f.buyFeeRate;
            if (f != null && f.exchangeTraded) return 0;
            string cls = ShareClass(f);
            if (cls == "C") return 0;               // C 类通常无申购费，收销售服务费（净值内扣）
            if (cls == "A") return 0.0015;          // 未配置时的保守估算，界面会标注“未配置”
            return 0.0015;
        }

        // 外扣法：净申购金额 = 申购金额 / (1 + 费率)，申购费用 = 申购金额 - 净申购金额
        public static double BuyFeeAmount(PortfolioFund f, double amount)
        {
            if (amount <= 0) return 0;
            double r = BuyFeeRate(f);
            if (r <= 0) return 0;
            return amount - amount / (1.0 + r);
        }

        public static double RedemptionFeeRateForAge(PortfolioFund f, double ageDays)
        {
            if (f != null)
            {
                if (ageDays < 7 && f.redeemLt7 >= 0) return f.redeemLt7;
                if (ageDays >= 7 && ageDays < 30 && f.redeemLt30 >= 0) return f.redeemLt30;
                if (ageDays >= 30 && ageDays < 180 && f.redeemLt180 >= 0) return f.redeemLt180;
                if (ageDays >= 180 && f.redeemGe180 >= 0) return f.redeemGe180;
                bool any = f.redeemLt7 >= 0 || f.redeemLt30 >= 0 || f.redeemLt180 >= 0 || f.redeemGe180 >= 0;
                if (any) return 0; // 已配置基金费率时，未填档位视为 0，不再套用通用档位
            }
            if (ageDays < 7) return 0.015;
            if (ageDays < 30) return 0.01;
            if (ageDays < 180) return 0.005;
            return 0.0;
        }

        public static double RedemptionFeeRateForAge(double ageDays)
        {
            if (ageDays < 7) return 0.015;
            if (ageDays < 30) return 0.01;
            if (ageDays < 180) return 0.005;
            return 0.0;
        }

        public static int SettlementDays(PortfolioFund f)
        {
            return IsQdii(f) ? 10 : 7; // 合同最迟支付口径：普通 T+7 工作日内、QDII 常见 T+10 内
        }

        class Lot { public DateTime date; public DateTime confirmDate; public decimal amount; public bool snapshot; }

        static bool IsSnapshotOpening(OpeningPosition o)
        {
            if (o == null) return false;
            if (o.snapshot) return true;
            return !string.IsNullOrEmpty(o.note) && o.note.IndexOf("期初快照", StringComparison.Ordinal) >= 0;
        }

        static DateTime ParseDate(string s, DateTime fallback)
        {
            DateTime d;
            if (!string.IsNullOrEmpty(s) && DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return d.Date;
            return fallback.Date;
        }

        // 期初快照没有真实买入日，不能当买入日算成持有 1 天；按已满 max(7, guardDays) 天保守处理。
        static double LotAge(Lot l, DateTime sellConfirmDate, int guardDays)
        {
            if (l.snapshot) return (double)Math.Max(7, guardDays);
            double age = (sellConfirmDate.Date - l.confirmDate.Date).TotalDays;
            return age < 0 ? 0 : age;
        }

        static void ConsumeFefo(List<Lot> lots, decimal amount)
        {
            decimal remain = amount;
            for (int i = 0; i < lots.Count && remain > 0; i++)
            {
                decimal take = Math.Min(lots[i].amount, remain);
                lots[i].amount -= take; remain -= take;
            }
        }

        public static QpFeeCheck Evaluate(PortfolioData data, PortfolioState st, PortfolioFund f, decimal requested, DateTime asOf, int guardDays, bool qdii)
        {
            QpFeeCheck c = new QpFeeCheck();
            c.requested = requested;
            c.settlementDays = SettlementDays(f);
            if (data == null || st == null || f == null) return c;
            FundPosition pos = PortfolioStore.GetPosition(st, f.code);
            decimal current = pos == null ? 0m : decimal.Round((decimal)pos.amount, 2, MidpointRounding.AwayFromZero);
            c.totalHeld = current;
            if (current <= 0) return c;
            List<Lot> lots = new List<Lot>();
            DateTime openDate = asOf.Date;
            try { if (!string.IsNullOrEmpty(data.openingDate)) openDate = DateTime.ParseExact(data.openingDate, "yyyy-MM-dd", CultureInfo.InvariantCulture); } catch { }
            if (data.openings != null)
            {
                foreach (OpeningPosition o in data.openings)
                {
                    if (o == null || o.code != f.code) continue;
                    DateTime d = ParseDate(o.date, openDate);
                    decimal a = decimal.Round((decimal)o.amount, 2, MidpointRounding.AwayFromZero);
                    if (a > 0) lots.Add(new Lot { date = d, confirmDate = d, amount = a, snapshot = IsSnapshotOpening(o) });
                }
            }
            List<TradeRecord> trades = new List<TradeRecord>();
            if (data.trades != null)
                foreach (TradeRecord t in data.trades)
                {
                    if (t == null || t.code != f.code) continue;
                    string stt = string.IsNullOrEmpty(t.status) ? "confirmed" : t.status.Trim().ToLowerInvariant();
                    if (stt != "confirmed") continue; // 仅已确认流水参与持有期批次
                    DateTime td = ParseDate(t.date, asOf.Date);
                    if (td.Date > asOf.Date) continue; // PIT: ignore future trades
                    trades.Add(t);
                }
            trades.Sort(delegate(TradeRecord a, TradeRecord b)
            {
                int cmp = string.CompareOrdinal(a.date ?? "", b.date ?? "");
                if (cmp != 0) return cmp;
                return a.createdAt.CompareTo(b.createdAt);
            });
            foreach (TradeRecord t in trades)
            {
                DateTime d = ParseDate(t.date, asOf.Date);
                decimal a = decimal.Round((decimal)t.amount, 2, MidpointRounding.AwayFromZero);
                string type = (t.type ?? "").ToLowerInvariant();
                if (type == "buy")
                {
                    if (a > 0)
                    {
                        DateTime cd = string.IsNullOrEmpty(t.confirmDate) ? EstimateConfirmDate(f, d) : ParseDate(t.confirmDate, EstimateConfirmDate(f, d));
                        lots.Add(new Lot { date = d, confirmDate = cd, amount = a });
                    }
                }
                else if (type == "dividend")
                {
                    if (a > 0)
                    {
                        // 2027-01-01 起红利再投份额持有期起始日与原份额相同；多笔原份额按金额比例分摊。
                        decimal total = 0m;
                        foreach (Lot l in lots) if (l.amount > 0) total += l.amount;
                        if (total <= 0m) lots.Add(new Lot { date = d, confirmDate = EstimateConfirmDate(f, d), amount = a });
                        else
                        {
                            List<Lot> adds = new List<Lot>();
                            foreach (Lot l in lots)
                            {
                                if (l.amount <= 0) continue;
                                decimal part = a * l.amount / total;
                                if (part > 0) adds.Add(new Lot { date = l.date, confirmDate = l.confirmDate, amount = part, snapshot = l.snapshot });
                            }
                            decimal allocated = 0m; foreach (Lot x in adds) allocated += x.amount;
                            if (a > allocated) adds.Add(new Lot { date = d, confirmDate = EstimateConfirmDate(f, d), amount = a - allocated });
                            lots.AddRange(adds);
                        }
                    }
                    else if (a < 0) ConsumeFefo(lots, -a);
                }
                else if (type == "cashdividend")
                {
                    if (a > 0) ConsumeFefo(lots, a);
                }
                else if (type == "sell")
                {
                    ConsumeFefo(lots, a);
                }
            }
            decimal sum = 0m;
            foreach (Lot l in lots) sum += l.amount;
            if (Math.Abs(sum - current) > 0.01m)
            {
                decimal diff = current - sum;
                if (lots.Count == 0) lots.Add(new Lot { date = openDate, confirmDate = openDate, amount = current, snapshot = true });
                else { lots[0].amount += diff; if (lots[0].amount < 0) lots[0].amount = 0; }
            }
            lots.Sort(delegate(Lot a, Lot b) { return a.confirmDate.CompareTo(b.confirmDate); });
            bool hasLot = false, allSnapshot = true;
            foreach (Lot l in lots) { if (l.amount <= 0) continue; hasLot = true; if (!l.snapshot) allSnapshot = false; }
            c.snapshotHeld = hasLot && allSnapshot;

            DateTime sellConfirm = EstimateConfirmDate(f, asOf.Date);
            decimal eligible = 0m; double ageSum = 0; decimal ageW = 0m;
            foreach (Lot l in lots)
            {
                if (l.amount <= 0) continue;
                double age = LotAge(l, sellConfirm, guardDays);
                ageSum += age * (double)l.amount; ageW += l.amount;
                if (guardDays <= 0 || age >= guardDays) eligible += l.amount;
            }
            if (ageW > 0) c.heldDays = ageSum / (double)ageW;
            if (eligible > current) eligible = current;
            c.eligible = eligible;

            decimal toCheck = requested > eligible ? eligible : requested;
            decimal remainCheck = toCheck;
            decimal feeBase = 0m; double feeSum = 0;
            for (int i = 0; i < lots.Count && remainCheck > 0; i++)
            {
                Lot l = lots[i];
                if (l.amount <= 0) continue;
                double age = LotAge(l, sellConfirm, guardDays);
                if (guardDays > 0 && age < guardDays) continue;
                decimal take = Math.Min(l.amount, remainCheck);
                double rate = RedemptionFeeRateForAge(f, age);
                feeSum += rate * (double)take;
                feeBase += take;
                remainCheck -= take;
            }
            c.feeRate = feeBase > 0 ? feeSum / (double)feeBase : RedemptionFeeRateForAge(f, Math.Max(0, double.IsNaN(c.heldDays) ? 0 : c.heldDays));
            c.feeAmount = decimal.Round((toCheck > 0 ? toCheck : requested) * (decimal)c.feeRate, 2, MidpointRounding.AwayFromZero);
            if (guardDays > 0 && eligible < Math.Min(requested, current))
            {
                c.locked = true;
                string cls = ShareClass(f);
                string clsLabel = cls == "A" ? "A类" : (cls == "C" ? "C类" : (cls == "E" ? "E类" : (cls == "I" ? "I类" : "未识别份额")));
                c.lockReason = "持有约 " + (double.IsNaN(c.heldDays) ? 0 : Math.Round(c.heldDays)).ToString("F0", CultureInfo.InvariantCulture) + " 天 < " + guardDays + " 天（" + clsLabel + "适用；持有期按申赎确认日计算），预计赎回费 " + (c.feeRate * 100).ToString("F2", CultureInfo.InvariantCulture) + "%（约 ¥" + c.feeAmount.ToString("N2", CultureInfo.InvariantCulture) + "）";
            }
            string settle = qdii || IsQdii(f) ? "QDII：T+2 确认，到账常见 T+10 内（以销售机构为准）" : "普通基金：T+1 确认，到账最迟 T+7 个工作日（股混常见 T+4–T+5，以销售机构为准）";
            string cls2 = ShareClass(f);
            string clsLabel2 = cls2 == "A" ? "A类" : (cls2 == "C" ? "C类" : (cls2 == "E" ? "E类" : (cls2 == "I" ? "I类" : "未识别份额")));
            string feeRatePct = (c.feeRate * 100.0).ToString("F2", CultureInfo.InvariantCulture) + "%";
            string source = (f != null && f.feeAuto) ? "按基金类型默认费率补全（以合同为准）" : (FeeConfigured(f) ? "按基金档案费率" : "费率未配置，按默认档位估算（可在编辑基金中维护）");
            if (c.snapshotHeld)
                c.feeNote = "期初快照持仓按已满 " + Math.Max(7, guardDays) + " 天处理（未录入实际买入日，费率 " + feeRatePct + "，约 ¥" + c.feeAmount.ToString("N2", CultureInfo.InvariantCulture) + "；" + source + "）；" + clsLabel2 + "；" + settle;
            else if (c.feeRate > 0)
            {
                string guardTxt = guardDays <= 0 ? "（未开启持有期冻结，仅提示费用，不拦卖单）" : "";
                c.feeNote = "持有约 " + (double.IsNaN(c.heldDays) ? 0 : Math.Round(c.heldDays)).ToString("F0", CultureInfo.InvariantCulture) + " 天，预估赎回费 " + feeRatePct + "（约 ¥" + c.feeAmount.ToString("N2", CultureInfo.InvariantCulture) + "）" + guardTxt + "；" + clsLabel2 + "；" + source + "；" + settle;
            }
            else
                c.feeNote = "持有满 " + Math.Max(0, guardDays) + " 天，预估赎回费 ¥0.00；" + clsLabel2 + "；" + source + "；" + settle;
            return c;
        }
    }

    class QpStopDecision
    {
        public string action = "hold";       // hold / sell / review
        public string kind = "";             // stop / takeProfit / trailing / timeStop / logic / atrStop
        public double sellRatio;
        public int tier;                     // 分批止盈：1=+1R 已卖1/3；2=+2R 再卖剩余1/2；3=跳档一次卖2/3（记两档）
        public string reason = "";
        public string strategyType = "trend";
        public double stopDistPct = 10.0;
        public string invalidationRule = "";
        public string profitTargetRule = "";
        public double confidence = 0.5;
    }

    static class QpStopMatrix
    {
        static double MaAt(List<Bar> bars, int period, int offsetFromEnd)
        {
            if (bars == null) return double.NaN;
            int idx = bars.Count - 1 - offsetFromEnd;
            if (idx < period - 1) return double.NaN;
            double sum = 0;
            for (int i = idx - period + 1; i <= idx; i++) sum += bars[i].close;
            return sum / period;
        }

        static double LowOfLast(List<Bar> bars, int n)
        {
            if (bars == null || bars.Count == 0) return double.NaN;
            double lo = double.MaxValue;
            int start = Math.Max(0, bars.Count - n);
            for (int i = start; i < bars.Count; i++) if (bars[i].low < lo) lo = bars[i].low;
            return lo;
        }

        static double Ret(List<Bar> bars, int n)
        {
            if (bars == null || bars.Count <= n) return double.NaN;
            double a = bars[bars.Count - 1 - n].close, b = bars[bars.Count - 1].close;
            return a > 0 ? (b / a - 1.0) * 100.0 : double.NaN;
        }

        public static string NormalizeRole(string s)
        {
            string v = (s ?? "").Trim().ToLowerInvariant();
            if (v == "reversal" || v == "core" || v == "value" || v == "trend") return v;
            return "trend";
        }

        public static string RoleLabel(string role)
        {
            role = NormalizeRole(role);
            if (role == "reversal") return "反转";
            if (role == "core") return "核心";
            if (role == "value") return "价值";
            return "趋势";
        }

        public static string InvalidationRule(string role)
        {
            role = NormalizeRole(role);
            if (role == "reversal") return "ATR 3×宽止损；跌破前60日低点或20日动量转负退出";
            if (role == "core") return "指数规则/跟踪误差/规模/汇率等逻辑失效才处理；不做价格硬止损";
            if (role == "value") return "风格漂移、连续两季明显跑输基准、经理变更、规模异常等逻辑失效才处理；不做窄幅价格止损";
            return "收盘跌破MA20且MACD走弱，或自成本回撤10%，或突破后跌回突破点下方8%（取先触发者）";
        }

        public static string ProfitRule(string role)
        {
            role = NormalizeRole(role);
            if (role == "reversal") return "反弹回到MA20上方后按趋势规则管理；+1R卖1/3";
            if (role == "core") return "按目标权重与档位再平衡；不做短期止盈";
            if (role == "value") return "达到目标估值/目标收益或再平衡卖出";
            return "+1R卖当前仓1/3并记档（止损上移成本）；+2R再卖剩余仓1/2（累计约原仓2/3）；剩余跟MA10或高点回撤8%移动止盈";
        }

        public static double ReversalStopPrice(double currentPrice, double gainPct, double stopDistPct)
        {
            // 反转仓 ATR 3× 宽止损 = 持仓成本 × (1 − stopDist%)，跌破才止损（亏损超过 stopDist 即触发）。
            // 成本100、现价110、浮盈10%、stopDist=10% => 成本100 × 0.9 = 90（原公式 110×1.1×0.9=108.9 错误）。
            double cost = gainPct <= -99.9 ? currentPrice * 100.0 : currentPrice / (1.0 + gainPct / 100.0);
            return cost * (1.0 - stopDistPct / 100.0);
        }

        public static QpStopDecision Evaluate(string role, List<Bar> bars, double gainPct, double holdingTradingDays, PlanConfig cfg, int tpDoneMask = 0)
        {
            role = NormalizeRole(role);
            QpStopDecision d = new QpStopDecision();
            d.strategyType = role;
            d.invalidationRule = InvalidationRule(role);
            d.profitTargetRule = ProfitRule(role);
            if (cfg == null) cfg = new PlanConfig();
            if (bars == null || bars.Count < 20)
            {
                d.action = "review";
                d.reason = "代理K线不足20根，无法执行类型化止损，转人工复核";
                return d;
            }
            TechSnapshot t = Quant.Analyze(bars, null);
            if (!t.ok)
            {
                d.action = "review";
                d.reason = "技术指标计算失败：" + t.error;
                return d;
            }
            d.confidence = Math.Max(0.0, Math.Min(1.0, t.score / 100.0));
            double c = t.close;
            double ma10Prev = MaAt(bars, 10, 1), ma20Prev = MaAt(bars, 20, 5), ma60Prev = MaAt(bars, 60, 5);
            bool qdii = false;
            if (role == "trend")
            {
                d.stopDistPct = 10.0;
                bool trendBreak = !double.IsNaN(t.ma20) && c < t.ma20 && (t.macdHist < 0 || t.macdDif < t.macdDea);
                if (trendBreak)
                {
                    d.action = "sell"; d.kind = "stop"; d.sellRatio = 1.0;
                    d.reason = "趋势硬止损：收盘跌破MA20且MACD走弱（收盘 " + c.ToString("F2", CultureInfo.InvariantCulture) + " / MA20 " + t.ma20.ToString("F2", CultureInfo.InvariantCulture) + "）";
                    return d;
                }
                if (gainPct <= -10.0)
                {
                    d.action = "sell"; d.kind = "stop"; d.sellRatio = 1.0;
                    d.reason = "趋势硬止损：自成本回撤 " + gainPct.ToString("F1", CultureInfo.InvariantCulture) + "%（阈值 -10%）";
                    return d;
                }
                if (cfg.takeProfitEnabled && gainPct > 0)
                {
                    if (!double.IsNaN(t.drawFromHigh20) && t.drawFromHigh20 <= -8.0 && gainPct < 10.0)
                    {
                        d.action = "sell"; d.kind = "stop"; d.sellRatio = 1.0;
                        d.reason = "突破失败：较20日高点回撤 " + Math.Abs(t.drawFromHigh20).ToString("F1", CultureInfo.InvariantCulture) + "%（≥8%）";
                        return d;
                    }
                    bool tp1Done = (tpDoneMask & 1) != 0;
                    bool tp2Done = (tpDoneMask & 2) != 0;
                    if (gainPct >= 20.0 && !tp2Done)
                    {
                        d.action = "sell"; d.kind = "takeProfit";
                        if (!tp1Done)
                        {
                            d.sellRatio = 2.0 / 3.0; d.tier = 3;
                            d.reason = "跳档 +2R 分批止盈：浮盈 " + gainPct.ToString("F1", CultureInfo.InvariantCulture) + "%，尚未执行 +1R，本次卖当前仓位 2/3 后两档均记已执行";
                        }
                        else
                        {
                            d.sellRatio = 0.5; d.tier = 2;
                            d.reason = "+2R 分批止盈：浮盈 " + gainPct.ToString("F1", CultureInfo.InvariantCulture) + "%，+1R 已执行，本次再卖剩余仓位 1/2（累计约原仓 2/3）";
                        }
                        return d;
                    }
                    if (gainPct >= 10.0 && !tp1Done)
                    {
                        d.action = "sell"; d.kind = "takeProfit"; d.sellRatio = 1.0 / 3.0; d.tier = 1;
                        d.reason = "+1R 分批止盈：浮盈 " + gainPct.ToString("F1", CultureInfo.InvariantCulture) + "%，卖当前仓位 1/3 并把止损上移成本（已记档，次日不重复触发）";
                        return d;
                    }
                    if (!double.IsNaN(t.ma10) && (c < t.ma10 || (!double.IsNaN(t.drawFromHigh20) && t.drawFromHigh20 <= -8.0)))
                    {
                        d.action = "sell"; d.kind = "trailing"; d.sellRatio = 1.0;
                        d.reason = "移动止盈：跌破MA10或自20日高点回撤≥8%";
                        return d;
                    }
                }
                if (holdingTradingDays >= 20 && gainPct < 3.0)
                {
                    d.action = "sell"; d.kind = "timeStop"; d.sellRatio = 1.0;
                    d.reason = "时间止损：持有约 " + Math.Round(holdingTradingDays).ToString("F0", CultureInfo.InvariantCulture) + " 个交易日未达 +3%";
                    return d;
                }
            }
            else if (role == "reversal")
            {
                double atrPct = double.IsNaN(t.atrPct) ? 3.0 : t.atrPct;
                d.stopDistPct = Math.Max(6.0, 3.0 * atrPct);
                double stopPrice = ReversalStopPrice(c, gainPct, d.stopDistPct);
                double low60 = LowOfLast(bars, 60);
                double mom20 = Ret(bars, 20);
                if (c < stopPrice)
                {
                    d.action = "sell"; d.kind = "atrStop"; d.sellRatio = 1.0;
                    d.reason = "反转仓 ATR 3×宽止损（约 " + d.stopDistPct.ToString("F1", CultureInfo.InvariantCulture) + "%）";
                    return d;
                }
                if ((!double.IsNaN(low60) && c <= low60 * 1.005) || (!double.IsNaN(mom20) && mom20 < 0))
                {
                    d.action = "sell"; d.kind = "stop"; d.sellRatio = 1.0;
                    d.reason = "反转逻辑失效：跌破前60日低点或20日动量转负";
                    return d;
                }
                if (holdingTradingDays >= 15 && gainPct < 3.0)
                {
                    d.action = "sell"; d.kind = "timeStop"; d.sellRatio = 1.0;
                    d.reason = "反转仓时间止损：持有约 " + Math.Round(holdingTradingDays).ToString("F0", CultureInfo.InvariantCulture) + " 个交易日未达 +3%";
                    return d;
                }
                bool revTpDone = (tpDoneMask & 1) != 0;
                if (cfg.takeProfitEnabled && gainPct >= 10.0 && !revTpDone)
                {
                    d.action = "sell"; d.kind = "takeProfit"; d.sellRatio = 1.0 / 3.0; d.tier = 1;
                    d.reason = "反转仓 +1R 分批止盈：浮盈 " + gainPct.ToString("F1", CultureInfo.InvariantCulture) + "%，卖当前仓位 1/3（已记档，不重复触发）";
                    return d;
                }
            }
            else if (role == "core")
            {
                d.stopDistPct = 10.0;
                if (gainPct <= -20.0)
                {
                    d.action = "review";
                    d.reason = "核心仓自成本回撤 " + gainPct.ToString("F1", CultureInfo.InvariantCulture) + "%（≥20%），仅提示人工复核，不自动割肉";
                    return d;
                }
            }
            else // value
            {
                d.stopDistPct = 12.0;
                if (gainPct <= -15.0)
                {
                    d.action = "review";
                    d.reason = "价值/主动仓自成本回撤 " + gainPct.ToString("F1", CultureInfo.InvariantCulture) + "%（≥15%），仅提示人工复核，不做窄幅价格止损";
                    return d;
                }
                if (holdingTradingDays >= 120 && gainPct < 3.0)
                {
                    d.action = "review";
                    d.reason = "价值/主动仓持有约6个月未兑现逻辑，检查风格漂移/经理变更/规模/连续跑输基准";
                    return d;
                }
            }
            d.action = "hold";
            d.reason = "未触发" + RoleLabel(role) + "仓止损/止盈纪律";
            return d;
        }
    }

    class QpBuyEvaluation
    {
        public bool pass;
        public string gate = "PASS";
        public string message = "";
        public double amount;
        public double riskAmount;
        public double riskPct;
        public double rr;
    }

    class QpBuyContext
    {
        public string code = "", name = "", group = "", role = "trend";
        public double cur, curProfit, groupExposure, totalAssets, cashLeft, equityGapLeft, targetEquity;
        public double riskUsed, targetAmount;
        public bool hasSellConflict;
        public int daysSinceLastSell = -1;
        public int tradingDaysSinceLastSell = -1;
        public bool lastSellWasStop;
        public double top2Exposure;
        public double existingRisk;
        public double perDollarRiskOverride = double.NaN;
        public bool defense;
        public bool auditAllowBuy;
        public string auditReason = "";
        public bool entryOk;
        public string entryReason = "";
        public double stopDistPct = 10.0;
        public double rr = double.NaN;
        public bool rrRequired = true;
        public double confidence = 0.5;
        public double buyFeeRate = 0.0015;
        public double redemptionFeeRate = 0.015;
        public double gapBuffer = 0.015;
        public double minTrade = 100;
        public double buyBudget, buyBudgetLeft;
        public string budgetBlockReason = "";
        public bool budgetReduced;
        public PlanConfig cfg;
    }

    static class QpCircuitBreaker
    {
        public const int CooldownTradingDays = 5;
        static string FilePath { get { return Path.Combine(Store.DataRoot, "circuit_breaker.json"); } }

        public static string UntilText()
        {
            try
            {
                if (!File.Exists(FilePath)) return "";
                string txt = File.ReadAllText(FilePath, Encoding.UTF8);
                int p = txt.IndexOf("until=");
                if (p < 0) return "";
                string u = txt.Substring(p + 6).Split('\n')[0].Trim();
                return u;
            }
            catch { return ""; }
        }

        public static bool IsActive(DateTime asOf)
        {
            DateTime until;
            if (!DateTime.TryParseExact(UntilText(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out until)) return false;
            return asOf.Date <= until.Date;
        }

        public static string ActiveText(DateTime asOf)
        {
            if (!IsActive(asOf)) return "";
            return "组合回撤 ≥15% 熔断冷静期中：禁止新增买入，冷静至 " + UntilText() + "（触发后 5 个交易日）";
        }

        public static void TripIfNeeded(double drawdownPct, DateTime asOf)
        {
            if (drawdownPct < 15.0 || IsActive(asOf)) return;
            try
            {
                DateTime d = QpTradeCalendar.AddTradingDays(asOf.Date, CooldownTradingDays);
                Directory.CreateDirectory(Store.DataRoot);
                File.WriteAllText(FilePath, "trigger=" + asOf.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "\nuntil=" + d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "\nreason=drawdown>=15%\n", Encoding.UTF8);
            }
            catch { }
        }
    }

    class QpBatchInfo
    {
        public int days = 1, day = 1, remainDays = 1;
        public string startDate = "";
        public string mode = "auto";
        public double pct = 100.0;
        public double gapRatioPct = 0;
        public double totalGap = 0;
        public double totalAssets = 0;
        public bool changed = false;
    }

    static class QpBatchPlan
    {
        public static int ClampDays(int d) { return Math.Max(1, Math.Min(10, d)); }

        public static int FixedDaysFromPct(double pct)
        {
            if (pct <= 0 || pct > 100) pct = PlanConfig.DefaultDailyBuyPct;
            return ClampDays((int)Math.Round(100.0 / pct, MidpointRounding.AwayFromZero));
        }

        // 自动分批：组合总买入缺口≤总资产3%当日一次；3%–10%分2交易日；>10%分3交易日
        public static int ChooseAutoDays(double gap, double totalAssets)
        {
            if (totalAssets <= 0.005 || gap <= 0.01) return 1;
            double pct = gap / totalAssets * 100.0;
            if (pct <= 3.0) return 1;
            if (pct <= 10.0) return 2;
            return 3;
        }

        static int ModeDays(PlanConfig cfg, double totalAssets, double gap)
        {
            string mode = (cfg == null || string.IsNullOrEmpty(cfg.batchMode)) ? "auto" : cfg.batchMode.Trim().ToLowerInvariant();
            if (mode == "once") return 1;
            if (mode == "fixed")
                return ClampDays(cfg.batchFixedDays > 0 ? cfg.batchFixedDays : FixedDaysFromPct(cfg.dailyBuyPct));
            if (totalAssets <= 0.005) return 3; // 兼容旧调用：未提供资产规模时按默认3日
            return ChooseAutoDays(gap, totalAssets);
        }

        public static QpBatchInfo Resolve(PlanConfig cfg, DateTime now)
        {
            return Resolve(cfg, now, 0, 1);
        }

        public static QpBatchInfo Resolve(PlanConfig cfg, DateTime now, double totalAssets, double gap)
        {
            if (cfg == null) cfg = new PlanConfig();
            QpBatchInfo bi = new QpBatchInfo();
            bi.mode = string.IsNullOrEmpty(cfg.batchMode) ? "auto" : cfg.batchMode.Trim().ToLowerInvariant();
            if (bi.mode != "once" && bi.mode != "fixed") bi.mode = "auto";
            bi.totalAssets = Math.Max(0, totalAssets);
            bi.totalGap = Math.Max(0, gap);
            bi.gapRatioPct = totalAssets > 0.005 ? Math.Max(0, gap) / totalAssets * 100.0 : 0;
            DateTime today = now.Date;
            string todayStr = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            string oldStart = cfg.batchStartDate ?? "";
            int oldPlanned = cfg.batchPlannedDays;

            // 无买入缺口：不保留“进行中的分批”；总资产未知时保留配置由调用方另行处理
            if (gap <= 0.01 && totalAssets > 0.005)
            {
                bi.days = 1; bi.day = 1; bi.remainDays = 1; bi.pct = 100.0; bi.startDate = "";
                if (cfg.batchStartDate != "") { cfg.batchStartDate = ""; bi.changed = true; }
                if (cfg.batchPlannedDays != 0) { cfg.batchPlannedDays = 0; bi.changed = true; }
                return bi;
            }

            DateTime start = today;
            bool validStart = !string.IsNullOrEmpty(oldStart) && DateTime.TryParseExact(oldStart, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out start);
            int elapsed = validStart ? Math.Max(0, QpTradeCalendar.CountTradingDays(start, today)) : 0;
            int planned = (oldPlanned >= 1 && oldPlanned <= 10) ? oldPlanned : 0;
            bool expired = validStart && planned > 0 && elapsed >= planned;
            bool needStart = !validStart || planned <= 0 || expired || gap <= 0.01;

            if (needStart)
            {
                int days = ModeDays(cfg, totalAssets, gap);
                start = today; elapsed = 0; planned = days;
                if (oldStart != todayStr) bi.changed = true;
                if (oldPlanned != planned) bi.changed = true;
                cfg.batchStartDate = todayStr;
                cfg.batchPlannedDays = planned;
            }
            if (planned <= 0) planned = ModeDays(cfg, totalAssets, gap);
            bi.days = ClampDays(planned);
            bi.startDate = start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            bi.day = Math.Min(bi.days, elapsed + 1);
            bi.remainDays = Math.Max(1, bi.days - bi.day + 1);
            bi.pct = 100.0 / bi.days;
            return bi;
        }
    }

  static class QpRiskGate
    {
        public const double GapBuffer = 0.015; // 1.5% 跳空/净值滞后缓冲

        public static double BuildBuyBudget(double cash, double holdings, double targetEquity, PlanConfig cfg, double drawdownPct, double dailyPnlPct, double weeklyPnlPct, double monthlyPnlPct, DateTime now)
        {
            // 旧签名兼容：目标权益已扣目标现金时，gap=min(可用现金, 目标权益−持仓)
            return BuildBuyBudget(cash, holdings, targetEquity, double.NaN, cfg, drawdownPct, dailyPnlPct, weeklyPnlPct, monthlyPnlPct, now);
        }

        // v4：目标现金是独立仓位；买入预算=min(可用现金−目标现金, 正差额合计)，再按自动/固定跨日分批摊薄
        public static double BuildBuyBudget(double cash, double holdings, double targetEquity, double targetCash, PlanConfig cfg, double drawdownPct, double dailyPnlPct, double weeklyPnlPct, double monthlyPnlPct, DateTime now)
        {
            if (cfg == null) cfg = new PlanConfig();
            if (cash < 0) cash = 0;
            double gap = Math.Max(0, targetEquity - holdings);
            double b = !double.IsNaN(targetCash) && targetCash >= 0 ? Math.Max(0, Math.Min(cash - targetCash, gap)) : Math.Min(cash, gap);
            // 跨日分批建仓：自动按缺口/总资产定 1/2/3 天；fixed 固定天数；once 一次；batchStartDate/batchPlannedDays 持久化
            double totalAssets = holdings + cash;
            QpBatchInfo bi = QpBatchPlan.Resolve(cfg, now, totalAssets, b);
            b = b / Math.Max(1, bi.remainDays);
            if (!double.IsNaN(drawdownPct))
            {
                // v3.6 三级回撤风控：≥5% 预算减半；≥10% 暂停新增；≥15% 熔断并冷静 5 个交易日
                if (drawdownPct >= 15.0) { QpCircuitBreaker.TripIfNeeded(drawdownPct, now); b = 0; }
                else if (drawdownPct >= 10.0) b = 0;
                else if (drawdownPct >= 5.0) b *= 0.5;
            }
            if (QpCircuitBreaker.IsActive(now)) b = 0;
            if (!double.IsNaN(dailyPnlPct) && dailyPnlPct <= -cfg.dailyLossLimitPct * 100.0) b = 0;
            if (!double.IsNaN(weeklyPnlPct) && weeklyPnlPct <= -cfg.weeklyLossLimitPct * 100.0) b *= 0.5;
            if (!double.IsNaN(monthlyPnlPct) && monthlyPnlPct <= -cfg.monthlyLossLimitPct * 100.0) b = 0;
            if (b < 0) b = 0;
            return Math.Round(b, 2);
        }

        public static QpBuyEvaluation EvaluateBuy(QpBuyContext c)
        {
            QpBuyEvaluation e = new QpBuyEvaluation();
            if (c == null) { e.gate = "RISK"; e.message = "缺少买入上下文"; return e; }
            PlanConfig cfg = c.cfg ?? new PlanConfig();
            if (!c.auditAllowBuy)
            {
                e.gate = "DATA"; e.message = string.IsNullOrEmpty(c.auditReason) ? "数据审计未通过，禁止可执行买单" : c.auditReason; return e;
            }
            if (c.defense && cfg.defenseNoBuy)
            {
                e.gate = "DEFENSE"; e.message = "防守档禁止主动买入（含低配补齐）"; return e;
            }
            if (c.hasSellConflict)
            {
                e.gate = "CONFLICT"; e.message = "同基金当日存在卖出/冻结卖单，禁止反向买入"; return e;
            }
            if (c.daysSinceLastSell >= 0 && c.daysSinceLastSell < Math.Max(1, cfg.feeGuardDays))
            {
                e.gate = "FEE"; e.message = "该基金 " + Math.Max(1, cfg.feeGuardDays) + " 个自然日内有卖出记录（距今 " + c.daysSinceLastSell + " 天），防来回申赎费禁止再买"; return e;
            }
            int cooldown = c.lastSellWasStop ? cfg.stopCooldownDays : cfg.rebalanceCooldownDays;
            int cooldownElapsed = c.tradingDaysSinceLastSell >= 0 ? c.tradingDaysSinceLastSell : c.daysSinceLastSell;
            if (cooldown > 0 && cooldownElapsed >= 0 && cooldownElapsed < cooldown)
            {
                e.gate = "COOLDOWN";
                e.message = (c.lastSellWasStop ? "止损/止盈后冷静期 " : "再平衡卖出后冷静期 ") + cooldown + " 个交易日（已过 " + cooldownElapsed + " 日），暂不买回";
                return e;
            }
            if (!string.IsNullOrEmpty(c.budgetBlockReason))
            {
                e.gate = "RISK"; e.message = c.budgetBlockReason + "；当日买入预算 ¥" + Math.Max(0, c.buyBudget).ToString("N2", CultureInfo.InvariantCulture) + "，未生成可执行买单"; return e;
            }
            if (c.cur > 0.005 && c.curProfit < -0.01)
            {
                e.gate = "ENTRY"; e.message = "亏损仓禁止补仓摊低成本（持仓收益 -¥" + Math.Abs(c.curProfit).ToString("N2", CultureInfo.InvariantCulture) + "）"; return e;
            }
            if (!c.entryOk)
            {
                e.gate = "ENTRY"; e.message = string.IsNullOrEmpty(c.entryReason) ? "买入逻辑未通过" : c.entryReason; return e;
            }
            double stopFrac = Math.Max(0.01, c.stopDistPct / 100.0);
            double perDollarRisk = stopFrac + c.buyFeeRate + c.redemptionFeeRate + c.gapBuffer;
            double potentialPct = c.rr; // caller passes R:R in c.rr for entry, or NaN
            if (c.rrRequired && (double.IsNaN(c.rr) || c.rr < 2.0))
            {
                e.gate = "RR"; e.message = "含费盈亏比 R:R " + (double.IsNaN(c.rr) ? "—" : c.rr.ToString("F2", CultureInfo.InvariantCulture)) + " < 2.0（止损 " + c.stopDistPct.ToString("F1", CultureInfo.InvariantCulture) + "% + 费用/跳空缓冲）"; return e;
            }
            string roleNorm = QpStopMatrix.NormalizeRole(c.role);
            bool coreRole = roleNorm == "core" || roleNorm == "value";
            double fundCapPct = coreRole ? cfg.coreMaxFundPct : cfg.satMaxFundPct;
            if (fundCapPct <= 0) fundCapPct = cfg.maxFundPct > 0 ? cfg.maxFundPct : (coreRole ? 40.0 : 20.0);
            double maxFundAdd = c.totalAssets * fundCapPct / 100.0 - c.cur;
            double maxClusterAdd = c.totalAssets * cfg.maxClusterPct / 100.0 - c.groupExposure;
            double maxTop2Add = double.PositiveInfinity;
            if (cfg.top2MaxPct > 0 && c.top2Exposure >= 0) maxTop2Add = c.totalAssets * cfg.top2MaxPct / 100.0 - c.top2Exposure;
            double maxRiskContribAdd = double.PositiveInfinity;
            if (cfg.riskContribMaxPct > 0 && cfg.riskContribMaxPct < 99.9 && c.existingRisk > 0.01 && perDollarRisk > 0)
            {
                double rrShare = cfg.riskContribMaxPct / 100.0;
                maxRiskContribAdd = rrShare / Math.Max(0.01, 1.0 - rrShare) * c.existingRisk / perDollarRisk;
            }
            double need = Math.Max(0, c.targetAmount - c.cur);
            double maxRiskAmt = Math.Min(c.totalAssets * cfg.riskPerTradePct, Math.Max(0, c.totalAssets * cfg.maxDailyRiskPct - c.riskUsed));
            double riskCapAmount = perDollarRisk > 0 ? maxRiskAmt / perDollarRisk : 0;
            double[] caps = new double[] { need, c.cashLeft, c.equityGapLeft, maxFundAdd, maxClusterAdd, maxTop2Add, maxRiskContribAdd, riskCapAmount };
            string[] gates = new string[] { "ENTRY", "BUDGET", "BUDGET", "CAP", "CAP", "CAP", "CAP", "RISK" };
            int lim = 0;
            for (int i = 1; i < caps.Length; i++) if (caps[i] < caps[lim]) lim = i;
            double amt = caps[lim];
            if (amt < c.minTrade)
            {
                e.gate = gates[lim];
                if (e.gate == "CAP")
                {
                    if (lim == 3) e.message = (coreRole ? "核心" : "卫星") + "单只上限 " + fundCapPct.ToString("0.##", CultureInfo.InvariantCulture) + "%（占总资产）已满，只减不增";
                    else if (lim == 4) e.message = "同主题/高相关簇 " + cfg.maxClusterPct.ToString("0.##", CultureInfo.InvariantCulture) + "% 上限已满，禁止加仓";
                    else if (lim == 5) e.message = "前两大持仓合计 " + cfg.top2MaxPct.ToString("0.##", CultureInfo.InvariantCulture) + "% 上限已满，禁止加仓";
                    else e.message = "单只风险贡献 " + cfg.riskContribMaxPct.ToString("0.##", CultureInfo.InvariantCulture) + "% 上限已满，禁止加仓";
                }
                else if (e.gate == "RISK") e.message = "单笔风险≤" + (cfg.riskPerTradePct * 100).ToString("F2", CultureInfo.InvariantCulture) + "% / 日风险≤" + (cfg.maxDailyRiskPct * 100).ToString("F2", CultureInfo.InvariantCulture) + "% 预算不足，按风险倒推可买金额低于最低 ¥" + c.minTrade.ToString("F0", CultureInfo.InvariantCulture);
                else if (e.gate == "BUDGET") e.message = "当日买入预算" + (c.budgetReduced ? "（已按回撤/周亏损限额折半）" : "") + "不足：可用预算 ¥" + c.cashLeft.ToString("N2", CultureInfo.InvariantCulture) + " / 目标权益余量 ¥" + c.equityGapLeft.ToString("N2", CultureInfo.InvariantCulture) + "，低于单笔最低 ¥" + c.minTrade.ToString("F0", CultureInfo.InvariantCulture);
                else e.message = "低配差额不足最低交易金额";
                return e;
            }
            amt = Math.Round(amt, 2);
            e.pass = true; e.gate = "PASS"; e.amount = amt;
            e.riskAmount = Math.Round(amt * perDollarRisk, 2);
            e.riskPct = c.totalAssets > 0 ? e.riskAmount / c.totalAssets * 100.0 : 0;
            e.message = "通过全部 Gate";
            return e;
        }

        public static string EntryRuleText(string role)
        {
            role = QpStopMatrix.NormalizeRole(role);
            if (role == "reversal") return "MA60走平/向上，不再创新低且回到MA20×0.95以上";
            if (role == "core") return "仅做目标权重再平衡；代理指数收盘≥MA60";
            if (role == "value") return "仅做目标权重再平衡；代理指数收盘≥MA60，不追涨";
            return "收盘站上MA20且MA20走平/上行，20日动量>0，RSI≤75，MACD未死叉";
        }
    }

    class QpExchangeFeeResult
    {
        public double amount, commission, transfer, stamp, total, ratePct, net;
        public double commissionPct, minCommission, stampPct, transferPct;
        public string kind = "stock", side = "buy";
    }

    static class QpExchangeFee
    {
        static double Clamp(double v, double min, double max, double dft)
        {
            if (double.IsNaN(v) || double.IsInfinity(v) || v < min || v > max) return dft;
            return v;
        }

        // 场内 ETF / 股票交易费用估算。费率参数均为百分比数值（如 0.025 表示万 2.5）。
        public static QpExchangeFeeResult Quote(double amount, bool sell, bool etf, double commissionPct, double minCommission, double stampPct, double transferPct)
        {
            QpExchangeFeeResult r = new QpExchangeFeeResult();
            if (double.IsNaN(amount) || amount < 0) amount = 0;
            if (amount > 1e12) amount = 0;
            commissionPct = Clamp(commissionPct, 0, 1, 0.025);
            minCommission = Clamp(minCommission, 0, 1000, 5);
            stampPct = Clamp(stampPct, 0, 1, 0.05);
            transferPct = Clamp(transferPct, 0, 0.1, 0.001);
            r.amount = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
            r.kind = etf ? "etf" : "stock"; r.side = sell ? "sell" : "buy";
            r.commissionPct = commissionPct; r.minCommission = minCommission; r.stampPct = stampPct; r.transferPct = transferPct;
            if (amount > 0)
            {
                r.commission = Math.Round(Math.Max(amount * commissionPct / 100.0, minCommission), 2, MidpointRounding.AwayFromZero);
                r.transfer = etf ? 0 : Math.Round(amount * transferPct / 100.0, 2, MidpointRounding.AwayFromZero);
                r.stamp = (!etf && sell) ? Math.Round(amount * stampPct / 100.0, 2, MidpointRounding.AwayFromZero) : 0;
            }
            r.total = Math.Round(r.commission + r.transfer + r.stamp, 2, MidpointRounding.AwayFromZero);
            r.ratePct = amount > 0 ? r.total / amount * 100.0 : 0;
            r.net = Math.Round(sell ? amount - r.total : amount + r.total, 2, MidpointRounding.AwayFromZero);
            return r;
        }
    }
}
