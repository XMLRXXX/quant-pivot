using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace QuantPivot
{
    // v3.8 模拟盘手动下单弹窗（只写 data\paper，不碰真实账本）
    class PaperTradeDialog : Form
    {
        ComboBox fundBox;
        RadioButton buyRadio, sellRadio;
        TextBox amountBox;
        Label hintLabel;
        public string SelectedCode = "";
        public string SelectedSide = "buy";
        public double Amount = 0;

        public PaperTradeDialog(AppConfig cfg, PortfolioData pf, string side, string presetCode, double presetAmount)
        {
            Text = "模拟盘 · " + (side == "sell" ? "模拟卖出" : "模拟买入");
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            ClientSize = new Size(460, 330);
            BackColor = Color.FromArgb(246, 248, 252);
            Font = new Font("Microsoft YaHei UI", 10f);

            Label title = new Label();
            title.Text = side == "sell" ? "模拟卖出（场外基金）" : "模拟买入（场外基金）";
            title.Font = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold);
            title.ForeColor = Color.FromArgb(24, 34, 48);
            title.SetBounds(20, 16, 400, 28);
            Controls.Add(title);

            Label l1 = new Label(); l1.Text = "基金"; l1.SetBounds(20, 62, 80, 24); Controls.Add(l1);
            fundBox = new ComboBox();
            fundBox.DropDownStyle = ComboBoxStyle.DropDownList;
            fundBox.SetBounds(92, 58, 344, 28);
            List<PortfolioFund> funds = new List<PortfolioFund>();
            if (pf != null && pf.funds != null)
                foreach (PortfolioFund f in pf.funds) if (f != null && !f.archived && !f.exchangeTraded) funds.Add(f);
            int sel = 0;
            for (int i = 0; i < funds.Count; i++)
            {
                PortfolioFund f = funds[i];
                fundBox.Items.Add(f.code + "  " + f.name + (f.purchasePaused ? "（暂停申购）" : "") + (f.redeemPaused ? "（暂停赎回）" : ""));
                if (!string.IsNullOrEmpty(presetCode) && f.code == presetCode) sel = i;
            }
            if (fundBox.Items.Count > 0) fundBox.SelectedIndex = sel;
            Controls.Add(fundBox);

            Label l2 = new Label(); l2.Text = "方向"; l2.SetBounds(20, 102, 80, 24); Controls.Add(l2);
            buyRadio = new RadioButton(); buyRadio.Text = "买入"; buyRadio.SetBounds(92, 100, 90, 24);
            sellRadio = new RadioButton(); sellRadio.Text = "卖出"; sellRadio.SetBounds(190, 100, 90, 24);
            buyRadio.Checked = side != "sell"; sellRadio.Checked = side == "sell";
            Controls.Add(buyRadio); Controls.Add(sellRadio);

            Label l3 = new Label(); l3.Text = "金额（元）"; l3.SetBounds(20, 142, 80, 24); Controls.Add(l3);
            amountBox = new TextBox();
            amountBox.SetBounds(92, 138, 160, 28);
            amountBox.Text = presetAmount > 0 ? presetAmount.ToString("F2", CultureInfo.InvariantCulture) : "1000.00";
            Controls.Add(amountBox);

            hintLabel = new Label();
            hintLabel.Text = "模拟盘独立记账：买入冻结现金，卖出冻结份额；15:00 后顺延下一交易日；仅用正式公布净值确认，不触碰真实持仓与流水。";
            hintLabel.ForeColor = Color.FromArgb(100, 112, 128);
            hintLabel.SetBounds(20, 182, 416, 62);
            Controls.Add(hintLabel);

            Button ok = new Button();
            ok.Text = "确认";
            ok.SetBounds(250, 272, 90, 34);
            ok.BackColor = Color.FromArgb(29, 78, 216);
            ok.ForeColor = Color.White;
            ok.FlatStyle = FlatStyle.Flat;
            ok.Click += delegate { SaveAndClose(); };
            Controls.Add(ok);

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.SetBounds(350, 272, 90, 34);
            cancel.FlatStyle = FlatStyle.Flat;
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(cancel);
            AcceptButton = ok; CancelButton = cancel;
        }

        void SaveAndClose()
        {
            if (fundBox.SelectedIndex < 0) { MessageBox.Show(this, "请先选择基金（模拟盘仅支持已在真实持仓中录入的场外基金元数据）", "模拟盘"); return; }
            string text = (fundBox.Items[fundBox.SelectedIndex] as string) ?? "";
            string code = text.Length >= 6 ? text.Substring(0, 6) : "";
            double amt;
            if (!double.TryParse(amountBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out amt) || amt <= 0)
            {
                MessageBox.Show(this, "请输入大于 0 的金额", "模拟盘");
                return;
            }
            SelectedCode = code; SelectedSide = sellRadio.Checked ? "sell" : "buy"; Amount = amt;
            DialogResult = DialogResult.OK; Close();
        }
    }
}
