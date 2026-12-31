using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace QuantPivot
{
    class DialogBase : Form
    {
        protected Palette P;
        protected float K;
        protected Font BaseFont;
        protected Font BoldFont;
        protected Font TitleFont;
        protected Font SubFont;
        protected Font SectionFont;
        protected Panel head;
        protected QpCardPanel body;
        readonly Label headTitle;
        readonly Label headSub;

        protected int S(int logical) { return UiTheme.S(logical, K); }
        protected Point Pt(int x, int y) { return new Point(S(x), S(y)); }
        protected Size Sz(int w, int h) { return new Size(S(w), S(h)); }
        protected void SetLogicalClientSize(int w, int h) { ResizeDialog(w, h); }
        protected int FooterY { get { return ClientSize.Height - S(52); } }

        public DialogBase(string title, int w, int h, AppConfig cfg)
        {
            P = UiTheme.Resolve(cfg);
            K = UiTheme.DpiScale(this);
            Text = title ?? "";
            BaseFont = UiTheme.Px(13f, FontStyle.Regular, K);
            BoldFont = UiTheme.Px(13f, FontStyle.Bold, K);
            TitleFont = UiTheme.Px(17f, FontStyle.Bold, K);
            SubFont = UiTheme.Px(11.5f, FontStyle.Regular, K);
            SectionFont = UiTheme.Px(12.5f, FontStyle.Bold, K);
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = P.page;
            ForeColor = P.ink;
            Font = BaseFont;
            DoubleBuffered = true;
            ClientSize = Sz(w, h);

            head = new Panel();
            head.BackColor = P.card;
            head.Location = Pt(0, 0);
            head.Size = Sz(w, 72);
            head.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics hg = e.Graphics;
                hg.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (System.Drawing.Drawing2D.LinearGradientBrush hb = new System.Drawing.Drawing2D.LinearGradientBrush(
                    new Rectangle(0, 0, Math.Max(2, head.Width), Math.Max(2, head.Height)),
                    P.card, P.dark ? UiTheme.Mix(P.card, P.accent, 0.04f) : UiTheme.Mix(P.card, P.accent, 0.02f), System.Drawing.Drawing2D.LinearGradientMode.Vertical))
                    hg.FillRectangle(hb, 0, 0, head.Width, head.Height);
                using (System.Drawing.Drawing2D.LinearGradientBrush tb = new System.Drawing.Drawing2D.LinearGradientBrush(
                    new Rectangle(0, 0, Math.Max(2, head.Width), 4),
                    Color.FromArgb(235, P.accent), Color.FromArgb(0, P.accent2), System.Drawing.Drawing2D.LinearGradientMode.Horizontal))
                    hg.FillRectangle(tb, 0, 0, head.Width, Math.Max(2, (int)(2.4f * K)));
                using (System.Drawing.Drawing2D.LinearGradientBrush hr = new System.Drawing.Drawing2D.LinearGradientBrush(
                    new Rectangle(0, 0, Math.Max(2, head.Width), 2), Color.FromArgb(P.dark ? 60 : 200, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), System.Drawing.Drawing2D.LinearGradientMode.Horizontal))
                    hg.FillRectangle(hr, 0, Math.Max(0, head.Height - 2), head.Width, 1);
                using (Pen pen = new Pen(P.line, 1f))
                    hg.DrawLine(pen, 0, head.Height - 1, head.Width, head.Height - 1);
            };
            Controls.Add(head);

            headTitle = new Label();
            headTitle.Text = title ?? "";
            headTitle.Font = TitleFont;
            headTitle.ForeColor = P.ink;
            headTitle.BackColor = P.card;
            headTitle.AutoSize = false;
            headTitle.TextAlign = ContentAlignment.MiddleLeft;
            headTitle.AutoEllipsis = true;
            headTitle.Location = Pt(24, 10);
            headTitle.Size = Sz(w - 48, 34);
            headTitle.Name = "dlgTitle";
            head.Controls.Add(headTitle);

            headSub = new Label();
            headSub.Text = "";
            headSub.Font = SubFont;
            headSub.ForeColor = P.muted;
            headSub.BackColor = P.card;
            headSub.AutoSize = false;
            headSub.TextAlign = ContentAlignment.MiddleLeft;
            headSub.AutoEllipsis = true;
            headSub.Location = Pt(24, 43);
            headSub.Size = Sz(w - 48, 22);
            headSub.Name = "dlgSub";
            head.Controls.Add(headSub);

            body = new QpCardPanel(P);
            body.Radius = 18;
            body.BackColor = P.page;
            body.Location = Pt(20, 88);
            body.Size = Sz(w - 40, Math.Max(40, h - 178));
            Controls.Add(body);

            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            DrawKit.Ambient(g, P, Math.Max(2, ClientSize.Width), Math.Max(2, ClientSize.Height));
            int fy = ClientSize.Height - S(76);
            // frosted footer tray: same family as cards, opaque so child buttons stay crisp
            using (System.Drawing.Drawing2D.LinearGradientBrush fb = new System.Drawing.Drawing2D.LinearGradientBrush(
                new RectangleF(0, fy, Math.Max(2, ClientSize.Width), Math.Max(2, S(76))),
                P.dark ? UiTheme.Mix(P.card, P.accent, 0.03f) : UiTheme.Mix(P.card, P.accent, 0.025f), P.card,
                System.Drawing.Drawing2D.LinearGradientMode.Vertical))
                g.FillRectangle(fb, 0, fy, ClientSize.Width, S(76));
            using (Pen rim = new Pen(Color.FromArgb(P.dark ? 40 : 170, 255, 255, 255), 1f))
                g.DrawLine(rim, 0, fy + 1, ClientSize.Width, fy + 1);
            using (Pen pen = new Pen(P.line, 1f)) g.DrawLine(pen, 0, fy, ClientSize.Width, fy);
        }

        protected void SetSubtitle(string text)
        {
            headSub.Text = text ?? "";
        }

        protected void ResizeDialog(int w, int h)
        {
            ClientSize = Sz(w, h);
            head.Size = Sz(w, 72);
            headTitle.Width = S(w - 48);
            headSub.Width = S(w - 48);
            body.Size = Sz(w - 40, Math.Max(40, h - 178));
            Invalidate();
        }

        protected void PlaceFooterRight(Button b, int rightMargin)
        {
            b.Location = new Point(ClientSize.Width - S(rightMargin) - b.Width, FooterY);
        }

        protected void PlaceFooterLeft(Button b, int leftMargin)
        {
            b.Location = new Point(S(leftMargin), FooterY);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UiTheme.ApplyTitleBar(this, P.dark);
        }

        protected Label Lbl(string text, int x, int y, int w, int h)
        {
            Label l = new Label();
            l.Text = text; l.AutoSize = false;
            l.Location = Pt(x, y); l.Size = Sz(w, h);
            l.TextAlign = ContentAlignment.MiddleLeft;
            l.ForeColor = P.ink; l.BackColor = P.card;
            l.Font = BaseFont;
            body.Controls.Add(l);
            return l;
        }

        protected Label LblMuted(string text, int x, int y, int w, int h)
        {
            Label l = Lbl(text, x, y, w, h);
            l.ForeColor = P.muted;
            return l;
        }

        protected Label Section(string text, int x, int y, int w)
        {
            Label l = Lbl(text, x, y, w, 26);
            l.Font = SectionFont;
            return l;
        }

        protected QpText Tb(int x, int y, int w, string text, bool multiline)
        {
            QpText t = new QpText(P, K, text ?? "", multiline, false);
            t.Location = Pt(x, y);
            t.Size = Sz(w, multiline ? 96 : 34);
            body.Controls.Add(t);
            return t;
        }

        protected QpNumBox Num(int x, int y, int w, decimal min, decimal max, decimal val, int decimals)
        {
            QpNumBox n = new QpNumBox(P, K, min, max, val, decimals);
            n.Location = Pt(x, y); n.Size = Sz(w, 34);
            body.Controls.Add(n);
            return n;
        }

        protected QpDateBox DatePicker(int x, int y, int w, string date)
        {
            DateTime dt;
            if (!DateTime.TryParse(date, out dt)) dt = DateTime.Today;
            QpDateBox d = new QpDateBox(P, K, dt);
            d.Location = Pt(x, y); d.Size = Sz(w, 34);
            body.Controls.Add(d);
            return d;
        }

        protected QpCombo Combo(int x, int y, int w, string[] items, int select)
        {
            QpCombo c = new QpCombo(P, K);
            c.Location = Pt(x, y); c.Size = Sz(w, 34);
            c.SetItems(items, select);
            body.Controls.Add(c);
            return c;
        }

        protected QpCheck Check(string text, int x, int y, int w, bool value)
        {
            QpCheck c = new QpCheck(P, K, text, value);
            c.Location = Pt(x, y); c.Size = Sz(w, 30);
            body.Controls.Add(c);
            return c;
        }

        protected QpCardPanel Frame(int x, int y, int w, int h)
        {
            QpCardPanel panel = new QpCardPanel(P);
            panel.Radius = 10;
            panel.StrongBorder = true;
            panel.BackColor = P.card;
            panel.Location = Pt(x, y);
            panel.Size = Sz(w, h);
            body.Controls.Add(panel);
            return panel;
        }

        protected Button Btn(string text, int x, int y, int w, int h, bool primary)
        {
            QpButton b = new QpButton(text, P, primary, false);
            b.Location = Pt(x, y); b.Size = Sz(w, h);
            b.UseVisualStyleBackColor = false;
            b.Font = BoldFont;
            Controls.Add(b);
            return b;
        }

        protected Button DangerBtn(string text, int x, int y, int w, int h)
        {
            QpButton b = new QpButton(text, P, false, true);
            b.Location = Pt(x, y); b.Size = Sz(w, h);
            b.UseVisualStyleBackColor = false;
            b.Font = BoldFont;
            Controls.Add(b);
            return b;
        }
    }

    // ======================= Trade add/edit =======================

    class FundTradeDialog : DialogBase
    {
        public TradeRecord Result;
        readonly PortfolioData data;
        readonly string code;
        readonly TradeRecord editing;
        readonly QpCombo typeCombo;
        readonly QpDateBox datePicker;
        readonly QpNumBox amountNum;
        readonly QpNumBox profitNum;
        readonly QpText noteBox;
        readonly Label amountLabel;
        readonly Label profitLabel;
        readonly Label hintLabel;
        readonly Label noteLabel;
        readonly Label errLabel;
        readonly Button saveBtn;
        readonly Button cancelBtn;
        readonly double currentAmount;
        readonly bool editMode;

        static readonly string[] Types = { "buy", "sell", "dividend", "calibrate" };
        static readonly string[] TypeNames = { "买入 / 加仓", "卖出 / 减仓", "分红再投", "校准持仓" };

        static string TradeTitle(string type)
        {
            if (type == "sell") return "卖出 / 减仓";
            if (type == "dividend") return "分红再投";
            if (type == "calibrate") return "校准持仓";
            return "加仓";
        }

        public FundTradeDialog(AppConfig cfg, PortfolioData data, string code, string fundName, string presetType, double presetAmount, TradeRecord editing)
            : base(editing != null ? "编辑交易" : TradeTitle(presetType), 520, 428, cfg)
        {
            this.data = data; this.code = code; this.editing = editing; editMode = editing != null;
            PortfolioState st = PortfolioStore.BuildState(data);
            FundPosition pos = PortfolioStore.GetPosition(st, code);
            currentAmount = pos == null ? 0 : pos.amount;
            double currentProfit = pos == null ? 0 : pos.holdingProfit;
            SetSubtitle(fundName + " · " + code + " · 当前持仓 " + currentAmount.ToString("N2") + " 元");

            Lbl("交易类型", 24, 18, 156, 34);
            int typeIndex = 0;
            string initType = editing != null ? editing.type : presetType;
            for (int i = 0; i < Types.Length; i++) if (Types[i] == initType) typeIndex = i;
            typeCombo = Combo(190, 18, 228, TypeNames, typeIndex);
            typeCombo.SelectedIndexChanged += delegate { ApplyTypeUi(false); };

            Lbl("日期", 24, 58, 156, 34);
            datePicker = DatePicker(190, 58, 180, editing != null ? editing.date : DateTime.Today.ToString("yyyy-MM-dd"));

            amountLabel = Lbl("金额（元）", 24, 98, 156, 34);
            double initAmount = editing != null ? editing.amount : presetAmount;
            if (initAmount < 0) initAmount = 0;
            amountNum = Num(190, 98, 228, 0m, 1000000000m, (decimal)initAmount, 2);

            profitLabel = Lbl("校准后持有收益（元）", 24, 138, 156, 34);
            double initProfit = editing != null ? editing.profit : currentProfit;
            profitNum = Num(190, 138, 228, -100000000m, 1000000000m, (decimal)initProfit, 2);

            noteLabel = Lbl("备注", 24, 138, 156, 34);
            noteBox = Tb(190, 138, 266, editing != null ? editing.note : "", false);

            hintLabel = LblMuted("", 24, 178, 432, 24);
            errLabel = Lbl("", 24, 206, 432, 26);
            errLabel.ForeColor = P.rise; errLabel.Font = BaseFont;

            saveBtn = Btn("保存", 380, 376, 110, 36, true);
            cancelBtn = Btn("取消", 274, 376, 96, 36, false);
            saveBtn.Click += delegate { OnSave(errLabel); };
            cancelBtn.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            AcceptButton = saveBtn; CancelButton = cancelBtn;

            ApplyTypeUi(true);
        }

        string SelectedType()
        {
            int i = typeCombo.SelectedIndex;
            if (i < 0 || i >= Types.Length) return "buy";
            return Types[i];
        }

        void ApplyTypeUi(bool initial)
        {
            string t = SelectedType();
            bool cal = t == "calibrate";
            if (!editMode) Text = TradeTitle(t);
            amountLabel.Text = cal ? "校准后持仓金额（元）" : "金额（元）";
            profitLabel.Visible = cal;
            profitNum.Visible = cal;
            profitLabel.Enabled = cal;
            profitNum.Enabled = cal;
            profitLabel.ForeColor = P.ink;
            if (cal && initial && !editMode)
            {
                amountNum.Value = (decimal)Math.Max(0, Math.Min(1000000000, currentAmount));
                profitNum.Value = (decimal)Math.Max(-100000000, Math.Min(1000000000, BuildStateProfit()));
            }
            if (!cal) profitLabel.Text = "校准后持有收益（元）";
            else profitLabel.Text = "校准后持有收益（元）";

            // 非「校准」时收起持有收益输入，弹窗相应变紧凑
            int noteY = cal ? 178 : 138;
            noteLabel.Location = Pt(24, noteY); noteBox.Location = Pt(190, noteY);
            int hintY = noteY + 40;
            hintLabel.Location = Pt(24, hintY);
            hintLabel.Text = "当前持仓 " + currentAmount.ToString("N2") + " 元";
            errLabel.Location = Pt(24, hintY + 28);
            ResizeDialog(520, cal ? 468 : 428);
            PlaceFooterRight(saveBtn, 20);
            PlaceFooterRight(cancelBtn, 140);
        }

        double BuildStateProfit()
        {
            PortfolioState st = PortfolioStore.BuildState(data);
            FundPosition p = PortfolioStore.GetPosition(st, code);
            return p == null ? 0 : p.holdingProfit;
        }

        void OnSave(Label err)
        {
            string t = SelectedType();
            double amt = (double)amountNum.Value;
            double profit = (double)profitNum.Value;
            string date = datePicker.Value.ToString("yyyy-MM-dd");
            string note = noteBox.Text.Trim();
            if (t != "calibrate" && amt <= 0)
            {
                err.Text = "金额需大于 0。"; return;
            }
            if (t == "sell" && !editMode && amt > currentAmount + 0.005)
            {
                err.Text = "卖出金额不能超过当前持仓 " + currentAmount.ToString("N2") + " 元。"; return;
            }
            TradeRecord rec = editing;
            if (rec == null)
            {
                rec = PortfolioStore.AddTrade(data, code, t, amt, t == "calibrate" ? profit : 0, date, note);
            }
            else
            {
                rec.type = t; rec.amount = amt; rec.profit = t == "calibrate" ? profit : 0;
                rec.date = date; rec.note = note;
            }
            Result = rec;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    // ======================= Trade history =======================

    class TradeHistoryDialog : DialogBase
    {
        readonly PortfolioData data;
        readonly string code;
        readonly Action afterChange;
        readonly QpDataTable list;
        readonly Label emptyLabel;
        readonly Button editBtn;
        readonly Button delBtn;

        public TradeHistoryDialog(AppConfig cfg, PortfolioData data, string code, string fundName, Action afterChange)
            : base("交易记录", 820, 544, cfg)
        {
            this.data = data; this.code = code; this.afterChange = afterChange;
            SetSubtitle(fundName + " · " + code + " · 买入/卖出/分红/校准流水");

            QpCardPanel frame = Frame(16, 16, 748, 300);
            list = new QpDataTable(P, K);
            list.Location = new Point(S(1), S(1)); list.Size = new Size(S(746), S(298));
            list.SetRowHeight(S(34));
            list.RowDoubleClick += delegate { EditSelected(); };
            list.SelectedIndexChanged += delegate { UpdateButtons(); };
            list.Columns.Add(new QpTableColumn("日期", S(112), HorizontalAlignment.Left));
            list.Columns.Add(new QpTableColumn("类型", S(96), HorizontalAlignment.Left));
            list.Columns.Add(new QpTableColumn("金额（元）", S(116), HorizontalAlignment.Right));
            list.Columns.Add(new QpTableColumn("持有收益（元）", S(150), HorizontalAlignment.Right));
            list.Columns.Add(new QpTableColumn("备注", S(270), HorizontalAlignment.Left));
            frame.Controls.Add(list);

            emptyLabel = LblMuted("暂无交易记录", 20, 326, 400, 24);

            editBtn = Btn("编辑选中", 0, 0, 104, 36, false);
            delBtn = DangerBtn("删除选中", 0, 0, 104, 36);
            Button close = Btn("关闭", 0, 0, 96, 36, true);
            editBtn.Click += delegate { EditSelected(); };
            delBtn.Click += delegate { DeleteSelected(); };
            close.Click += delegate { DialogResult = DialogResult.OK; Close(); };
            CancelButton = close;
            PlaceFooterLeft(editBtn, 24);
            PlaceFooterLeft(delBtn, 138);
            PlaceFooterRight(close, 20);
            RefreshList();
        }

        void UpdateButtons()
        {
            bool has = list.SelectedIndex >= 0;
            editBtn.Enabled = has;
            delBtn.Enabled = has;
        }

        static string TypeName(string type)
        {
            if (type == "buy") return "买入/加仓";
            if (type == "sell") return "卖出/减仓";
            if (type == "dividend") return "分红再投";
            if (type == "calibrate") return "校准持仓";
            return type ?? "";
        }

        void RefreshList()
        {
            list.Rows.Clear();
            list.SelectedIndex = -1;
            List<TradeRecord> rows = new List<TradeRecord>();
            foreach (TradeRecord t in data.trades)
                if (t != null && t.code == code) rows.Add(t);
            rows.Sort(delegate(TradeRecord a, TradeRecord b)
            {
                int c = string.CompareOrdinal(b.date ?? "", a.date ?? "");
                if (c != 0) return c;
                return b.createdAt.CompareTo(a.createdAt);
            });
            foreach (TradeRecord t in rows)
            {
                QpTableRow row = new QpTableRow();
                row.Cells = new string[] {
                    t.date ?? "", TypeName(t.type), t.amount.ToString("N2"),
                    t.type == "calibrate" ? t.profit.ToString("N2") : "—", t.note ?? ""
                };
                row.Tag = t.id;
                list.Rows.Add(row);
            }
            list.UpdateScrollSize();
            list.Invalidate();
            emptyLabel.Visible = rows.Count == 0;
            UpdateButtons();
        }

        TradeRecord SelectedTrade()
        {
            int idx = list.SelectedIndex;
            if (idx < 0 || idx >= list.Rows.Count) return null;
            string id = Convert.ToString(list.Rows[idx].Tag);
            return PortfolioStore.FindTrade(data, id);
        }

        void EditSelected()
        {
            TradeRecord t = SelectedTrade();
            if (t == null) return;
            PortfolioFund f = PortfolioStore.FindFund(data, code);
            FundTradeDialog dlg = new FundTradeDialog(ConfigStore.Load(), data, code, f == null ? code : f.name, t.type, t.amount, t);
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                if (afterChange != null) afterChange();
                RefreshList();
            }
        }

        void DeleteSelected()
        {
            TradeRecord t = SelectedTrade();
            if (t == null) return;
            if (!ConfirmDialog.Ask(this, ConfigStore.Load(), "删除交易记录", "删除这条交易记录？\n持仓将按剩余流水重新计算。", "删除", true)) return;
            data.trades.Remove(t);
            if (afterChange != null) afterChange();
            RefreshList();
        }
    }

    // ======================= plan revision history (v3.1) =======================

    class PlanHistoryDialog : DialogBase
    {
        readonly List<QpLedgerRecord> records = new List<QpLedgerRecord>();
        readonly QpDataTable list;
        readonly Label emptyLabel;
        readonly Label detail;

        public PlanHistoryDialog(AppConfig cfg)
            : base("操作单修订历史", 860, 660, cfg)
        {
            SetSubtitle("操作单修订账本 · 仅追加 · 记录每次重算、确认与已提交快照");
            records = QpPlanLedger.LoadRecords();
            records.Reverse();

            QpCardPanel frame = Frame(16, 16, 828, 214);
            list = new QpDataTable(P, K);
            list.Location = new Point(S(1), S(1)); list.Size = new Size(S(826), S(212));
            list.SetRowHeight(S(34));
            list.SelectedIndexChanged += delegate { UpdateDetail(); };
            list.Columns.Add(new QpTableColumn("日期", S(112), HorizontalAlignment.Left));
            list.Columns.Add(new QpTableColumn("修订", S(60), HorizontalAlignment.Left));
            list.Columns.Add(new QpTableColumn("生成", S(92), HorizontalAlignment.Left));
            list.Columns.Add(new QpTableColumn("档位", S(64), HorizontalAlignment.Left));
            list.Columns.Add(new QpTableColumn("数据", S(74), HorizontalAlignment.Left));
            list.Columns.Add(new QpTableColumn("执行", S(190), HorizontalAlignment.Left));
            list.Columns.Add(new QpTableColumn("预算(元)", S(92), HorizontalAlignment.Right));
            list.Columns.Add(new QpTableColumn("动作", S(142), HorizontalAlignment.Left));
            frame.Controls.Add(list);

            emptyLabel = LblMuted("暂无修订记录：在「操作」页生成操作单后会自动写入账本。", 32, 112, 780, 26);
            emptyLabel.Visible = records.Count == 0;

            QpCardPanel detailFrame = Frame(16, 242, 828, 224);
            detail = new Label();
            detail.AutoSize = false;
            detail.Location = Pt(12, 10);
            detail.Size = Sz(804, 204);
            detail.BackColor = P.card;
            detail.ForeColor = P.ink2;
            detail.Font = BaseFont;
            detail.TextAlign = ContentAlignment.TopLeft;
            detail.Text = "选择一条修订查看详情";
            detailFrame.Controls.Add(detail);

            Button openDir = Btn("打开账本目录", 0, 0, 116, 36, false);
            Button close = Btn("关闭", 0, 0, 96, 36, true);
            openDir.Click += delegate
            {
                try
                {
                    Directory.CreateDirectory(QpPlanLedger.LedgerDir);
                    System.Diagnostics.Process.Start("explorer.exe", "\"" + QpPlanLedger.LedgerDir + "\"");
                }
                catch { }
            };
            close.Click += delegate { DialogResult = DialogResult.OK; Close(); };
            CancelButton = close;
            PlaceFooterLeft(openDir, 24);
            PlaceFooterRight(close, 20);
            RefreshList();
        }

        void RefreshList()
        {
            list.Rows.Clear();
            list.SelectedIndex = -1;
            foreach (QpLedgerRecord rec in records)
            {
                int ok = 0, pre = 0, locked = 0, blocked = rec.blockedOrders == null ? 0 : rec.blockedOrders.Count;
                if (rec.orders != null)
                {
                    foreach (PlanOrder o in rec.orders)
                    {
                        if (o == null) continue;
                        if (o.status == "ok") ok++;
                        else if (o.status == "preschedule") pre++;
                        else if (o.status == "locked") locked++;
                    }
                }
                QpTableRow row = new QpTableRow();
                string gen = rec.generatedAt ?? "";
                if (gen.Length >= 19) gen = gen.Substring(11, 8);
                string act = string.IsNullOrEmpty(rec.action) ? (string.IsNullOrEmpty(rec.noTradeReason) ? "—" : rec.noTradeReason) : rec.action;
                if (!string.IsNullOrEmpty(rec.submittedAt)) act = "已提交 · " + act;
                row.Cells = new string[] {
                    rec.date ?? "", "r" + rec.revision.ToString(CultureInfo.InvariantCulture), gen,
                    string.IsNullOrEmpty(rec.band) ? "—" : rec.band,
                    string.IsNullOrEmpty(rec.dataStatus) ? "—" : rec.dataStatus,
                    "可执行" + ok + " · 预排" + pre + (locked > 0 ? " · 冻" + locked : "") + (blocked > 0 ? " · 阻" + blocked : ""),
                    rec.buyBudget.ToString("N2", CultureInfo.InvariantCulture),
                    act
                };
                row.Tag = rec;
                list.Rows.Add(row);
            }
            list.UpdateScrollSize();
            list.Invalidate();
            if (list.Rows.Count > 0) list.SelectedIndex = 0;
            UpdateDetail();
        }

        void UpdateDetail()
        {
            int idx = list.SelectedIndex;
            if (idx < 0 || idx >= list.Rows.Count)
            {
                detail.Text = "选择一条修订查看详情";
                return;
            }
            QpLedgerRecord rec = list.Rows[idx].Tag as QpLedgerRecord;
            if (rec == null) { detail.Text = "选择一条修订查看详情"; return; }
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(rec.date + " · 修订 r" + rec.revision.ToString(CultureInfo.InvariantCulture)
                + " · 生成 " + (rec.generatedAt ?? "—") + " · 落账 " + (rec.savedAt ?? "—"));
            sb.AppendLine("档位 " + (string.IsNullOrEmpty(rec.band) ? "—" : rec.band)
                + " · 目标权益 " + (rec.targetRatio * 100).ToString("F0", CultureInfo.InvariantCulture) + "%"
                + " · 预算 ¥" + rec.buyBudget.ToString("N2", CultureInfo.InvariantCulture)
                + " · 数据 " + (string.IsNullOrEmpty(rec.dataStatus) ? "—" : rec.dataStatus)
                + " · " + (string.IsNullOrEmpty(rec.windowStatus) ? "—" : rec.windowStatus));
            if (rec.orders != null && rec.orders.Count > 0)
            {
                sb.Append("计划单：");
                int shown = 0;
                foreach (PlanOrder o in rec.orders)
                {
                    if (o == null) continue;
                    if (shown >= 4) { sb.Append("；…"); break; }
                    if (shown > 0) sb.Append("；");
                    string stt = o.status == "ok" ? "可执行" : (o.status == "preschedule" ? "预排" : (o.status == "locked" ? "冻结" : (o.status == "review" ? "复核" : (string.IsNullOrEmpty(o.status) ? "—" : o.status))));
                    sb.Append((o.side == "sell" ? "卖" : "买") + " " + o.code + " ¥" + o.amount.ToString("N2", CultureInfo.InvariantCulture) + "（" + stt + "）");
                    shown++;
                }
                sb.AppendLine();
            }
            if (rec.blockedOrders != null && rec.blockedOrders.Count > 0)
            {
                sb.Append("未通过：");
                int shown = 0;
                foreach (PlanOrder o in rec.blockedOrders)
                {
                    if (o == null) continue;
                    if (shown >= 2) { sb.Append("；…"); break; }
                    if (shown > 0) sb.Append("；");
                    string gate = string.IsNullOrEmpty(o.gate) ? "" : "[" + o.gate + "] ";
                    sb.Append(o.code + " " + gate + (string.IsNullOrEmpty(o.blockReason) ? o.reason : o.blockReason));
                    shown++;
                }
                sb.AppendLine();
            }
            if (!string.IsNullOrEmpty(rec.noTradeReason)) sb.AppendLine("不交易原因：" + rec.noTradeReason);
            if (!string.IsNullOrEmpty(rec.submittedAt)) sb.AppendLine("已提交标记：" + rec.submittedAt);
            if (rec.notices != null && rec.notices.Count > 0)
            {
                sb.Append("提示：");
                int shown = 0;
                foreach (string n in rec.notices)
                {
                    if (string.IsNullOrEmpty(n)) continue;
                    if (shown >= 2) { sb.Append("；…"); break; }
                    if (shown > 0) sb.Append("；");
                    sb.Append(n);
                    shown++;
                }
            }
            detail.Text = sb.ToString().TrimEnd();
        }
    }

    // ======================= Add fund =======================

    class FundAddDialog : DialogBase
    {
        readonly PortfolioData data;
        readonly Action afterAdded;
        readonly QpText searchBox;
        readonly QpListBox resultList;
        readonly Label selectedLabel;
        readonly QpText groupBox;
        readonly Label listHint;
        readonly QpNumBox amountNum, profitNum, yestNum;
        readonly QpDateBox datePicker;
        readonly Label errLabel;
        readonly List<SearchItem> results = new List<SearchItem>();
        SearchItem presetItem;

        class Wrap
        {
            public SearchItem Item;
            public override string ToString()
            {
                return Item.name + "   " + Item.code + "   · " + Item.typeLabel;
            }
        }

        public FundAddDialog(AppConfig cfg, PortfolioData data, Action afterAdded)
            : this(cfg, data, null, afterAdded)
        {
        }

        public FundAddDialog(AppConfig cfg, PortfolioData data, SearchItem preselect, Action afterAdded)
            : base("添加持仓基金", 640, 654, cfg)
        {
            this.data = data; this.afterAdded = afterAdded;
            presetItem = preselect;
            SetSubtitle("搜索场外基金或 ETF，填写初始持仓与基准日期");

            searchBox = Tb(20, 18, 458, "", false);
            QpButton searchBtn = new QpButton("搜索", P, false, false);
            searchBtn.Location = Pt(488, 18); searchBtn.Size = Sz(92, 34);
            searchBtn.Font = BoldFont;
            searchBtn.Click += delegate { DoSearch(); };
            body.Controls.Add(searchBtn);
            searchBox.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; DoSearch(); } };

            LblMuted("支持场外基金、ETF（输入代码或名称）", 20, 58, 560, 22);
            QpCardPanel frame = Frame(20, 84, 560, 160);
            resultList = new QpListBox(P, K);
            resultList.Location = new Point(S(1), S(1)); resultList.Size = new Size(S(558), S(158));
            resultList.SelectedIndexChanged += delegate { UpdateSelected(); };
            frame.Controls.Add(resultList);
            listHint = LblMuted("输入基金名称或代码后点击搜索", 40, 150, 360, 24);
            listHint.BringToFront();

            selectedLabel = Lbl("已选：未选择", 20, 254, 560, 26);
            selectedLabel.ForeColor = P.ink2;
            selectedLabel.Font = BoldFont;

            Section("初始持仓信息", 20, 288, 300);

            Lbl("分组", 20, 318, 80, 34);
            groupBox = Tb(104, 318, 168, "其他", false);
            Lbl("初始金额", 312, 318, 84, 34);
            amountNum = Num(400, 318, 180, 0m, 1000000000m, 0m, 2);

            Lbl("持有收益", 20, 358, 80, 34);
            profitNum = Num(104, 358, 168, -100000000m, 1000000000m, 0m, 2);
            Lbl("昨日收益", 312, 358, 84, 34);
            yestNum = Num(400, 358, 180, -100000000m, 1000000000m, 0m, 2);

            Lbl("基准日期", 20, 398, 80, 34);
            datePicker = DatePicker(104, 398, 168, DateTime.Today.ToString("yyyy-MM-dd"));
            LblMuted("基金按重仓股穿透估算；\r\nETF 按场内实时涨跌估算。", 312, 394, 268, 44);

            errLabel = Lbl("", 20, 442, 560, 26);
            errLabel.ForeColor = P.rise;

            Button ok = Btn("添加持仓", 0, 0, 120, 36, true);
            Button cancel = Btn("取消", 0, 0, 96, 36, false);
            ok.Click += delegate { OnAdd(); };
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            AcceptButton = ok; CancelButton = cancel;
            PlaceFooterRight(ok, 20);
            PlaceFooterRight(cancel, 150);
            if (preselect != null)
            {
                searchBox.Text = preselect.name;
                results.Add(preselect);
                Wrap w = new Wrap(); w.Item = preselect;
                resultList.Items.Add(w);
                resultList.SelectedIndex = 0;
                listHint.Visible = false;
            }
        }

        void DoSearch()
        {
            string q = searchBox.Text.Trim();
            if (q.Length == 0) { errLabel.Text = "请输入基金名称或代码。"; return; }
            errLabel.Text = "";
            presetItem = null;
            Cursor = Cursors.WaitCursor;
            List<SearchItem> all = MarketQuoteService.Search(q);
            Cursor = Cursors.Default;
            results.Clear();
            resultList.Items.Clear();
            foreach (SearchItem si in all)
            {
                if (si.kind != "fund" && si.kind != "etf") continue;
                results.Add(si);
                Wrap w = new Wrap(); w.Item = si;
                resultList.Items.Add(w);
            }
            if (results.Count == 0)
            {
                selectedLabel.Text = "已选：未选择";
                errLabel.Text = "未找到场外基金或 ETF（仅支持这两类加入持仓）。";
                listHint.Text = "未找到匹配的基金或 ETF";
                listHint.Visible = true;
            }
            else
            {
                listHint.Visible = false;
                resultList.SelectedIndex = 0;
            }
        }

        void UpdateSelected()
        {
            Wrap w = resultList.SelectedItem as Wrap;
            if (w == null) { selectedLabel.Text = "已选：未选择"; return; }
            selectedLabel.Text = "已选：" + w.Item.name + " · " + w.Item.code + " · " + w.Item.typeLabel;
        }

        SearchItem SelectedItem()
        {
            Wrap w = resultList.SelectedItem as Wrap;
            if (w != null) return w.Item;
            return presetItem;
        }

        void OnAdd()
        {
            SearchItem si = SelectedItem();
            if (si == null) { errLabel.Text = "请先搜索并选择一只基金或 ETF。"; return; }
            double amt = (double)amountNum.Value;
            if (amt <= 0) { errLabel.Text = "初始金额需大于 0；只跟踪行情请到「行情」页加自选。"; return; }
            string date = datePicker.Value.ToString("yyyy-MM-dd");
            double profit = (double)profitNum.Value;
            double yest = (double)yestNum.Value;
            string group = groupBox.Text.Trim();
            if (group.Length == 0) group = "其他";

            PortfolioData pdata = data;
            PortfolioFund existing = PortfolioStore.FindFund(pdata, si.code);
            if (existing != null)
            {
                PortfolioState st0 = PortfolioStore.BuildState(pdata);
                FundPosition pos = PortfolioStore.GetPosition(st0, si.code);
                if (pos != null && pos.amount > 0.005)
                {
                    errLabel.Text = "该基金已在持仓或归档中，请到持仓页加仓/减仓或管理归档。"; return;
                }
                existing.archived = false;
                if (!string.IsNullOrEmpty(group)) existing.group = group;
                if (string.IsNullOrEmpty(existing.name)) existing.name = si.name;
                if (si.kind == "etf" && string.IsNullOrEmpty(existing.etfCode)) { existing.etfCode = si.code; existing.lookthroughCode = si.code; existing.etfName = si.name; }
                if (si.kind == "fund" && string.IsNullOrEmpty(existing.lookthroughCode)) existing.lookthroughCode = si.code;
                PortfolioStore.AddTrade(pdata, si.code, "buy", amt, 0, date, "新增持仓（转入）");
                if (Math.Abs(profit) > 0.0001)
                    PortfolioStore.AddTrade(pdata, si.code, "calibrate", amt, profit, date, "新增时校准持有收益");
            }
            else
            {
                PortfolioStore.EnsureFund(pdata, si.code, si.name, si.kind);
                PortfolioFund f = PortfolioStore.FindFund(pdata, si.code);
                f.group = group;
                f.archived = false;
                if (si.kind == "etf") { f.etfCode = si.code; f.etfName = si.name; f.lookthroughCode = si.code; }
                else { f.lookthroughCode = si.code; }
                PortfolioStore.AddOpening(pdata, si.code, amt, profit, yest, date, "新增持仓");
            }
            PortfolioStore.Save(pdata);
            if (afterAdded != null) afterAdded();
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    // ======================= Edit fund =======================

    class FundEditDialog : DialogBase
    {
        readonly PortfolioData data;
        readonly PortfolioFund fund;
        readonly Action afterChange;
        readonly QpText groupBox, etfBox, etfNameBox, lookBox, indexBox;
        readonly Label errLabel;

        public FundEditDialog(AppConfig cfg, PortfolioData data, PortfolioFund fund, double positionAmount, Action afterChange)
            : base("编辑持仓基金", 680, 428, cfg)
        {
            this.data = data; this.fund = fund; this.afterChange = afterChange;
            SetSubtitle(fund.name + " · " + fund.code + " · 当前持仓 " + positionAmount.ToString("N2") + " 元" + (fund.archived ? " · 已归档" : ""));

            Lbl("分组", 24, 22, 112, 34);
            groupBox = Tb(140, 22, 240, fund.group, false);
            Lbl("ETF 代码", 24, 72, 112, 34);
            etfBox = Tb(140, 72, 188, fund.etfCode, false);
            Lbl("ETF 名称", 352, 72, 88, 34);
            etfNameBox = Tb(448, 72, 168, fund.etfName, false);
            Lbl("穿透代码（F10）", 24, 122, 112, 34);
            lookBox = Tb(140, 122, 188, fund.lookthroughCode, false);
            Lbl("指数名称", 352, 122, 88, 34);
            indexBox = Tb(448, 122, 168, fund.indexName, false);
            LblMuted("ETF 代码留空时：按穿透代码抓取前十大重仓估算。\r\n填写 ETF 代码后：直接按场内价格估算。", 24, 172, 592, 44);

            errLabel = Lbl("", 24, 220, 592, 26);
            errLabel.ForeColor = P.rise;

            Button save = Btn("保存", 0, 0, 110, 36, true);
            save.Click += delegate { OnSave(); };
            Button arch = Btn(fund.archived ? "恢复持仓" : "归档", 0, 0, 104, 36, false);
            arch.Click += delegate { OnArchiveToggle(positionAmount); };
            Button del = DangerBtn("彻底删除", 0, 0, 104, 36);
            del.Click += delegate { OnDelete(); };
            Button close = Btn("关闭", 0, 0, 96, 36, false);
            close.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            AcceptButton = save; CancelButton = close;
            PlaceFooterLeft(arch, 24);
            PlaceFooterLeft(del, 138);
            PlaceFooterRight(save, 20);
            PlaceFooterRight(close, 140);
        }

        void OnSave()
        {
            fund.group = string.IsNullOrEmpty(groupBox.Text.Trim()) ? "其他" : groupBox.Text.Trim();
            fund.etfCode = etfBox.Text.Trim();
            fund.etfName = etfNameBox.Text.Trim();
            fund.lookthroughCode = lookBox.Text.Trim();
            fund.indexName = indexBox.Text.Trim();
            PortfolioStore.Save(data);
            if (afterChange != null) afterChange();
            DialogResult = DialogResult.OK;
            Close();
        }

        void OnArchiveToggle(double positionAmount)
        {
            if (fund.archived)
            {
                if (positionAmount <= 0.005)
                {
                    errLabel.Text = "已清仓基金不能直接恢复；可通过「添加基金」重新买入。"; return;
                }
                fund.archived = false;
            }
            else
            {
                fund.archived = true;
            }
            PortfolioStore.Save(data);
            if (afterChange != null) afterChange();
            DialogResult = DialogResult.OK;
            Close();
        }

        void OnDelete()
        {
            if (!ConfirmDialog.Ask(this, ConfigStore.Load(), "彻底删除基金", "彻底删除 " + fund.name + " 及其全部期初与交易记录？\n此操作不可恢复。", "彻底删除", true)) return;
            string code = fund.code;
            data.funds.Remove(fund);
            data.openings.RemoveAll(delegate(OpeningPosition o) { return o != null && o.code == code; });
            data.trades.RemoveAll(delegate(TradeRecord t) { return t != null && t.code == code; });
            PortfolioStore.Save(data);
            if (afterChange != null) afterChange();
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    // ======================= News / target / refresh =======================

    class NewsDialog : DialogBase
    {
        readonly AppConfig cfg;
        readonly Action afterSave;

        public NewsDialog(AppConfig cfg, Action afterSave)
            : base("数据源与刷新设置", 600, 482, cfg)
        {
            this.cfg = cfg; this.afterSave = afterSave;
            SetSubtitle("消息面偏置、量能目标与刷新频率（仅影响本机展示与提醒）");

            Lbl("消息面偏置", 24, 18, 140, 34);
            QpNumBox bias = Num(170, 18, 120, -15m, 15m, (decimal)cfg.newsBias, 0);
            LblMuted("范围 −15 至 +15，负值偏谨慎", 304, 18, 250, 34);

            Lbl("消息面备注", 24, 64, 140, 34);
            QpText note = Tb(170, 64, 366, cfg.newsNote, true);
            note.Height = S(92);

            Lbl("量能目标（亿）", 24, 176, 150, 34);
            QpNumBox target = Num(190, 176, 130, 1000m, 100000m, (decimal)cfg.targetAmount, 0);
            LblMuted("两市成交额参考阈值", 336, 176, 200, 34);

            Lbl("刷新间隔（秒）", 24, 220, 150, 34);
            QpNumBox refresh = Num(190, 220, 130, 15m, 300m, (decimal)cfg.refreshSec, 0);
            LblMuted("15–300 秒；非交易时段自动低频", 190, 262, 346, 22);

            Button save = Btn("保存", 0, 0, 110, 36, true);
            Button cancel = Btn("取消", 0, 0, 96, 36, false);
            save.Click += delegate
            {
                cfg.newsBias = (int)bias.Value;
                cfg.newsNote = note.Text.Trim();
                cfg.targetAmount = (double)target.Value;
                cfg.refreshSec = (int)refresh.Value;
                ConfigStore.Save(cfg);
                if (afterSave != null) afterSave();
                DialogResult = DialogResult.OK; Close();
            };
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            AcceptButton = save; CancelButton = cancel;
            PlaceFooterRight(save, 20);
            PlaceFooterRight(cancel, 140);
        }
    }

    // ======================= Alert settings =======================

    class AlertDialog : DialogBase
    {
        readonly AppConfig cfg;
        readonly Action afterSave;

        public AlertDialog(AppConfig cfg, Action afterSave)
            : base("提醒规则", 560, 488, cfg)
        {
            this.cfg = cfg; this.afterSave = afterSave;
            SetSubtitle("价格与量能异动时通过托盘气泡和提示音提醒（不自动交易）");

            QpCheck cut = Check("跌破减仓线（上证 < 昨低）", 24, 18, 480, cfg.alertCut);
            QpCheck add = Check("满足加仓条件（上证 > 20日线且量能达标）", 24, 56, 480, cfg.alertAdd);
            QpCheck t1445 = Check("14:45 复核提醒", 24, 94, 480, cfg.alert1445);
            QpCheck band = Check("档位切换提醒", 24, 132, 480, cfg.alertBand);
            QpCheck fund = Check("持仓单只异动提醒", 24, 170, 480, cfg.alertFund);
            QpCheck sound = Check("提示音", 24, 208, 480, cfg.soundEnabled);

            Lbl("异动阈值（%）", 24, 252, 140, 34);
            QpNumBox pct = Num(180, 252, 110, 0.1m, 20m, (decimal)cfg.fundAlertPct, 1);
            LblMuted("单只持仓涨跌幅超过该阈值时提醒", 304, 252, 232, 34);

            Button save = Btn("保存", 0, 0, 110, 36, true);
            Button cancel = Btn("取消", 0, 0, 96, 36, false);
            save.Click += delegate
            {
                cfg.alertCut = cut.Checked; cfg.alertAdd = add.Checked; cfg.alert1445 = t1445.Checked;
                cfg.alertBand = band.Checked; cfg.alertFund = fund.Checked; cfg.soundEnabled = sound.Checked;
                cfg.fundAlertPct = (double)pct.Value;
                ConfigStore.Save(cfg);
                if (afterSave != null) afterSave();
                DialogResult = DialogResult.OK; Close();
            };
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            AcceptButton = save; CancelButton = cancel;
            PlaceFooterRight(save, 20);
            PlaceFooterRight(cancel, 140);
        }
    }

    // ======================= THS key management =======================

    class ThsKeyDialog : DialogBase
    {
        readonly AppConfig cfg;
        readonly Action afterChange;
        readonly QpText keyBox;
        readonly Label status;
        readonly Label source;

        public ThsKeyDialog(AppConfig cfg, Action afterChange)
            : base("同花顺 API Key", 600, 420, cfg)
        {
            this.cfg = cfg; this.afterChange = afterChange;
            SetSubtitle("本机加密保存，仅用于行情、公告等接口调用");
            source = Lbl("", 24, 22, 512, 24);
            source.ForeColor = P.ink2;
            LblMuted("Key 使用 Windows 当前用户加密保存，仅存本机。\r\n粘贴新 Key 后点「保存并测试」；留空则测试现有 Key。", 24, 52, 512, 44);

            Lbl("API Key", 24, 110, 80, 34);
            keyBox = Tb(116, 110, 420, "", false);
            keyBox.UseSystemPasswordChar = true;

            status = LblMuted("状态：" + ThsKeyStore.GetSource(), 24, 158, 512, 58);
            status.Font = BaseFont;

            Button test = Btn("保存并测试", 0, 0, 124, 36, true);
            Button clear = Btn("清除本机 Key", 0, 0, 140, 36, false);
            Button close = Btn("关闭", 0, 0, 96, 36, false);
            test.Click += delegate { DoSaveAndTest(); };
            clear.Click += delegate
            {
                ThsKeyStore.ClearApiKey();
                source.Text = "当前来源：" + ThsKeyStore.GetSource();
                status.ForeColor = P.muted;
                status.Text = "已清除本机保存的 Key。";
                if (afterChange != null) afterChange();
            };
            close.Click += delegate { DialogResult = DialogResult.OK; Close(); };
            CancelButton = close;
            PlaceFooterLeft(clear, 24);
            PlaceFooterRight(test, 20);
            PlaceFooterRight(close, 154);
            source.Text = "当前来源：" + ThsKeyStore.GetSource();
        }

        void DoSaveAndTest()
        {
            string k = keyBox.Text.Trim();
            try
            {
                if (k.Length > 0)
                {
                    ThsKeyStore.SaveApiKey(k);
                    keyBox.Text = "";
                }
            }
            catch (Exception ex)
            {
                status.ForeColor = P.rise;
                status.Text = "保存失败：" + ex.Message;
                return;
            }
            source.Text = "当前来源：" + ThsKeyStore.GetSource();
            string effective = ThsKeyStore.GetApiKey();
            if (effective.Length == 0)
            {
                status.ForeColor = P.rise;
                status.Text = "未配置 Key：请输入 API Key 后保存。";
                return;
            }
            status.ForeColor = P.ink2;
            status.Text = "正在测试连接…";
            Cursor = Cursors.WaitCursor;
            ThsResult r = ThsApi.Get("/api/a-share/calendar/trading-days", effective, 5000);
            Cursor = Cursors.Default;
            if (r.ok)
            {
                status.ForeColor = P.fall;
                status.Text = "连接成功，Key 可用。";
            }
            else
            {
                status.ForeColor = P.rise;
                status.Text = "连接失败（" + r.kind + "）：" + r.message;
            }
            if (afterChange != null) afterChange();
        }
    }

    // ======================= Archived funds manager =======================

    class ArchiveDialog : DialogBase
    {
        readonly PortfolioData data;
        readonly Action afterChange;
        readonly QpListBox list;
        readonly List<PortfolioFund> items = new List<PortfolioFund>();
        readonly Label info;
        readonly Button restoreBtn;
        readonly Button delBtn;

        class Wrap
        {
            public PortfolioFund F;
            public double Amount;
            public bool Archived;
            public override string ToString()
            {
                string tag = Archived ? "已归档" : "已清仓";
                return F.name + "  " + F.code + "  · " + tag + " · " + Amount.ToString("N2") + " 元";
            }
        }

        public ArchiveDialog(AppConfig cfg, PortfolioData data, Action afterChange)
            : base("归档与清仓基金", 660, 550, cfg)
        {
            this.data = data; this.afterChange = afterChange;
            SetSubtitle("清仓后自动从持仓页隐藏；手动归档的持仓可恢复");

            QpCardPanel frame = Frame(20, 18, 580, 300);
            list = new QpListBox(P, K);
            list.Location = new Point(S(1), S(1)); list.Size = new Size(S(578), S(298));
            list.SelectedIndexChanged += delegate { UpdateInfo(); };
            frame.Controls.Add(list);

            info = LblMuted("", 20, 328, 580, 26);
            restoreBtn = Btn("恢复持仓", 0, 0, 110, 36, true);
            delBtn = DangerBtn("彻底删除", 0, 0, 104, 36);
            Button close = Btn("关闭", 0, 0, 96, 36, false);
            restoreBtn.Click += delegate { OnRestore(); };
            delBtn.Click += delegate { OnDelete(); };
            close.Click += delegate { DialogResult = DialogResult.OK; Close(); };
            CancelButton = close;
            PlaceFooterLeft(restoreBtn, 24);
            PlaceFooterLeft(delBtn, 144);
            PlaceFooterRight(close, 20);
            RefreshList();
        }

        void RefreshList()
        {
            list.Items.Clear(); items.Clear();
            PortfolioState st = PortfolioStore.BuildState(data);
            foreach (PortfolioFund f in st.ArchivedFunds)
            {
                FundPosition p = PortfolioStore.GetPosition(st, f.code);
                Wrap w = new Wrap(); w.F = f; w.Amount = p == null ? 0 : p.amount; w.Archived = f.archived;
                items.Add(f);
                list.Items.Add(w);
            }
            UpdateInfo();
        }

        void UpdateInfo()
        {
            Wrap w = list.SelectedItem as Wrap;
            restoreBtn.Enabled = w != null && w.Amount > 0.005;
            delBtn.Enabled = w != null;
            if (w == null) { info.Text = items.Count == 0 ? "暂无归档或清仓基金。" : "选择一项操作。"; return; }
            if (w.Archived && w.Amount > 0.005) info.Text = "可恢复到持仓页继续跟踪。";
            else if (w.Amount <= 0.005) info.Text = "已清仓：可彻底删除，或到「添加基金」重新买入。";
            else info.Text = "选择一项操作。";
        }

        void OnRestore()
        {
            Wrap w = list.SelectedItem as Wrap;
            if (w == null) return;
            if (w.Amount <= 0.005) { info.Text = "已清仓基金没有持仓金额，无法恢复。"; return; }
            w.F.archived = false;
            PortfolioStore.Save(data);
            if (afterChange != null) afterChange();
            RefreshList();
        }

        void OnDelete()
        {
            Wrap w = list.SelectedItem as Wrap;
            if (w == null) return;
            if (!ConfirmDialog.Ask(this, ConfigStore.Load(), "彻底删除基金", "彻底删除 " + w.F.name + " 及其全部期初与交易记录？\n此操作不可恢复。", "彻底删除", true)) return;
            string code = w.F.code;
            data.funds.Remove(w.F);
            data.openings.RemoveAll(delegate(OpeningPosition o) { return o != null && o.code == code; });
            data.trades.RemoveAll(delegate(TradeRecord t) { return t != null && t.code == code; });
            PortfolioStore.Save(data);
            if (afterChange != null) afterChange();
            RefreshList();
        }
    }

    // ======================= Themed confirmation dialog =======================

    class ConfirmDialog : DialogBase
    {
        public ConfirmDialog(AppConfig cfg, string title, string message, string confirmText, bool danger)
            : base(title, 480, 306, cfg)
        {
            string msg = message ?? "";
            int lines = 0;
            foreach (string para in msg.Replace("\r\n", "\n").Split('\n'))
            {
                double units = 0;
                foreach (char ch in para) units += ch > 127 ? 1.0 : 0.56;
                lines += Math.Max(1, (int)Math.Ceiling(units / 26.0));
            }
            int bodyH = Math.Max(128, lines * 24 + 50);
            ResizeDialog(480, bodyH + 178);
            SetSubtitle("请确认后继续，此操作需要你本人同意");

            Label text = Lbl(msg, 24, 22, 392, bodyH - 44);
            text.TextAlign = ContentAlignment.TopLeft;
            text.Font = UiTheme.Px(13f, FontStyle.Regular, K);

            Button ok = danger
                ? DangerBtn(string.IsNullOrEmpty(confirmText) ? "确认" : confirmText, 0, 0, 120, 36)
                : Btn(string.IsNullOrEmpty(confirmText) ? "确认" : confirmText, 0, 0, 120, 36, true);
            Button cancel = Btn("取消", 0, 0, 96, 36, false);
            ok.Click += delegate { DialogResult = DialogResult.OK; Close(); };
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            AcceptButton = ok; CancelButton = cancel;
            PlaceFooterRight(ok, 20);
            PlaceFooterRight(cancel, 150);
        }

        public static bool Ask(IWin32Window owner, AppConfig cfg, string title, string message, string confirmText, bool danger)
        {
            using (ConfirmDialog d = new ConfirmDialog(cfg, title, message, confirmText, danger))
            {
                DialogResult r = owner != null ? d.ShowDialog(owner) : d.ShowDialog();
                return r == DialogResult.OK;
            }
        }
    }
}
