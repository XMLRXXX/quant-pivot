using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace QuantPivot
{
    // ======================= v4.0 手机局域网同步（桌面端） =======================
    class QpSyncConflict
    {
        public string path = "";
        public string label = "";
        public string desktop = "";
        public string phone = "";
        public string chosen = "";
    }

    class QpSyncMergeResult
    {
        public Dictionary<string, object> merged = new Dictionary<string, object>();
        public List<QpSyncConflict> conflicts = new List<QpSyncConflict>();
        public int added, changed, removed;
        public bool hasBase;
    }

    static class QpSyncEngine
    {
        const string BASE_FILE = "sync_base.json";

        public static string BaseFilePath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, BASE_FILE); }
        }

        // ---------- 桌面本地状态 ----------
        public static Dictionary<string, object> LoadDesktopState()
        {
            AppConfig cfg = ConfigStore.Load();
            PortfolioData pdata = PortfolioStore.LoadOrMigrate(cfg);
            PlanConfig pcfg = PlanStore.LoadConfig(pdata);
            List<WatchItem> wl = WatchStore.Load();
            Dictionary<string, object> state = new Dictionary<string, object>();
            state["appVersion"] = "desktop-4.4.0";
            state["exportedAt"] = QpClock.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            state["config"] = ParseDict(Api.Serialize(cfg));
            state["portfolio"] = ParseDict(Api.Serialize(pdata));
            state["plan"] = ParseDict(Api.Serialize(pcfg));
            state["watchlist"] = ParseList(Api.Serialize(wl ?? new List<WatchItem>()));
            try
            {
                if (File.Exists(QpResearchV44Service.SnapshotPath))
                {
                    string txt = File.ReadAllText(QpResearchV44Service.SnapshotPath, Encoding.UTF8);
                    if (!string.IsNullOrEmpty(txt)) state["researchSnapshot"] = ParseDict(txt);
                }
            }
            catch { }
            SanitizeLegacyDemoSeed(state);
            return state;
        }

        public static Dictionary<string, object> LoadDesktopBase()
        {
            try
            {
                if (!File.Exists(BaseFilePath)) return null;
                Dictionary<string, object> root = ParseDict(File.ReadAllText(BaseFilePath, Encoding.UTF8));
                if (root == null) return null;
                return GetDict(root, "data");
            }
            catch { return null; }
        }

        public static void SaveBase(Dictionary<string, object> state)
        {
            Dictionary<string, object> root = new Dictionary<string, object>();
            root["savedAt"] = QpClock.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            root["data"] = state;
            WriteUtf8(BaseFilePath, Api.Serialize(root));
        }

        public static string LastSyncText()
        {
            try
            {
                if (!File.Exists(BaseFilePath)) return "尚未同步";
                Dictionary<string, object> root = ParseDict(File.ReadAllText(BaseFilePath, Encoding.UTF8));
                if (root == null || !root.ContainsKey("savedAt")) return "尚未同步";
                string raw = Convert.ToString(root["savedAt"]);
                DateTime dt;
                if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                    return "上次同步 " + dt.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
                return string.IsNullOrEmpty(raw) ? "尚未同步" : ("上次同步 " + raw);
            }
            catch { return "同步记录不可读"; }
        }

        public static void WriteUtf8(string path, string text)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, text ?? "", new UTF8Encoding(false));
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        // ---------- 应用合并结果到桌面本机 ----------
        public static string ApplyDesktopMerged(Dictionary<string, object> merged)
        {
            if (merged == null) throw new Exception("没有合并结果");
            SanitizeLegacyDemoSeed(merged);
            Dictionary<string, object> portfolioDict = GetDict(merged, "portfolio");
            Dictionary<string, object> planDict = GetDict(merged, "plan");
            if (portfolioDict == null || planDict == null) throw new Exception("合并结果缺少 portfolio 或 plan");
            PlanConfig pcfg = Api.Deserialize<PlanConfig>(Api.Serialize(planDict));
            PlanStore.NormalizeConfig(pcfg);
            PortfolioData pdata = Api.Deserialize<PortfolioData>(Api.Serialize(portfolioDict));
            if (pdata == null) throw new Exception("账本反序列化失败");
            if (pdata.funds == null) pdata.funds = new List<PortfolioFund>();
            if (pdata.openings == null) pdata.openings = new List<OpeningPosition>();
            if (pdata.trades == null) pdata.trades = new List<TradeRecord>();
            object wlObj = merged.ContainsKey("watchlist") ? merged["watchlist"] : null;
            List<WatchItem> wl = null;
            try { wl = Api.Deserialize<List<WatchItem>>(Api.Serialize(wlObj ?? new List<object>())); }
            catch { wl = new List<WatchItem>(); }
            if (wl == null) wl = new List<WatchItem>();

            PlanStore.SaveConfig(pcfg);
            WriteUtf8(WatchStore.WatchPath, Api.Serialize(wl));
            WriteUtf8(PortfolioStore.PortfolioPath, Api.Serialize(pdata));

            AppConfig cfg = ConfigStore.Load();
            PortfolioState st = PortfolioStore.BuildState(pdata);
            PortfolioStore.SyncConfig(pdata, cfg, st);
            ConfigStore.Save(cfg);
            return "持仓 " + st.ActiveFunds.Count + " 只 · 流水 " + ((pdata.trades == null ? 0 : pdata.trades.Count) + (pdata.openings == null ? 0 : pdata.openings.Count)) + " 条（含期初建仓）";
        }

        // ---------- 直接覆盖（不做合并；来源端完整替换目标端） ----------
        public static QpSyncMergeResult Overwrite(Dictionary<string, object> desktop, Dictionary<string, object> phone, bool desktopToPhone)
        {
            Dictionary<string, object> source = desktopToPhone ? desktop : phone;
            if (source == null) throw new Exception("来源端数据为空，无法覆盖");
            if (GetDict(source, "portfolio") == null || GetDict(source, "plan") == null) throw new Exception("来源端数据缺少 portfolio 或 plan");
            QpSyncMergeResult r = new QpSyncMergeResult();
            r.hasBase = false;
            r.merged = source;
            r.added = 0; r.changed = 0; r.removed = 0;
            SanitizeLegacyDemoSeed(r.merged);
            return r;
        }

        // ---------- 三方合并 ----------
        public static QpSyncMergeResult Merge(Dictionary<string, object> desktop, Dictionary<string, object> phone, Dictionary<string, object> baseState, bool preferDesktop)
        {
            QpSyncMergeResult r = new QpSyncMergeResult();
            r.hasBase = baseState != null;
            Dictionary<string, object> dPf = GetDict(desktop, "portfolio") ?? new Dictionary<string, object>();
            Dictionary<string, object> pPf = GetDict(phone, "portfolio") ?? new Dictionary<string, object>();
            Dictionary<string, object> bPf = baseState == null ? null : (GetDict(baseState, "portfolio") ?? new Dictionary<string, object>());
            Dictionary<string, object> dPlan = GetDict(desktop, "plan") ?? new Dictionary<string, object>();
            Dictionary<string, object> pPlan = GetDict(phone, "plan") ?? new Dictionary<string, object>();
            Dictionary<string, object> bPlan = baseState == null ? null : (GetDict(baseState, "plan") ?? new Dictionary<string, object>());
            IList dWl = GetList(desktop, "watchlist");
            IList pWl = GetList(phone, "watchlist");
            IList bWl = baseState == null ? null : GetList(baseState, "watchlist");

            Dictionary<string, object> mPf = new Dictionary<string, object>();
            MergeScalarDict(dPf, pPf, bPf, "portfolio", mPf, preferDesktop, r);
            mPf["funds"] = MergeRecordList(GetList(dPf, "funds"), GetList(pPf, "funds"), bPf == null ? null : GetList(bPf, "funds"), "fund", "portfolio.funds", preferDesktop, r);
            mPf["openings"] = MergeRecordList(GetList(dPf, "openings"), GetList(pPf, "openings"), bPf == null ? null : GetList(bPf, "openings"), "opening", "portfolio.openings", preferDesktop, r);
            mPf["trades"] = MergeRecordList(GetList(dPf, "trades"), GetList(pPf, "trades"), bPf == null ? null : GetList(bPf, "trades"), "trade", "portfolio.trades", preferDesktop, r);

            Dictionary<string, object> mPlan = new Dictionary<string, object>();
            MergeScalarDict(dPlan, pPlan, bPlan, "plan", mPlan, preferDesktop, r);
            mPlan["targets"] = MergeRecordList(GetList(dPlan, "targets"), GetList(pPlan, "targets"), bPlan == null ? null : GetList(bPlan, "targets"), "target", "plan.targets", preferDesktop, r);

            List<object> mWl = MergeWatchList(dWl, pWl, bWl, preferDesktop, r);

            r.merged["appVersion"] = "desktop-4.4.0";
            r.merged["exportedAt"] = QpClock.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            r.merged["config"] = GetDict(desktop, "config") ?? new Dictionary<string, object>();
            r.merged["portfolio"] = mPf;
            r.merged["plan"] = mPlan;
            r.merged["watchlist"] = mWl;
            // 只读研究快照：桌面权威、整包透传；手机端不参与计算，缺失时保留手机旧值
            object dRs = desktop != null && desktop.ContainsKey("researchSnapshot") ? desktop["researchSnapshot"] : null;
            object pRs = phone != null && phone.ContainsKey("researchSnapshot") ? phone["researchSnapshot"] : null;
            if (dRs != null) r.merged["researchSnapshot"] = dRs;
            else if (pRs != null) r.merged["researchSnapshot"] = pRs;
            SanitizeLegacyDemoSeed(r.merged);
            return r;
        }

        public static int FlowCount(Dictionary<string, object> state)
        {
            Dictionary<string, object> pf = GetDict(state, "portfolio");
            if (pf == null) return 0;
            IList tr = GetList(pf, "trades");
            IList op = GetList(pf, "openings");
            return (tr == null ? 0 : tr.Count) + (op == null ? 0 : op.Count);
        }

        public static Dictionary<string, object> ComparableCore(Dictionary<string, object> state)
        {
            if (state == null) return null;
            Dictionary<string, object> o = new Dictionary<string, object>();
            o["portfolio"] = GetDict(state, "portfolio");
            o["plan"] = GetDict(state, "plan");
            o["watchlist"] = GetList(state, "watchlist");
            return o;
        }

        public static bool SameCore(Dictionary<string, object> a, Dictionary<string, object> b)
        {
            if (a == null || b == null) return false;
            return Eq(ComparableCore(a), ComparableCore(b));
        }

        static void MergeScalarDict(Dictionary<string, object> d, Dictionary<string, object> p, Dictionary<string, object> b, string pathPrefix, Dictionary<string, object> outDict, bool preferDesktop, QpSyncMergeResult r)
        {
            List<string> keys = new List<string>();
            AddKeys(keys, d); AddKeys(keys, p); if (b != null) AddKeys(keys, b);
            foreach (string k in keys)
            {
                if (k == "funds" || k == "openings" || k == "trades" || k == "targets") continue;
                object dv = Raw(d, k), pv = Raw(p, k), bv = b == null ? null : Raw(b, k);
                object cv = MergeValue(dv, pv, bv, pathPrefix + "." + k, k, preferDesktop, r);
                if (cv != null) outDict[k] = cv;
            }
        }

        static object MergeValue(object dv, object pv, object bv, string path, string label, bool preferDesktop, QpSyncMergeResult r)
        {
            if (Eq(dv, pv)) return CloneVal(dv);
            if (Eq(dv, bv)) return CloneVal(pv);
            if (Eq(pv, bv)) return CloneVal(dv);
            QpSyncConflict c = new QpSyncConflict();
            c.path = path; c.label = label; c.desktop = FmtVal(dv); c.phone = FmtVal(pv);
            c.chosen = preferDesktop ? "桌面" : "手机";
            r.conflicts.Add(c);
            return CloneVal(preferDesktop ? dv : pv);
        }

        static List<object> MergeWatchList(IList d, IList p, IList b, bool preferDesktop, QpSyncMergeResult r)
        {
            return MergeRecordList(d, p, b, "watch", "watchlist", preferDesktop, r);
        }

        static List<object> MergeRecordList(IList dList, IList pList, IList bList, string kind, string pathPrefix, bool preferDesktop, QpSyncMergeResult r)
        {
            List<string> order = new List<string>();
            Dictionary<string, Dictionary<string, object>> dm = MapRecords(dList, kind, order);
            Dictionary<string, Dictionary<string, object>> pm = MapRecords(pList, kind, order);
            Dictionary<string, Dictionary<string, object>> bm = MapRecords(bList, kind, order);
            List<object> outList = new List<object>();
            foreach (string key in order)
            {
                Dictionary<string, object> recD, recP, recB;
                dm.TryGetValue(key, out recD); pm.TryGetValue(key, out recP); bm.TryGetValue(key, out recB);
                if (recD == null && recP == null && recB == null) continue;
                // 删除 / 单边存在
                if (recD == null && recP == null) continue;
                if (recD == null)
                {
                    if (recB == null) { outList.Add(NormalizeRecord(kind, recP)); continue; }
                    if (EqRec(kind, recP, recB)) continue;
                    bool keepPhone = !preferDesktop;
                    AddConflict(r, pathPrefix + "." + key, kindLabel(kind) + " " + key + "（桌面已删除，手机有修改）", "已删除", FmtVal(recP), keepPhone);
                    if (keepPhone) outList.Add(NormalizeRecord(kind, recP));
                    continue;
                }
                if (recP == null)
                {
                    if (recB == null) { outList.Add(NormalizeRecord(kind, recD)); continue; }
                    if (EqRec(kind, recD, recB)) continue;
                    bool keepDesk = preferDesktop;
                    AddConflict(r, pathPrefix + "." + key, kindLabel(kind) + " " + key + "（手机已删除，桌面有修改）", FmtVal(recD), "已删除", keepDesk);
                    if (keepDesk) outList.Add(NormalizeRecord(kind, recD));
                    continue;
                }
                // 两边都有：逐字段合并
                Dictionary<string, object> mergedRec = MergeRecordFields(kind, recD, recP, recB, pathPrefix + "." + key, preferDesktop, r);
                outList.Add(mergedRec);
            }
            // 统计口径：合并结果相对「桌面当前状态」的净变化（新增 / 修改 / 删除），与手机端是否有基线无关
            Dictionary<string, Dictionary<string, object>> mm = new Dictionary<string, Dictionary<string, object>>();
            foreach (object item in outList)
            {
                Dictionary<string, object> rec = item as Dictionary<string, object>;
                if (rec == null) continue;
                string k = RecordKey(kind, rec);
                if (!string.IsNullOrEmpty(k)) mm[k] = rec;
            }
            foreach (KeyValuePair<string, Dictionary<string, object>> kv in mm)
            {
                Dictionary<string, object> recD;
                if (!dm.TryGetValue(kv.Key, out recD)) r.added++;
                else if (!EqRec(kind, kv.Value, recD)) r.changed++;
            }
            foreach (string k in dm.Keys) if (!mm.ContainsKey(k)) r.removed++;
            return outList;
        }

        static void AddConflict(QpSyncMergeResult r, string path, string label, string desk, string phone, bool deskChosen)
        {
            QpSyncConflict c = new QpSyncConflict();
            c.path = path; c.label = label; c.desktop = desk; c.phone = phone; c.chosen = deskChosen ? "桌面" : "手机";
            r.conflicts.Add(c);
        }

        static Dictionary<string, object> MergeRecordFields(string kind, Dictionary<string, object> d, Dictionary<string, object> p, Dictionary<string, object> b, string pathPrefix, bool preferDesktop, QpSyncMergeResult r)
        {
            Dictionary<string, object> outRec = new Dictionary<string, object>();
            string[] strFields, numFields;
            GetFields(kind, out strFields, out numFields);
            foreach (string f in strFields)
            {
                string sdv = SVal(d, f, kind), spv = SVal(p, f, kind), sbv = b == null ? "" : SVal(b, f, kind);
                object scv = MergeValue(sdv, spv, sbv, pathPrefix + "." + f, fieldLabel(f), preferDesktop, r);
                outRec[f] = scv == null ? "" : scv;
            }
            foreach (string f in numFields)
            {
                if (f == "yesterdayPnl" && kind == "trade")
                {
                    object odv = NullableNum(d, f), opv = NullableNum(p, f), obv = b == null ? null : NullableNum(b, f);
                    object ocv = MergeValue(odv, opv, obv, pathPrefix + "." + f, fieldLabel(f), preferDesktop, r);
                    if (ocv != null) outRec[f] = ocv;
                    continue;
                }
                if (f == "createdAt" && kind == "trade")
                {
                    double tcD = ToTimeMs(DVal(d, f)), tcP = ToTimeMs(DVal(p, f)), tcB = b == null ? 0 : ToTimeMs(DVal(b, f));
                    object tcv = MergeValue(tcD, tcP, tcB, pathPrefix + "." + f, fieldLabel(f), preferDesktop, r);
                    outRec[f] = (long)Math.Round(tcv == null ? 0 : Convert.ToDouble(tcv, CultureInfo.InvariantCulture));
                    continue;
                }
                double ddv = DVal(d, f), dpv = DVal(p, f), dbv = b == null ? 0 : DVal(b, f);
                object dcv = MergeValue(ddv, dpv, dbv, pathPrefix + "." + f, fieldLabel(f), preferDesktop, r);
                outRec[f] = dcv == null ? 0.0 : dcv;
            }
            string[] boolFields = GetBoolFields(kind);
            foreach (string f in boolFields)
            {
                bool bdv = BVal(d, f), bpv = BVal(p, f), bbv = b != null && BVal(b, f);
                object bcv = MergeValue(bdv, bpv, bbv, pathPrefix + "." + f, fieldLabel(f), preferDesktop, r);
                outRec[f] = bcv != null && (bool)bcv;
            }
            // 保留任何额外字段（以桌面为准，桌面没有取手机）
            CopyExtras(outRec, d, p, kind);
            return outRec;
        }

        static void CopyExtras(Dictionary<string, object> outRec, Dictionary<string, object> d, Dictionary<string, object> p, string kind)
        {
            // 当前版本没有额外字段；保留扩展位，避免未来字段静默丢失
            foreach (KeyValuePair<string, object> kv in d) if (!outRec.ContainsKey(kv.Key) && !IsKnownField(kind, kv.Key)) outRec[kv.Key] = CloneVal(kv.Value);
            foreach (KeyValuePair<string, object> kv in p) if (!outRec.ContainsKey(kv.Key) && !IsKnownField(kind, kv.Key)) outRec[kv.Key] = CloneVal(kv.Value);
        }

        static Dictionary<string, object> NormalizeRecord(string kind, Dictionary<string, object> rec)
        {
            Dictionary<string, object> o = new Dictionary<string, object>();
            string[] strFields, numFields;
            GetFields(kind, out strFields, out numFields);
            foreach (string f in strFields) o[f] = SVal(rec, f, kind);
            foreach (string f in numFields)
            {
                if (f == "yesterdayPnl" && kind == "trade") { object v = NullableNum(rec, f); if (v != null) o[f] = v; }
                else if (f == "createdAt" && kind == "trade") o[f] = (long)Math.Round(ToTimeMs(DVal(rec, f)));
                else o[f] = DVal(rec, f);
            }
            foreach (string f in GetBoolFields(kind)) o[f] = BVal(rec, f);
            foreach (KeyValuePair<string, object> kv in rec) if (!o.ContainsKey(kv.Key) && !IsKnownField(kind, kv.Key)) o[kv.Key] = CloneVal(kv.Value);
            return o;
        }

        static void GetFields(string kind, out string[] strFields, out string[] numFields)
        {
            if (kind == "fund")
            {
                strFields = new string[] { "code", "name", "group", "etfCode", "lookthroughCode", "etfName", "indexName", "addedDate", "valuationType", "valuationBoard", "valuationName", "proxyCode", "proxyLabel", "fundType", "shareClass" };
                numFields = new string[] { "buyFeeRate", "redeemLt7", "redeemLt30", "redeemLt180", "redeemGe180", "minBuyAmount", "maxDailyBuy", "minRedeemAmount", "lockDays", "confirmDays", "salesServiceRate" };
            }
            else if (kind == "opening")
            {
                strFields = new string[] { "code", "date", "note" };
                numFields = new string[] { "amount", "holdingProfit", "yesterdayPnl" };
            }
            else if (kind == "target")
            {
                strFields = new string[] { "code", "strategyType", "benchmark" };
                numFields = new string[] { "weight" };
            }
            else if (kind == "watch")
            {
                strFields = new string[] { "code", "name", "market", "kind", "typeLabel" };
                numFields = new string[0];
            }
            else
            {
                strFields = new string[] { "id", "date", "code", "type", "confirmDate", "status", "note" };
                numFields = new string[] { "amount", "profit", "createdAt", "yesterdayPnl", "fee" };
            }
        }

        static string[] GetBoolFields(string kind)
        {
            if (kind == "fund") return new string[] { "archived", "qdii", "purchasePaused", "redeemPaused", "exchangeTraded" };
            if (kind == "opening") return new string[] { "snapshot" };
            return new string[0];
        }

        static bool BVal(Dictionary<string, object> rec, string key)
        {
            if (rec == null || !rec.ContainsKey(key)) return false;
            object v = rec[key];
            if (v == null) return false;
            if (v is bool) return (bool)v;
            string s = Convert.ToString(v, CultureInfo.InvariantCulture);
            if (s == "true" || s == "1") return true;
            return false;
        }

        static bool IsKnownField(string kind, string field)
        {
            string[] s, n; GetFields(kind, out s, out n);
            foreach (string x in s) if (x == field) return true;
            foreach (string x in n) if (x == field) return true;
            foreach (string x in GetBoolFields(kind)) if (x == field) return true;
            return false;
        }

        static string kindLabel(string kind)
        {
            if (kind == "fund") return "基金档案";
            if (kind == "opening") return "期初快照";
            if (kind == "trade") return "交易流水";
            if (kind == "target") return "目标配置";
            if (kind == "watch") return "自选";
            return kind;
        }

        static string fieldLabel(string f)
        {
            if (f == "amount") return "金额";
            if (f == "holdingProfit") return "持有收益";
            if (f == "yesterdayPnl") return "昨日收益";
            if (f == "profit") return "持有收益";
            if (f == "date") return "日期";
            if (f == "note") return "备注";
            if (f == "snapshot") return "期初快照标记";
            if (f == "name") return "名称";
            if (f == "group") return "分组";
            if (f == "etfCode") return "ETF代码";
            if (f == "lookthroughCode") return "穿透代码";
            if (f == "etfName") return "ETF名称";
            if (f == "indexName") return "跟踪指数";
            if (f == "archived") return "归档";
            if (f == "addedDate") return "加入日期";
            if (f == "valuationType") return "估值方式";
            if (f == "valuationBoard") return "板块键";
            if (f == "valuationName") return "板块名称";
            if (f == "proxyCode") return "代理K线代码";
            if (f == "proxyLabel") return "代理K线标签";
            if (f == "weight") return "目标权重";
            if (f == "strategyType") return "策略类型";
            if (f == "benchmark") return "基准";
            if (f == "createdAt") return "创建时间";
            if (f == "type") return "类型";
            if (f == "kind") return "种类";
            if (f == "typeLabel") return "类型标签";
            if (f == "market") return "市场";
            if (f == "cash") return "可用现金";
            if (f == "feeGuardDays") return "持有期硬保护";
            if (f == "enableShortTerm") return "短线止损止盈";
            if (f == "takeProfitEnabled") return "分批止盈";
            if (f == "riskPerTradePct") return "单笔风险上限";
            if (f == "maxDailyRiskPct") return "单日风险上限";
            if (f == "maxFundPct") return "单基金上限";
            if (f == "maxClusterPct") return "簇群上限";
            if (f == "defenseNoBuy") return "防守档禁买";
            return f;
        }

        // ---------- record mapping ----------
        static Dictionary<string, Dictionary<string, object>> MapRecords(IList list, string kind, List<string> order)
        {
            Dictionary<string, Dictionary<string, object>> map = new Dictionary<string, Dictionary<string, object>>();
            if (list == null) return map;
            foreach (object item in list)
            {
                Dictionary<string, object> rec = item as Dictionary<string, object>;
                if (rec == null) continue;
                string key = RecordKey(kind, rec);
                if (string.IsNullOrEmpty(key)) continue;
                if (!map.ContainsKey(key) && !order.Contains(key)) order.Add(key);
                map[key] = rec;
            }
            return map;
        }

        static string RecordKey(string kind, Dictionary<string, object> rec)
        {
            if (kind == "watch") return (SVal(rec, "market", kind).ToLowerInvariant()) + ":" + SVal(rec, "code", kind);
            if (kind == "trade") return SVal(rec, "id", kind);
            return SVal(rec, "code", kind);
        }

        // ---------- string / number accessors with per-kind defaults ----------
        static string SVal(Dictionary<string, object> rec, string key, string kind)
        {
            if (rec == null) return "";
            object v = Raw(rec, key);
            if (v == null) return "";
            string s = Convert.ToString(v, CultureInfo.InvariantCulture);
            if (s == null) return "";
            if (key == "type" && kind == "trade" && s.Length == 0) return "buy";
            if (key == "market" && kind == "watch") return s.ToLowerInvariant();
            return s;
        }

        static double DVal(Dictionary<string, object> rec, string key)
        {
            if (rec == null) return 0;
            object v = Raw(rec, key);
            if (v == null) return 0;
            double d;
            if (v is bool) return ((bool)v) ? 1 : 0;
            if (v is double) return (double)v;
            if (v is int) return (int)v;
            if (v is long) return (long)v;
            if (v is decimal) return (double)(decimal)v;
            if (double.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
            return 0;
        }

        // 桌面端旧流水 createdAt 存的是 DateTime.Ticks（18 位），Android 用毫秒；同步时统一为 Unix 毫秒
        static double ToTimeMs(double v)
        {
            if (v <= 0) return 0;
            if (v > 1e15) return Math.Round((v - 621355968000000000.0) / 10000.0);
            return Math.Round(v);
        }

        static object NullableNum(Dictionary<string, object> rec, string key)
        {
            if (rec == null || !rec.ContainsKey(key)) return null;
            object v = rec[key];
            if (v == null) return null;
            return DVal(rec, key);
        }

        static object Raw(Dictionary<string, object> rec, string key)
        {
            if (rec == null || !rec.ContainsKey(key)) return null;
            return rec[key];
        }

        static void AddKeys(List<string> keys, Dictionary<string, object> d)
        {
            if (d == null) return;
            foreach (string k in d.Keys) if (!keys.Contains(k)) keys.Add(k);
        }

        // ---------- canonical equality ----------
        public static bool Eq(object a, object b)
        {
            return Canon(a) == Canon(b);
        }

        static bool EqRec(string kind, Dictionary<string, object> a, Dictionary<string, object> b)
        {
            return Eq(NormalizeRecord(kind, a), NormalizeRecord(kind, b));
        }

        public static string Canon(object o)
        {
            if (o == null) return "null";
            if (o is string) return Api.Serialize((string)o);
            if (o is bool) return ((bool)o) ? "true" : "false";
            if (o is double || o is float || o is decimal || o is int || o is long || o is short) return Convert.ToDouble(o, CultureInfo.InvariantCulture).ToString("R", CultureInfo.InvariantCulture);
            Dictionary<string, object> dict = o as Dictionary<string, object>;
            if (dict != null)
            {
                List<string> keys = new List<string>();
                foreach (string k in dict.Keys) if (dict[k] != null) keys.Add(k);
                keys.Sort(StringComparer.Ordinal);
                StringBuilder sb = new StringBuilder("{");
                for (int i = 0; i < keys.Count; i++)
                {
                    if (i > 0) sb.Append(",");
                    sb.Append(Api.Serialize(keys[i])).Append(":").Append(Canon(dict[keys[i]]));
                }
                sb.Append("}");
                return sb.ToString();
            }
            IList list = o as IList;
            if (list != null)
            {
                StringBuilder sb = new StringBuilder("[");
                for (int i = 0; i < list.Count; i++) { if (i > 0) sb.Append(","); sb.Append(Canon(list[i])); }
                sb.Append("]");
                return sb.ToString();
            }
            return Api.Serialize(o);
        }

        static string FmtVal(object o)
        {
            if (o == null) return "（无）";
            string s = o is Dictionary<string, object> ? "{…}" : (o is IList ? "[…]" : Convert.ToString(o, CultureInfo.InvariantCulture));
            if (s == null) s = "";
            if (s.Length > 46) s = s.Substring(0, 45) + "…";
            return s;
        }

        static object CloneVal(object o)
        {
            if (o == null) return null;
            if (o is Dictionary<string, object> || o is IList) return ParseAny(Api.Serialize(o));
            return o;
        }

        // v3.7.1 防御性清理：手机端同步包若混入公开演示种子（110020/161725/000478，5000/3000/2000），
        // 仅在同时存在真实持仓时剔除演示记录，避免桌面端写回旧演示持仓；纯演示账本不动。
        static bool IsLegacyDemoCode(object code)
        {
            string c = code == null ? "" : Convert.ToString(code, CultureInfo.InvariantCulture);
            return c == "110020" || c == "161725" || c == "000478";
        }

        static double SeedDemoAmount(string code)
        {
            if (code == "110020") return 5000;
            if (code == "161725") return 3000;
            if (code == "000478") return 2000;
            return 0;
        }

        static double SeedDemoWeight(string code)
        {
            if (code == "110020") return 40;
            if (code == "161725") return 35;
            if (code == "000478") return 25;
            return 0;
        }

        static double NumValue(object v)
        {
            if (v == null) return 0;
            double d;
            if (double.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
            return 0;
        }

        static string RecordCode(object rec)
        {
            Dictionary<string, object> d = rec as Dictionary<string, object>;
            if (d == null || !d.ContainsKey("code") || d["code"] == null) return "";
            return Convert.ToString(d["code"], CultureInfo.InvariantCulture);
        }

        static bool RecordHasDemoNote(object rec)
        {
            Dictionary<string, object> d = rec as Dictionary<string, object>;
            if (d == null || !d.ContainsKey("note") || d["note"] == null) return false;
            string note = Convert.ToString(d["note"], CultureInfo.InvariantCulture) ?? "";
            return note.IndexOf("公开演示数据", StringComparison.Ordinal) >= 0;
        }

        static IList FilterOutLegacyDemo(IList list)
        {
            if (list == null) return null;
            List<object> kept = new List<object>();
            for (int i = 0; i < list.Count; i++)
            {
                object rec = list[i];
                if (IsLegacyDemoCode(RecordCode(rec))) continue;
                kept.Add(rec);
            }
            return kept;
        }

        public static void SanitizeLegacyDemoSeed(Dictionary<string, object> state)
        {
            if (state == null) return;
            Dictionary<string, object> cfg = GetDict(state, "config");
            Dictionary<string, object> pf = GetDict(state, "portfolio");
            Dictionary<string, object> plan = GetDict(state, "plan");
            if (cfg == null || pf == null || plan == null) return;
            IList funds = GetList(pf, "funds");
            IList openings = GetList(pf, "openings");
            IList trades = GetList(pf, "trades");
            IList targets = GetList(plan, "targets");
            IList holdings = GetList(cfg, "holdings");

            int realCount = 0;
            HashSet<string> present = new HashSet<string>();
            AddLegacyDemoInfo(funds, ref realCount, present);
            AddLegacyDemoInfo(openings, ref realCount, present);
            AddLegacyDemoInfo(holdings, ref realCount, present);
            AddLegacyDemoInfo(targets, ref realCount, present);
            if (realCount <= 0) return; // 纯演示账本保留

            bool hasDemoNote = false;
            if (openings != null) for (int i = 0; i < openings.Count; i++) if (RecordHasDemoNote(openings[i])) hasDemoNote = true;
            if (holdings != null) for (int i = 0; i < holdings.Count; i++) if (RecordHasDemoNote(holdings[i])) hasDemoNote = true;

            string[] demoCodes = new string[] { "110020", "161725", "000478" };
            bool allThree = true;
            for (int i = 0; i < demoCodes.Length; i++) if (!present.Contains(demoCodes[i])) allThree = false;
            bool seedSignature = false;
            if (allThree)
            {
                bool amountsOk = true, weightsOk = true;
                for (int i = 0; i < demoCodes.Length; i++)
                {
                    string c = demoCodes[i];
                    double amt = 0; bool noteOk = false;
                    if (openings != null)
                    {
                        for (int j = 0; j < openings.Count; j++)
                        {
                            if (RecordCode(openings[j]) != c) continue;
                            Dictionary<string, object> od = openings[j] as Dictionary<string, object>;
                            if (od != null && od.ContainsKey("amount")) amt += NumValue(od["amount"]);
                            if (RecordHasDemoNote(openings[j])) noteOk = true;
                        }
                    }
                    if (holdings != null)
                    {
                        for (int j = 0; j < holdings.Count; j++)
                        {
                            if (RecordCode(holdings[j]) == c && RecordHasDemoNote(holdings[j])) noteOk = true;
                        }
                    }
                    if (!noteOk && Math.Abs(amt - SeedDemoAmount(c)) > 0.01) amountsOk = false;
                    bool hasTarget = false, weightOk = false;
                    if (targets != null)
                    {
                        for (int j = 0; j < targets.Count; j++)
                        {
                            if (RecordCode(targets[j]) != c) continue;
                            hasTarget = true;
                            Dictionary<string, object> td = targets[j] as Dictionary<string, object>;
                            if (td != null && td.ContainsKey("weight") && Math.Abs(NumValue(td["weight"]) - SeedDemoWeight(c)) <= 0.05) weightOk = true;
                        }
                    }
                    if (hasTarget && !weightOk) weightsOk = false;
                }
                seedSignature = amountsOk && weightsOk;
            }
            if (!hasDemoNote && !seedSignature) return;

            if (funds != null) pf["funds"] = FilterOutLegacyDemo(funds);
            if (openings != null) pf["openings"] = FilterOutLegacyDemo(openings);
            if (trades != null) pf["trades"] = FilterOutLegacyDemo(trades);
            if (targets != null) plan["targets"] = FilterOutLegacyDemo(targets);
            if (holdings != null) cfg["holdings"] = FilterOutLegacyDemo(holdings);
        }

        static void AddLegacyDemoInfo(IList list, ref int realCount, HashSet<string> present)
        {
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                string c = RecordCode(list[i]);
                if (string.IsNullOrEmpty(c)) continue;
                if (IsLegacyDemoCode(c)) present.Add(c); else realCount++;
            }
        }

        // ---------- parse helpers ----------
        public static Dictionary<string, object> ParseDict(string json)
        {
            object o = ParseAny(json);
            return o as Dictionary<string, object>;
        }

        public static IList ParseList(string json)
        {
            object o = ParseAny(json);
            return o as IList;
        }

        public static object ParseAny(string json)
        {
            try { return Api.Deserialize<object>(json ?? "null"); }
            catch { return null; }
        }

        static Dictionary<string, object> GetDict(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key)) return null;
            return d[key] as Dictionary<string, object>;
        }

        static IList GetList(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key)) return null;
            return d[key] as IList;
        }
    }

    // ======================= 手机同步窗口 =======================
    class QpRadioPill : Control
    {
        readonly Palette P;
        bool checkedValue;
        bool hover;
        public event EventHandler CheckedChanged;

        public QpRadioPill(string text, Palette p, bool value)
        {
            P = p ?? UiTheme.Build(false);
            checkedValue = value;
            Text = text ?? "";
            Font = UiTheme.Px(12.5f, FontStyle.Regular, UiTheme.DpiScale(this));
            ForeColor = P.ink;
            BackColor = P.card;
            Cursor = Cursors.Hand;
            TabStop = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            MouseEnter += delegate { hover = true; Invalidate(); };
            MouseLeave += delegate { hover = false; Invalidate(); };
        }

        public bool Checked
        {
            get { return checkedValue; }
            set
            {
                if (checkedValue == value) return;
                checkedValue = value;
                Invalidate();
                if (value)
                {
                    EventHandler h = CheckedChanged;
                    if (h != null) h(this, EventArgs.Empty);
                }
            }
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (!checkedValue)
            {
                checkedValue = true;
                Invalidate();
                EventHandler h = CheckedChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { e.Handled = true; OnClick(EventArgs.Empty); }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            float k = UiTheme.DpiScale(this);
            RectangleF r = new RectangleF(1f, 1f, Math.Max(1f, Width - 2f), Math.Max(1f, Height - 2f));
            using (GraphicsPath path = DrawKit.RoundRect(r, Math.Min(Height / 2f, 15f * k)))
            {
                Color fill = checkedValue
                    ? UiTheme.Mix(P.card, P.accent, P.dark ? 0.20f : 0.10f)
                    : (hover ? P.soft : P.field);
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, path);
                Color bc = checkedValue ? P.accent : (hover || Focused ? UiTheme.Mix(P.fieldLine, P.accent, 0.45f) : P.fieldLine);
                using (Pen pen = new Pen(bc, (checkedValue ? 1.6f : 1f) * k)) g.DrawPath(pen, path);
            }
            int d = Math.Max(12, (int)Math.Round(14f * k));
            float cx = 13f * k;
            float cy = Height / 2f;
            RectangleF circle = new RectangleF(cx, cy - d / 2f, d, d);
            if (checkedValue)
            {
                using (SolidBrush b = new SolidBrush(P.accent)) g.FillEllipse(b, circle);
                float id = d * 0.42f;
                using (SolidBrush b = new SolidBrush(P.dark ? UiTheme.Hex("#1c1c1e") : Color.White))
                    g.FillEllipse(b, cx + (d - id) / 2f, cy - id / 2f, id, id);
            }
            else
            {
                using (Pen pen = new Pen(P.muted, 1.3f * k)) g.DrawEllipse(pen, circle);
            }
            int tx = (int)Math.Round(cx + d + 8f * k);
            Rectangle tr = new Rectangle(tx, 0, Math.Max(10, Width - tx), Height);
            TextRenderer.DrawText(g, Text, Font, tr, ForeColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    class PhoneSyncForm : DialogBase
    {
        const string DISCOVER_MAGIC = "QPSYNC_DISCOVER_V1";
        const int UDP_PORT = 39527;

        readonly QpText addrBox;
        readonly QpText codeBox;
        readonly QpButton discoverBtn;
        readonly QpButton connectBtn;
        readonly Button applyBtn;
        readonly Button closeBtn;
        readonly Label statusLabel;
        readonly QpText previewBox;
        readonly QpRadioPill radioDesk;
        readonly QpRadioPill radioPhone;
        readonly QpRadioPill modeMerge;
        readonly QpRadioPill modeOverwriteToPhone;
        readonly QpRadioPill modeOverwriteToDesk;
        readonly Label noteLabel;

        Dictionary<string, object> localState;
        Dictionary<string, object> phoneData;
        Dictionary<string, object> baseState;
        QpSyncMergeResult currentMerge;
        string baseUrl = "";
        string code = "";
        bool busy = false;

        public PhoneSyncForm() : this(ConfigStore.Load()) { }

        public PhoneSyncForm(AppConfig cfg) : base("手机同步", 780, 716, cfg)
        {
            SetSubtitle("同一 Wi-Fi 局域网直连 · 仅同步账本、目标、规则与自选");

            Lbl("手机端地址", 24, 20, 88, 36);
            addrBox = new QpText(P, K, "", false, false);
            addrBox.Location = Pt(114, 20);
            addrBox.Size = Sz(400, 36);
            addrBox.Box.MaxLength = 240;
            body.Controls.Add(addrBox);

            discoverBtn = new QpButton("自动发现", P, false, false);
            discoverBtn.Location = Pt(526, 20);
            discoverBtn.Size = Sz(110, 36);
            discoverBtn.Font = BoldFont;
            discoverBtn.Click += delegate { OnDiscover(); };
            body.Controls.Add(discoverBtn);

            Lbl("6 位配对码", 24, 66, 88, 36);
            codeBox = new QpText(P, K, "", false, false);
            codeBox.Location = Pt(114, 66);
            codeBox.Size = Sz(120, 36);
            codeBox.Box.MaxLength = 6;
            codeBox.SetInputFont(UiTheme.Px(14f, FontStyle.Bold, K));
            codeBox.Box.KeyPress += delegate(object s, KeyPressEventArgs e)
            {
                if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)) e.Handled = true;
            };
            body.Controls.Add(codeBox);

            connectBtn = new QpButton("连接并预览差异", P, false, false);
            connectBtn.Location = Pt(248, 66);
            connectBtn.Size = Sz(158, 36);
            connectBtn.Font = BoldFont;
            connectBtn.Click += delegate { OnConnect(); };
            body.Controls.Add(connectBtn);

            Label lHint = new Label();
            lHint.Text = "手机：设置 → 与桌面同步 → 开启";
            lHint.AutoSize = false;
            lHint.Location = Pt(418, 66);
            lHint.Size = Sz(298, 36);
            lHint.TextAlign = ContentAlignment.MiddleLeft;
            lHint.BackColor = P.card;
            lHint.ForeColor = P.muted;
            lHint.Font = SubFont;
            lHint.AutoEllipsis = true;
            body.Controls.Add(lHint);

            QpCardPanel statusPanel = new QpCardPanel(P);
            statusPanel.Radius = 10;
            statusPanel.BackColor = P.page;
            statusPanel.Location = Pt(24, 114);
            statusPanel.Size = Sz(692, 36);
            body.Controls.Add(statusPanel);

            statusLabel = new Label();
            statusLabel.AutoSize = false;
            statusLabel.Location = Pt(12, 4);
            statusLabel.Size = Sz(668, 28);
            statusLabel.BackColor = P.card;
            statusLabel.ForeColor = P.ink2;
            statusLabel.Font = BaseFont;
            statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            statusLabel.AutoEllipsis = true;
            statusLabel.Text = "手机端：设置 → 与桌面同步 → 开启";
            statusPanel.Controls.Add(statusLabel);

            Label pvTitle = Lbl("差异预览（先看再同步）", 24, 162, 360, 24);
            pvTitle.Font = SectionFont;

            previewBox = new QpText(P, K, "", true, false);
            previewBox.Location = Pt(24, 190);
            previewBox.Size = Sz(692, 218);
            previewBox.SetInputFont(UiTheme.Px(12.5f, FontStyle.Regular, K));
            previewBox.Box.ReadOnly = true;
            previewBox.Box.TabStop = false;
            previewBox.Box.BackColor = P.field;
            previewBox.Box.ForeColor = P.ink;
            previewBox.Box.ScrollBars = ScrollBars.Vertical;
            previewBox.Text = "尚未连接。\r\n\r\n1. 手机与电脑连接同一 Wi-Fi。\r\n2. 手机：设置 → 与桌面同步 → 开启，记下 6 位配对码。\r\n3. 点「自动发现」或填手机地址，输入配对码。\r\n4. 选同步方式（默认合并；也可直接覆盖），连接并预览差异后确认同步。\r\n\r\n仅同步：持仓账本、目标权重、操作单规则、自选。不含 API Key 与缓存。";
            body.Controls.Add(previewBox);

            Label modeTitle = Lbl("同步方式（直接覆盖 = 用来源端替换目标端）", 24, 414, 520, 22);
            modeTitle.Font = SectionFont;

            modeMerge = new QpRadioPill("合并同步（推荐）", P, true);
            modeMerge.Location = Pt(24, 440);
            modeMerge.Size = Sz(168, 32);
            modeMerge.CheckedChanged += delegate { modeOverwriteToPhone.Checked = false; modeOverwriteToDesk.Checked = false; UpdatePreview(); };
            body.Controls.Add(modeMerge);

            modeOverwriteToPhone = new QpRadioPill("直接覆盖：桌面 → 手机", P, false);
            modeOverwriteToPhone.Location = Pt(200, 440);
            modeOverwriteToPhone.Size = Sz(206, 32);
            modeOverwriteToPhone.CheckedChanged += delegate { modeMerge.Checked = false; modeOverwriteToDesk.Checked = false; UpdatePreview(); };
            body.Controls.Add(modeOverwriteToPhone);

            modeOverwriteToDesk = new QpRadioPill("直接覆盖：手机 → 桌面", P, false);
            modeOverwriteToDesk.Location = Pt(414, 440);
            modeOverwriteToDesk.Size = Sz(206, 32);
            modeOverwriteToDesk.CheckedChanged += delegate { modeMerge.Checked = false; modeOverwriteToPhone.Checked = false; UpdatePreview(); };
            body.Controls.Add(modeOverwriteToDesk);

            Label cfTitle = Lbl("冲突项处理（仅合并模式生效）", 24, 480, 430, 22);
            cfTitle.Font = SectionFont;

            Label cfNote = new Label();
            cfNote.AutoSize = false;
            cfNote.Location = Pt(456, 480);
            cfNote.Size = Sz(260, 22);
            cfNote.TextAlign = ContentAlignment.MiddleRight;
            cfNote.BackColor = P.card;
            cfNote.ForeColor = P.muted;
            cfNote.Font = SubFont;
            cfNote.AutoEllipsis = true;
            cfNote.Text = "直接覆盖时忽略冲突项";
            body.Controls.Add(cfNote);

            radioDesk = new QpRadioPill("以桌面为准（推荐）", P, true);
            radioDesk.Location = Pt(24, 506);
            radioDesk.Size = Sz(190, 32);
            radioDesk.CheckedChanged += delegate { radioPhone.Checked = false; UpdatePreview(); };
            body.Controls.Add(radioDesk);

            radioPhone = new QpRadioPill("以手机为准", P, false);
            radioPhone.Location = Pt(224, 506);
            radioPhone.Size = Sz(144, 32);
            radioPhone.CheckedChanged += delegate { radioDesk.Checked = false; UpdatePreview(); };
            body.Controls.Add(radioPhone);

            applyBtn = Btn("确认同步（手机 + 桌面）", 0, 0, 218, 36, true);
            applyBtn.Enabled = false;
            applyBtn.Click += delegate { OnApply(); };
            PlaceFooterLeft(applyBtn, 20);

            noteLabel = new Label();
            noteLabel.AutoSize = false;
            noteLabel.Location = new Point(S(252), FooterY + S(1));
            noteLabel.Size = Sz(398, 38);
            noteLabel.BackColor = Color.Transparent;
            noteLabel.ForeColor = P.muted;
            noteLabel.Font = UiTheme.Px(11f, FontStyle.Regular, K);
            noteLabel.TextAlign = ContentAlignment.MiddleLeft;
            noteLabel.Text = "应用前自动备份；仅局域网传输。";
            Controls.Add(noteLabel);

            closeBtn = Btn("关闭", 0, 0, 88, 36, false);
            closeBtn.Click += delegate { Close(); };
            PlaceFooterRight(closeBtn, 20);
            CancelButton = closeBtn;
            AcceptButton = connectBtn;
        }

        void SetBusy(bool b, string msg)
        {
            busy = b;
            discoverBtn.Enabled = !b;
            connectBtn.Enabled = !b;
            applyBtn.Enabled = !b && currentMerge != null;
            closeBtn.Enabled = !b;
            if (msg != null) statusLabel.Text = msg;
            Cursor = b ? Cursors.WaitCursor : Cursors.Default;
        }

        void OnDiscover()
        {
            if (busy) return;
            SetBusy(true, "正在局域网内搜索手机同步服务…");
            Thread t = new Thread(delegate()
            {
                string err = "";
                List<Dictionary<string, object>> found = new List<Dictionary<string, object>>();
                try { found = DiscoverPhones(2600); }
                catch (Exception ex) { err = ex.Message; }
                BeginInvoke((MethodInvoker)delegate
                {
                    if (busy) SetBusy(false, null);
                    if (found.Count == 0)
                    {
                        statusLabel.Text = "未发现手机服务" + (err.Length > 0 ? "：" + err : "，请确认手机已开启同步且同一 Wi-Fi，或手动输入地址");
                        return;
                    }
                    Dictionary<string, object> f = found[0];
                    string host = Convert.ToString(f.ContainsKey("host") ? f["host"] : "");
                    string port = Convert.ToString(f.ContainsKey("port") ? f["port"] : "");
                    addrBox.Text = "http://" + host + ":" + port;
                    statusLabel.Text = "已发现 " + Convert.ToString(f.ContainsKey("name") ? f["name"] : "Android 手机") + "，请输入配对码后连接";
                    codeBox.FocusInput();
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        static List<Dictionary<string, object>> DiscoverPhones(int timeoutMs)
        {
            List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
            byte[] req = Encoding.UTF8.GetBytes(DISCOVER_MAGIC);
            using (UdpClient udp = new UdpClient())
            {
                udp.EnableBroadcast = true;
                udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                udp.Send(req, req.Length, new IPEndPoint(IPAddress.Broadcast, UDP_PORT));
                // 同时向常见网段的广播地址发一次（部分路由器不回环 255.255.255.255）
                try
                {
                    IPAddress[] locals = Dns.GetHostAddresses(Dns.GetHostName());
                    foreach (IPAddress ip in locals)
                    {
                        if (ip.AddressFamily != AddressFamily.InterNetwork) continue;
                        byte[] b = ip.GetAddressBytes();
                        if (b[0] == 127) continue;
                        IPAddress bc = new IPAddress(new byte[] { b[0], b[1], b[2], 255 });
                        udp.Send(req, req.Length, new IPEndPoint(bc, UDP_PORT));
                    }
                }
                catch { }
                DateTime deadline = QpClock.Now.AddMilliseconds(timeoutMs);
                while (QpClock.Now < deadline)
                {
                    int remain = (int)(deadline - QpClock.Now).TotalMilliseconds;
                    if (remain <= 0) break;
                    udp.Client.ReceiveTimeout = Math.Max(120, Math.Min(600, remain));
                    try
                    {
                        IPEndPoint ep = new IPEndPoint(IPAddress.Any, 0);
                        byte[] data = udp.Receive(ref ep);
                        string text = Encoding.UTF8.GetString(data);
                        Dictionary<string, object> d = QpSyncEngine.ParseDict(text);
                        if (d == null) continue;
                        string app = d.ContainsKey("app") ? Convert.ToString(d["app"]) : "";
                        if (app.IndexOf("QuantPivot", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        bool dup = false;
                        foreach (Dictionary<string, object> x in list)
                        {
                            if (Convert.ToString(x["host"]) == Convert.ToString(d["host"]) && Convert.ToString(x["port"]) == Convert.ToString(d["port"])) { dup = true; break; }
                        }
                        if (!dup) list.Add(d);
                    }
                    catch (SocketException) { }
                }
            }
            return list;
        }

        void OnConnect()
        {
            if (busy) return;
            string addr = addrBox.Text.Trim();
            string cd = codeBox.Text.Trim();
            if (addr.Length == 0) { MessageBox.Show(this, "请先点「自动发现」或输入手机屏幕上的地址。", "手机同步", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            if (addr.IndexOf("://") < 0) addr = "http://" + addr;
            addr = addr.TrimEnd('/');
            if (cd.Length != 6 || !IsDigits(cd)) { MessageBox.Show(this, "请输入手机屏幕上的 6 位配对码。", "手机同步", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            baseUrl = addr; code = cd;
            currentMerge = null;
            SetBusy(true, "正在连接手机并读取数据…");
            Thread t = new Thread(delegate()
            {
                string err = ""; Dictionary<string, object> pData = null; Dictionary<string, object> pBase = null; Dictionary<string, object> lState = null; Dictionary<string, object> lBase = null; Dictionary<string, object> useBase = null; string modeNote = "";
                try
                {
                    string resp = HttpGet(baseUrl + "/qp/data?code=" + Uri.EscapeDataString(code), 9000);
                    Dictionary<string, object> root = QpSyncEngine.ParseDict(resp);
                    if (root == null) throw new Exception("手机返回不是有效 JSON");
                    bool ok = false;
                    if (root.ContainsKey("ok")) { try { ok = Convert.ToBoolean(root["ok"]); } catch { ok = false; } }
                    if (!ok) throw new Exception(root.ContainsKey("error") ? Convert.ToString(root["error"]) : "手机端拒绝连接");
                    pData = root.ContainsKey("data") ? root["data"] as Dictionary<string, object> : null;
                    if (pData == null) throw new Exception("手机端没有返回账本数据");
                    pBase = root.ContainsKey("base") ? root["base"] as Dictionary<string, object> : null;
                    lState = QpSyncEngine.LoadDesktopState();
                    lBase = QpSyncEngine.LoadDesktopBase();
                    if (lBase != null && pBase != null && QpSyncEngine.SameCore(lBase, pBase))
                    {
                        useBase = lBase; modeNote = "增量三方合并（已找到上次同步基线）";
                    }
                    else if (lBase != null || pBase != null)
                    {
                        useBase = null; modeNote = "记录级合并（两边基线不一致或缺失，删除无法自动判定）";
                    }
                    else
                    {
                        useBase = null; modeNote = "首次同步（记录级合并：两边新增都保留，同一项不一致按下方冲突策略）";
                    }
                }
                catch (Exception ex) { err = ex.Message; }
                BeginInvoke((MethodInvoker)delegate
                {
                    SetBusy(false, null);
                    if (err.Length > 0)
                    {
                        statusLabel.Text = "连接失败";
                        previewBox.Text = "连接手机失败：\r\n" + err + "\r\n\r\n请检查：\r\n• 手机同步是否仍开启（2 分钟有效）；\r\n• 配对码是否 6 位且正确；\r\n• 两台设备是否在同一 Wi-Fi；\r\n• Windows 防火墙是否允许专用网络。";
                        currentMerge = null;
                        return;
                    }
                    phoneData = pData; localState = lState; baseState = useBase;
                    currentModeNote = modeNote;
                    statusLabel.Text = "已连接手机 · 请检查下方差异预览";
                    UpdatePreview();
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        string currentModeNote = "";

        bool IsOverwrite { get { return !modeMerge.Checked; } }
        bool OverwriteToPhone { get { return !modeOverwriteToDesk.Checked; } }

        void UpdatePreview()
        {
            if (localState == null || phoneData == null) return;
            bool preferDesktop = radioDesk.Checked;
            bool overwrite = IsOverwrite;
            bool toPhone = OverwriteToPhone;
            radioDesk.Enabled = !overwrite;
            radioPhone.Enabled = !overwrite;
            try
            {
                if (overwrite)
                {
                    currentMerge = QpSyncEngine.Overwrite(localState, phoneData, toPhone);
                    previewBox.Text = BuildOverwritePreview(toPhone);
                }
                else
                {
                    currentMerge = QpSyncEngine.Merge(localState, phoneData, baseState, preferDesktop);
                    previewBox.Text = BuildPreview(currentMerge, preferDesktop);
                }
                applyBtn.Enabled = !busy && currentMerge != null;
                applyBtn.Text = overwrite ? "确认覆盖（直接覆盖）" : "确认同步（手机 + 桌面）";
            }
            catch (Exception ex)
            {
                currentMerge = null;
                applyBtn.Enabled = false;
                previewBox.Text = (overwrite ? "覆盖预览失败：" : "合并预览失败：") + ex.Message;
            }
        }

        string BuildOverwritePreview(bool toPhone)
        {
            Dictionary<string, object> source = toPhone ? localState : phoneData;
            Dictionary<string, object> target = toPhone ? phoneData : localState;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("同步方式：直接覆盖（单向，不做合并）");
            sb.AppendLine();
            sb.AppendLine("来源端：" + (toPhone ? "桌面" : "手机") + "  " + CountList(source, "portfolio", "funds") + " 只基金 · " + FlowCount(source) + " 条流水（含期初建仓） · 目标 " + CountList(source, "plan", "targets") + " 条 · 自选 " + CountWatch(source) + " 个");
            sb.AppendLine("目标端：" + (toPhone ? "手机" : "桌面") + "  " + CountList(target, "portfolio", "funds") + " 只基金 · " + FlowCount(target) + " 条流水（含期初建仓） · 目标 " + CountList(target, "plan", "targets") + " 条 · 自选 " + CountWatch(target) + " 个");
            sb.AppendLine();
            sb.AppendLine("覆盖后两侧统一为来源端（" + (toPhone ? "桌面" : "手机") + "）完整数据：" + CountList(source, "portfolio", "funds") + " 只基金 · " + FlowCount(source) + " 条流水（含期初建仓） · 目标 " + CountList(source, "plan", "targets") + " 条 · 自选 " + CountWatch(source) + " 个");
            sb.AppendLine("⚠ 直接覆盖会丢弃目标端当前独有记录（含流水、目标权重、规则、止盈记档与风控历史），不进行逐项合并。");
            sb.AppendLine();
            sb.AppendLine("确认后的执行顺序：");
            sb.AppendLine("① 桌面自动创建本地备份（data\\backups）；");
            sb.AppendLine("② 将来源端完整数据推送给手机，手机先留回滚点再整体应用（本机主题/偏好不变）；");
            sb.AppendLine("③ 桌面写回为同一份来源数据，并记录同步基线。");
            sb.AppendLine("④ 若需撤销，可用桌面自动备份或手机设置里的「撤销最近一次修改」。");
            return sb.ToString();
        }

        // 流水口径：手机端流水页把期初快照/建仓记录与逐笔交易合并展示，桌面同步预览必须同口径计数
        public static int FlowCount(Dictionary<string, object> state)
        {
            return CountList(state, "portfolio", "trades") + CountList(state, "portfolio", "openings");
        }

        static int CountList(Dictionary<string, object> state, string section, string key)
        {
            try
            {
                if (state == null || !state.ContainsKey(section)) return 0;
                Dictionary<string, object> s = state[section] as Dictionary<string, object>;
                if (s == null || !s.ContainsKey(key)) return 0;
                IList l = s[key] as IList;
                return l == null ? 0 : l.Count;
            }
            catch { return 0; }
        }

        static int CountWatch(Dictionary<string, object> state)
        {
            try
            {
                if (state == null || !state.ContainsKey("watchlist")) return 0;
                IList l = state["watchlist"] as IList;
                return l == null ? 0 : l.Count;
            }
            catch { return 0; }
        }

        string BuildPreview(QpSyncMergeResult res, bool preferDesktop)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("合并方式：" + currentModeNote);
            sb.AppendLine();
            sb.AppendLine("桌面端当前：" + CountList(localState, "portfolio", "funds") + " 只基金 · " + FlowCount(localState) + " 条流水（含期初建仓） · 目标 " + CountList(localState, "plan", "targets") + " 条 · 自选 " + CountWatch(localState) + " 个");
            sb.AppendLine("手机端当前：" + CountList(phoneData, "portfolio", "funds") + " 只基金 · " + FlowCount(phoneData) + " 条流水（含期初建仓） · 目标 " + CountList(phoneData, "plan", "targets") + " 条 · 自选 " + CountWatch(phoneData) + " 个");
            sb.AppendLine();
            sb.AppendLine("合并完成后两侧统一为：");
            sb.AppendLine("  " + CountList(res.merged, "portfolio", "funds") + " 只基金 · " + FlowCount(res.merged) + " 条流水（含期初建仓） · 目标 " + CountList(res.merged, "plan", "targets") + " 条 · 自选 " + CountWatch(res.merged) + " 个");
            sb.AppendLine("新增 " + res.added + " 项 · 修改 " + res.changed + " 项 · 删除 " + res.removed + " 项 · 冲突 " + res.conflicts.Count + " 项（当前采用：" + (preferDesktop ? "以桌面为准" : "以手机为准") + "）");
            sb.AppendLine();
            if (res.conflicts.Count == 0)
            {
                sb.AppendLine("未发现冲突项。");
            }
            else
            {
                sb.AppendLine("冲突项（同一项两边内容不同）：");
                int max = Math.Min(24, res.conflicts.Count);
                for (int i = 0; i < max; i++)
                {
                    QpSyncConflict c = res.conflicts[i];
                    sb.AppendLine("• " + c.label + "  [桌面=" + c.desktop + " | 手机=" + c.phone + "] → 采用" + c.chosen);
                }
                if (res.conflicts.Count > max) sb.AppendLine("  …另有 " + (res.conflicts.Count - max) + " 项冲突未展开");
                sb.AppendLine();
                sb.AppendLine("如需换另一边，可切换上方「冲突项处理」单选项，预览会立即重算。");
            }
            sb.AppendLine();
            sb.AppendLine("确认后的执行顺序：");
            sb.AppendLine("① 桌面自动创建本地备份（data\\backups）；");
            sb.AppendLine("② 将合并结果推送给手机，手机先留回滚点并应用（手机本机偏好/主题不变）；");
            sb.AppendLine("③ 桌面写回 config/portfolio/plan/watchlist，并记录同步基线。");
            sb.AppendLine("④ 如手机在这期间超时关闭，会先报错且不改桌面数据，重新在手机开启同步即可。");
            return sb.ToString();
        }

        static bool IsDigits(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            foreach (char c in s) if (c < '0' || c > '9') return false;
            return true;
        }

        void OnApply()
        {
            if (busy || currentMerge == null || phoneData == null) return;
            QpSyncMergeResult res = currentMerge;
            Dictionary<string, object> merged = res.merged;
            bool overwrite = IsOverwrite;
            bool toPhone = OverwriteToPhone;
            string prefer = radioDesk.Checked ? "桌面" : "手机";
            if (overwrite)
            {
                string msg = "⚠ 直接覆盖模式：将用【" + (toPhone ? "桌面" : "手机") + "】当前账本完整覆盖【" + (toPhone ? "手机" : "桌面") + "】。\r\n\r\n目标端独有记录不会保留（不做合并）；桌面会先自动备份，手机端会留可撤销回滚点。\r\n\r\n确定继续吗？";
                if (MessageBox.Show(this, msg, "确认直接覆盖", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
            }
            else
            {
                if (MessageBox.Show(this, "将把合并结果同时写入手机和桌面（冲突 " + res.conflicts.Count + " 项，采用" + prefer + "）。\r\n\r\n桌面会先自动备份；手机端会留可撤销回滚点。继续吗？", "确认同步", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            }
            string url = baseUrl; string cd = code;
            SetBusy(true, overwrite ? "正在覆盖同步：备份桌面 → 推送到手机 → 写回桌面…" : "正在同步：备份桌面 → 推送到手机 → 写回桌面…");
            Thread t = new Thread(delegate()
            {
                string err = ""; string localInfo = ""; string backupInfo = "";
                try
                {
                    int copied = 0;
                    backupInfo = QpBackupService.CreateBackup(out copied);
                    string summary = overwrite
                        ? ("桌面直接覆盖同步 · " + (toPhone ? "桌面→手机" : "手机→桌面") + " · 来源端完整覆盖")
                        : ("桌面同步合并 · 新增" + res.added + " 修改" + res.changed + " 删除" + res.removed + " 冲突" + res.conflicts.Count + "（" + prefer + "）");
                    Dictionary<string, object> body = new Dictionary<string, object>();
                    body["data"] = merged;
                    body["base"] = merged;
                    body["summary"] = summary;
                    string resp = HttpPost(url + "/qp/apply?code=" + Uri.EscapeDataString(cd), Api.Serialize(body), 20000);
                    Dictionary<string, object> rr = QpSyncEngine.ParseDict(resp);
                    bool ok = false;
                    if (rr != null && rr.ContainsKey("ok")) { try { ok = Convert.ToBoolean(rr["ok"]); } catch { ok = false; } }
                    if (!ok) throw new Exception("手机端应用失败：" + (rr != null && rr.ContainsKey("error") ? Convert.ToString(rr["error"]) : "无响应"));
                    localInfo = QpSyncEngine.ApplyDesktopMerged(merged);
                    QpSyncEngine.SaveBase(merged);
                }
                catch (Exception ex) { err = ex.Message; }
                BeginInvoke((MethodInvoker)delegate
                {
                    SetBusy(false, null);
                    if (err.Length > 0)
                    {
                        statusLabel.Text = "同步未完成";
                        MessageBox.Show(this, "同步未完成：\r\n" + err + "\r\n\r\n桌面端账本未被修改（若已在手机应用，请重新开启手机同步再试一次即可对齐）。", "手机同步", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    statusLabel.Text = overwrite ? "覆盖同步完成" : "同步完成";
                    MessageBox.Show(this, (overwrite ? "直接覆盖完成：" : "同步完成：") + "\r\n\r\n手机与桌面已统一（" + localInfo + "）。\r\n桌面备份：" + backupInfo + "\r\n可在手机设置里撤销最近一次修改，或用 data\\backups 回滚。", "手机同步", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    DialogResult = DialogResult.OK;
                    Close();
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        static string HttpGet(string url, int timeoutMs)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.Proxy = null;
            req.KeepAlive = false;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        static string HttpPost(string url, string body, int timeoutMs)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.Proxy = null;
            req.KeepAlive = false;
            req.ContentType = "application/json; charset=utf-8";
            byte[] data = Encoding.UTF8.GetBytes(body ?? "");
            req.ContentLength = data.Length;
            using (Stream s = req.GetRequestStream()) s.Write(data, 0, data.Length);
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }
    }
}
