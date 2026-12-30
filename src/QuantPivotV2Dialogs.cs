using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace QuantPivot
{
    class DialogBase : Form
    {
        protected Palette P;
        protected Font BaseFont;
        protected Font BoldFont;

        public DialogBase(string title, int w, int h, AppConfig cfg)
        {
            P = UiTheme.Resolve(cfg);
            Text = title;
            ClientSize = new Size(w, h);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = P.card;
            ForeColor = P.ink;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            BaseFont = new Font(UiTheme.FontName, 9.5f, FontStyle.Regular, GraphicsUnit.Point);
            BoldFont = new Font(UiTheme.FontName, 9.5f, FontStyle.Bold, GraphicsUnit.Point);
            Font = BaseFont;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        }

        protected Label Lbl(string text, int x, int y, int w, int h)
        {
            Label l = new Label();
            l.Text = text; l.AutoSize = false;
            l.Location = new Point(x, y); l.Size = new Size(w, h);
            l.TextAlign = ContentAlignment.MiddleLeft;
            l.ForeColor = P.ink; l.BackColor = P.card;
            l.Font = BaseFont;
            Controls.Add(l);
            return l;
        }

        protected Label LblMuted(string text, int x, int y, int w, int h)
        {
            Label l = Lbl(text, x, y, w, h);
            l.ForeColor = P.muted;
            return l;
        }

        protected Label Title(string text, int x, int y, int w)
        {
            Label l = Lbl(text, x, y, w, 32);
            l.Font = BoldFont;
            return l;
        }

        protected TextBox Tb(int x, int y, int w, string text, bool multiline)
        {
            TextBox t = new TextBox();
            t.Location = new Point(x, y); t.Size = new Size(w, multiline ? 96 : 28);
            t.Multiline = multiline;
            if (multiline) t.ScrollBars = ScrollBars.Vertical;
            t.Text = text ?? "";
            t.BorderStyle = BorderStyle.FixedSingle;
            t.BackColor = P.soft; t.ForeColor = P.ink; t.Font = BaseFont;
            Controls.Add(t);
            return t;
        }

        protected NumericUpDown Num(int x, int y, int w, decimal min, decimal max, decimal val, int decimals)
        {
            NumericUpDown n = new NumericUpDown();
            n.Location = new Point(x, y); n.Size = new Size(w, 28);
            n.Minimum = min; n.Maximum = max; n.DecimalPlaces = decimals;
            n.Increment = decimals > 0 ? 1m : 100m;
            if (val < min) val = min;
            if (val > max) val = max;
            n.Value = val;
            n.BackColor = P.soft; n.ForeColor = P.ink; n.Font = BaseFont;
            Controls.Add(n);
            return n;
        }

        protected DateTimePicker DatePicker(int x, int y, int w, string date)
        {
            DateTimePicker d = new DateTimePicker();
            d.Location = new Point(x, y); d.Size = new Size(w, 28);
            d.Format = DateTimePickerFormat.Custom;
            d.CustomFormat = "yyyy-MM-dd";
            DateTime dt;
            if (!DateTime.TryParse(date, out dt)) dt = DateTime.Today;
            d.Value = dt;
            d.Font = BaseFont;
            Controls.Add(d);
            return d;
        }

        protected ComboBox Combo(int x, int y, int w, string[] items, int select)
        {
            ComboBox c = new ComboBox();
            c.Location = new Point(x, y); c.Size = new Size(w, 28);
            c.DropDownStyle = ComboBoxStyle.DropDownList;
            c.FlatStyle = FlatStyle.Flat;
            c.Items.AddRange(items);
            c.SelectedIndex = Math.Max(0, Math.Min(items.Length - 1, select));
            c.BackColor = P.soft; c.ForeColor = P.ink; c.Font = BaseFont;
            Controls.Add(c);
            return c;
        }

        protected CheckBox Check(string text, int x, int y, int w, bool value)
        {
            CheckBox c = new CheckBox();
            c.Text = text; c.AutoSize = false;
            c.Location = new Point(x, y); c.Size = new Size(w, 26);
            c.Checked = value;
            c.ForeColor = P.ink; c.BackColor = P.card; c.Font = BaseFont;
            Controls.Add(c);
            return c;
        }

        protected Button Btn(string text, int x, int y, int w, int h, bool primary)
        {
            Button b = new Button();
            b.Text = text;
            b.Location = new Point(x, y); b.Size = new Size(w, h);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.UseVisualStyleBackColor = false;
            b.Font = BaseFont;
            if (primary)
            {
                b.BackColor = P.accent; b.ForeColor = Color.White;
                b.FlatAppearance.MouseOverBackColor = UiTheme.Mix(P.accent, Color.Black, 0.12f);
                b.FlatAppearance.MouseDownBackColor = UiTheme.Mix(P.accent, Color.Black, 0.22f);
            }
            else
            {
                b.BackColor = P.soft; b.ForeColor = P.ink;
                b.FlatAppearance.MouseOverBackColor = UiTheme.Mix(P.soft, P.ink, 0.08f);
                b.FlatAppearance.MouseDownBackColor = UiTheme.Mix(P.soft, P.ink, 0.16f);
            }
            Controls.Add(b);
            return b;
        }

        protected Button DangerBtn(string text, int x, int y, int w, int h)
        {
            Button b = Btn(text, x, y, w, h, false);
            b.ForeColor = P.fall;
            b.BackColor = P.fallSoft;
            b.FlatAppearance.MouseOverBackColor = UiTheme.Mix(P.fallSoft, P.fall, 0.15f);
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
        readonly ComboBox typeCombo;
        readonly DateTimePicker datePicker;
        readonly NumericUpDown amountNum;
        readonly NumericUpDown profitNum;
        readonly TextBox noteBox;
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
            : base(editing != null ? "编辑交易" : TradeTitle(presetType), 480, 430, cfg)
        {
            this.data = data; this.code = code; this.editing = editing; editMode = editing != null;
            PortfolioState st = PortfolioStore.BuildState(data);
            FundPosition pos = PortfolioStore.GetPosition(st, code);
            currentAmount = pos == null ? 0 : pos.amount;
            double currentProfit = pos == null ? 0 : pos.holdingProfit;

            Title(fundName + " · " + code, 20, 14, 440);

            Lbl("类型", 20, 62, 70, 28);
            int typeIndex = 0;
            string initType = editing != null ? editing.type : presetType;
            for (int i = 0; i < Types.Length; i++) if (Types[i] == initType) typeIndex = i;
            typeCombo = Combo(96, 62, 200, TypeNames, typeIndex);
            typeCombo.SelectedIndexChanged += delegate { ApplyTypeUi(false); };

            Lbl("日期", 20, 102, 70, 28);
            datePicker = DatePicker(96, 102, 140, editing != null ? editing.date : DateTime.Today.ToString("yyyy-MM-dd"));

            amountLabel = Lbl("金额（元）", 20, 142, 140, 28);
            double initAmount = editing != null ? editing.amount : presetAmount;
            if (initAmount < 0) initAmount = 0;
            amountNum = Num(160, 142, 170, 0m, 1000000000m, (decimal)initAmount, 2);

            profitLabel = Lbl("校准后持有收益（元）", 20, 182, 150, 28);
            double initProfit = editing != null ? editing.profit : currentProfit;
            profitNum = Num(176, 182, 170, -100000000m, 1000000000m, (decimal)initProfit, 2);

            noteLabel = Lbl("备注", 20, 226, 70, 28);
            noteBox = Tb(96, 226, 360, editing != null ? editing.note : "", false);

            hintLabel = LblMuted("当前持仓 " + currentAmount.ToString("N2") + " 元", 20, 270, 440, 22);
            errLabel = Lbl("", 20, 300, 440, 40);
            errLabel.ForeColor = P.rise; errLabel.Font = BaseFont;

            saveBtn = Btn("保存", 250, 366, 96, 34, true);
            cancelBtn = Btn("取消", 360, 366, 96, 34, false);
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
            int noteY = cal ? 226 : 190;
            noteLabel.Location = new Point(20, noteY); noteBox.Location = new Point(96, noteY);
            hintLabel.Location = new Point(20, cal ? 270 : 236);
            errLabel.Location = new Point(20, cal ? 300 : 264);
            int btnY = cal ? 366 : 334;
            saveBtn.Location = new Point(250, btnY); cancelBtn.Location = new Point(360, btnY);
            ClientSize = new Size(480, cal ? 430 : 390);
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
        readonly ListView list;
        readonly Label emptyLabel;
        readonly Button editBtn;
        readonly Button delBtn;

        public TradeHistoryDialog(AppConfig cfg, PortfolioData data, string code, string fundName, Action afterChange)
            : base("交易记录 · " + fundName, 780, 480, cfg)
        {
            this.data = data; this.code = code; this.afterChange = afterChange;
            Title(fundName + " · " + code, 20, 12, 740);

            list = new ListView();
            list.Location = new Point(20, 54); list.Size = new Size(740, 320);
            list.View = View.Details; list.FullRowSelect = true; list.MultiSelect = false;
            list.HideSelection = false;
            list.BorderStyle = BorderStyle.FixedSingle;
            list.BackColor = P.card; list.ForeColor = P.ink; list.Font = BaseFont;
            list.Columns.Add("日期", 112);
            list.Columns.Add("类型", 96);
            list.Columns.Add("金额（元）", 116, HorizontalAlignment.Right);
            list.Columns.Add("持有收益（元）", 150, HorizontalAlignment.Right);
            list.Columns.Add("备注", 240);
            list.DoubleClick += delegate { EditSelected(); };
            list.SelectedIndexChanged += delegate { UpdateButtons(); };
            Controls.Add(list);

            emptyLabel = LblMuted("暂无交易记录", 20, 384, 300, 24);

            editBtn = Btn("编辑选中", 20, 420, 96, 34, false);
            delBtn = DangerBtn("删除选中", 126, 420, 96, 34);
            Button close = Btn("关闭", 624, 420, 100, 34, true);
            editBtn.Click += delegate { EditSelected(); };
            delBtn.Click += delegate { DeleteSelected(); };
            close.Click += delegate { DialogResult = DialogResult.OK; Close(); };
            CancelButton = close;
            RefreshList();
        }

        void UpdateButtons()
        {
            bool has = list.SelectedItems.Count > 0;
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
            list.Items.Clear();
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
                ListViewItem it = new ListViewItem(t.date ?? "");
                it.SubItems.Add(TypeName(t.type));
                it.SubItems.Add(t.amount.ToString("N2"));
                it.SubItems.Add(t.type == "calibrate" ? t.profit.ToString("N2") : "—");
                it.SubItems.Add(t.note ?? "");
                it.Tag = t.id;
                list.Items.Add(it);
            }
            emptyLabel.Visible = rows.Count == 0;
            UpdateButtons();
        }

        TradeRecord SelectedTrade()
        {
            if (list.SelectedItems.Count == 0) return null;
            string id = Convert.ToString(list.SelectedItems[0].Tag);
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
            if (MessageBox.Show(this, "删除这条交易记录？持仓将按剩余流水重新计算。", "枢机", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            data.trades.Remove(t);
            if (afterChange != null) afterChange();
            RefreshList();
        }
    }

    // ======================= Add fund =======================

    class FundAddDialog : DialogBase
    {
        readonly PortfolioData data;
        readonly Action afterAdded;
        readonly TextBox searchBox;
        readonly ListBox resultList;
        readonly Label selectedLabel;
        readonly TextBox groupBox;
        readonly NumericUpDown amountNum, profitNum, yestNum;
        readonly DateTimePicker datePicker;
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
            : base("添加持仓基金", 560, 610, cfg)
        {
            this.data = data; this.afterAdded = afterAdded;
            presetItem = preselect;
            Title("添加持仓基金", 20, 12, 500);

            searchBox = Tb(20, 54, 410, "", false);
            Button searchBtn = Btn("搜索", 440, 54, 96, 28, true);
            searchBtn.Click += delegate { DoSearch(); };
            searchBox.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; DoSearch(); } };

            LblMuted("支持场外基金、ETF（搜索代码或名称）", 20, 86, 500, 24);
            resultList = new ListBox();
            resultList.Location = new Point(20, 114); resultList.Size = new Size(516, 148);
            resultList.BackColor = P.soft; resultList.ForeColor = P.ink; resultList.Font = BaseFont;
            resultList.BorderStyle = BorderStyle.FixedSingle;
            resultList.SelectedIndexChanged += delegate { UpdateSelected(); };
            Controls.Add(resultList);

            selectedLabel = Lbl("已选：未选择", 20, 272, 516, 26);
            selectedLabel.ForeColor = P.accent;

            Lbl("分组", 20, 310, 70, 28);
            groupBox = Tb(96, 310, 180, "其他", false);
            Lbl("初始金额", 20, 348, 104, 28);
            amountNum = Num(130, 348, 150, 0m, 1000000000m, 0m, 2);
            Lbl("持有收益", 20, 386, 104, 28);
            profitNum = Num(130, 386, 150, -100000000m, 1000000000m, 0m, 2);
            Lbl("昨日收益", 20, 424, 104, 28);
            yestNum = Num(130, 424, 150, -100000000m, 1000000000m, 0m, 2);
            Lbl("基准日期", 20, 462, 104, 28);
            datePicker = DatePicker(130, 462, 150, DateTime.Today.ToString("yyyy-MM-dd"));

            LblMuted("基金按重仓股穿透估算；\r\nETF 按场内实时涨跌估算。", 300, 310, 240, 56);
            errLabel = Lbl("", 20, 500, 516, 34);
            errLabel.ForeColor = P.rise;

            Button ok = Btn("添加持仓", 320, 552, 110, 36, true);
            Button cancel = Btn("取消", 440, 552, 96, 36, false);
            ok.Click += delegate { OnAdd(); };
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            AcceptButton = ok; CancelButton = cancel;
            if (preselect != null)
            {
                searchBox.Text = preselect.name;
                selectedLabel.Text = "已选：" + preselect.name + " · " + preselect.code + " · " + preselect.typeLabel;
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
            }
            else
            {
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
        readonly TextBox groupBox, etfBox, etfNameBox, lookBox, indexBox;
        readonly Label errLabel;

        public FundEditDialog(AppConfig cfg, PortfolioData data, PortfolioFund fund, double positionAmount, Action afterChange)
            : base("编辑持仓基金", 600, 396, cfg)
        {
            this.data = data; this.fund = fund; this.afterChange = afterChange;
            Title(fund.name + " · " + fund.code, 20, 12, 560);
            LblMuted("当前持仓 " + positionAmount.ToString("N2") + " 元" + (fund.archived ? " · 已归档" : ""), 20, 44, 560, 22);

            Lbl("分组", 20, 78, 80, 28);
            groupBox = Tb(120, 78, 180, fund.group, false);
            Lbl("ETF 代码", 20, 116, 165, 28);
            etfBox = Tb(190, 116, 140, fund.etfCode, false);
            Lbl("ETF 名称", 340, 116, 92, 28);
            etfNameBox = Tb(438, 116, 140, fund.etfName, false);
            Lbl("穿透代码（F10）", 20, 154, 165, 28);
            lookBox = Tb(190, 154, 140, fund.lookthroughCode, false);
            Lbl("指数名称", 340, 154, 92, 28);
            indexBox = Tb(438, 154, 140, fund.indexName, false);
            LblMuted("ETF 代码为空时按穿透代码抓取前十大重仓估算；\r\nETF 可直接按场内价估算。", 20, 196, 560, 48);

            errLabel = Lbl("", 20, 250, 560, 30);
            errLabel.ForeColor = P.rise;

            Button save = Btn("保存", 20, 336, 90, 36, true);
            save.Click += delegate { OnSave(); };
            Button arch = Btn(fund.archived ? "恢复持仓" : "归档", 120, 336, 96, 36, false);
            arch.Click += delegate { OnArchiveToggle(positionAmount); };
            Button del = DangerBtn("彻底删除", 226, 336, 96, 36);
            del.Click += delegate { OnDelete(); };
            Button close = Btn("关闭", 484, 336, 96, 36, false);
            close.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            AcceptButton = save; CancelButton = close;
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
            if (MessageBox.Show(this, "彻底删除 " + fund.name + " 及其全部期初与交易记录？此操作不可恢复。", "枢机", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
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
            : base("数据源与刷新设置", 560, 470, cfg)
        {
            this.cfg = cfg; this.afterSave = afterSave;
            Title("消息面 · 量能目标 · 刷新", 20, 12, 520);

            Lbl("消息面偏置", 20, 64, 130, 28);
            NumericUpDown bias = Num(170, 64, 120, -15m, 15m, (decimal)cfg.newsBias, 0);
            LblMuted("范围 −15 至 +15", 300, 64, 200, 28);

            Lbl("消息面备注", 20, 104, 130, 28);
            TextBox note = Tb(170, 104, 360, cfg.newsNote, true);
            note.Height = 100;

            Lbl("量能目标（亿）", 20, 226, 170, 28);
            NumericUpDown target = Num(200, 226, 130, 1000m, 100000m, (decimal)cfg.targetAmount, 0);

            Lbl("刷新间隔（秒）", 20, 266, 170, 28);
            NumericUpDown refresh = Num(200, 266, 130, 15m, 300m, (decimal)cfg.refreshSec, 0);
            LblMuted("15–300 秒；非交易时段自动低频", 20, 300, 420, 24);

            Button save = Btn("保存", 334, 410, 96, 36, true);
            Button cancel = Btn("取消", 442, 410, 96, 36, false);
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
        }
    }

    // ======================= Alert settings =======================

    class AlertDialog : DialogBase
    {
        readonly AppConfig cfg;
        readonly Action afterSave;

        public AlertDialog(AppConfig cfg, Action afterSave)
            : base("提醒规则", 500, 430, cfg)
        {
            this.cfg = cfg; this.afterSave = afterSave;
            Title("提醒规则", 20, 12, 440);
            CheckBox cut = Check("跌破减仓线（上证 < 昨低）", 24, 62, 380, cfg.alertCut);
            CheckBox add = Check("满足加仓条件（上证 > 20日线且量能达标）", 24, 98, 420, cfg.alertAdd);
            CheckBox t1445 = Check("14:45 复核提醒", 24, 134, 380, cfg.alert1445);
            CheckBox band = Check("档位切换提醒", 24, 170, 380, cfg.alertBand);
            CheckBox fund = Check("持仓单只异动提醒", 24, 206, 380, cfg.alertFund);
            CheckBox sound = Check("提示音", 24, 242, 380, cfg.soundEnabled);

            Lbl("异动阈值（%）", 24, 288, 140, 28);
            NumericUpDown pct = Num(180, 288, 110, 0.1m, 20m, (decimal)cfg.fundAlertPct, 1);

            Button save = Btn("保存", 274, 364, 96, 36, true);
            Button cancel = Btn("取消", 382, 364, 96, 36, false);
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
        }
    }

    // ======================= THS key management =======================

    class ThsKeyDialog : DialogBase
    {
        readonly AppConfig cfg;
        readonly Action afterChange;
        readonly TextBox keyBox;
        readonly Label status;
        readonly Label source;

        public ThsKeyDialog(AppConfig cfg, Action afterChange)
            : base("同花顺 API Key", 560, 390, cfg)
        {
            this.cfg = cfg; this.afterChange = afterChange;
            Title("同花顺 API Key", 20, 12, 520);
            source = LblMuted("", 20, 46, 520, 22);
            LblMuted("Key 使用 Windows 当前用户加密保存，仅存本机。\r\n粘贴新 Key 后点「保存并测试」；留空则测试现有 Key。", 20, 68, 520, 50);

            keyBox = Tb(20, 124, 520, "", false);
            keyBox.UseSystemPasswordChar = true;

            status = LblMuted("状态：" + ThsKeyStore.GetSource(), 20, 170, 520, 44);
            status.Font = BaseFont;

            Button test = Btn("保存并测试", 20, 250, 120, 36, true);
            Button clear = Btn("清除本机 Key", 150, 250, 120, 36, false);
            Button close = Btn("关闭", 444, 250, 96, 36, false);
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
        readonly ListBox list;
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
            : base("归档与清仓基金", 600, 470, cfg)
        {
            this.data = data; this.afterChange = afterChange;
            Title("归档与清仓基金", 20, 12, 560);
            LblMuted("清仓后会自动从持仓页隐藏；手动归档的持仓可恢复。", 20, 46, 560, 22);

            list = new ListBox();
            list.Location = new Point(20, 78); list.Size = new Size(560, 250);
            list.BackColor = P.soft; list.ForeColor = P.ink; list.Font = BaseFont;
            list.BorderStyle = BorderStyle.FixedSingle;
            list.SelectedIndexChanged += delegate { UpdateInfo(); };
            Controls.Add(list);

            info = LblMuted("", 20, 338, 560, 28);
            restoreBtn = Btn("恢复持仓", 20, 400, 100, 36, true);
            delBtn = DangerBtn("彻底删除", 130, 400, 100, 36);
            Button close = Btn("关闭", 480, 400, 100, 36, false);
            restoreBtn.Click += delegate { OnRestore(); };
            delBtn.Click += delegate { OnDelete(); };
            close.Click += delegate { DialogResult = DialogResult.OK; Close(); };
            CancelButton = close;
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
            if (MessageBox.Show(this, "彻底删除 " + w.F.name + " 及其全部交易记录？", "枢机", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
            string code = w.F.code;
            data.funds.Remove(w.F);
            data.openings.RemoveAll(delegate(OpeningPosition o) { return o != null && o.code == code; });
            data.trades.RemoveAll(delegate(TradeRecord t) { return t != null && t.code == code; });
            PortfolioStore.Save(data);
            if (afterChange != null) afterChange();
            RefreshList();
        }
    }
}
