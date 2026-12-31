using System;
using System.Drawing;
using System.Windows.Forms;

namespace QuantPivot
{
    // v2.1: Tushare token management (DPAPI, same model as THS key)
    class TushareKeyDialog : DialogBase
    {
        readonly AppConfig cfg;
        readonly Action afterChange;
        readonly QpText keyBox;
        readonly Label status;
        readonly Label source;

        public TushareKeyDialog(AppConfig cfg, Action afterChange)
            : base("Tushare Token（日线备份）", 620, 448, cfg)
        {
            this.cfg = cfg; this.afterChange = afterChange;
            SetSubtitle("本机加密保存，用于收盘日线备份、校验与每日指标");
            source = Lbl("", 24, 22, 532, 24);
            source.ForeColor = P.ink2;
            LblMuted("Token 仅使用 Windows 当前用户加密保存在本机。\r\n粘贴新 Token 后点「保存并测试」；留空则测试现有 Token。", 24, 52, 532, 44);

            Lbl("Token", 24, 110, 80, 34);
            keyBox = Tb(116, 110, 440, "", false);
            keyBox.UseSystemPasswordChar = true;

            status = LblMuted("", 24, 158, 532, 84);
            status.Font = BaseFont;

            Button test = Btn("保存并测试", 0, 0, 124, 36, true);
            Button clear = Btn("清除本机 Token", 0, 0, 144, 36, false);
            Button close = Btn("关闭", 0, 0, 96, 36, false);
            test.Click += delegate { DoSaveAndTest(); };
            clear.Click += delegate
            {
                TushareKeyStore.ClearApiKey();
                TushareStore.ClearStatus();
                source.Text = "当前来源：" + TushareKeyStore.GetSource();
                status.ForeColor = P.muted;
                status.Text = "已清除本机保存的 Token。Tushare 日线备份已停用，行情继续使用腾讯/新浪/东财/同花顺。";
                if (afterChange != null) afterChange();
            };
            close.Click += delegate { DialogResult = DialogResult.OK; Close(); };
            CancelButton = close;
            PlaceFooterLeft(clear, 24);
            PlaceFooterRight(test, 20);
            PlaceFooterRight(close, 154);
            source.Text = "当前来源：" + TushareKeyStore.GetSource();
            TushareStatus st = TushareStore.LoadStatus();
            status.Text = "备份状态：" + (st.configured ? (st.ok ? "正常" : "待刷新") + " · " + st.message : "未配置 Token") +
                (string.IsNullOrEmpty(st.updatedAt) ? "" : "\r\n上次刷新：" + st.updatedAt);
            status.ForeColor = P.muted;
        }

        void DoSaveAndTest()
        {
            string k = keyBox.Text.Trim();
            bool newKey = k.Length > 0;
            try
            {
                if (newKey)
                {
                    TushareKeyStore.SaveApiKey(k);
                    TushareStore.ClearStatus();
                    keyBox.Text = "";
                }
            }
            catch (Exception ex)
            {
                status.ForeColor = P.rise;
                status.Text = "保存失败：" + ex.Message;
                return;
            }
            source.Text = "当前来源：" + TushareKeyStore.GetSource();
            string effective = TushareKeyStore.GetApiKey();
            if (effective.Length == 0)
            {
                status.ForeColor = P.rise;
                status.Text = "未配置 Token：请输入 Token 后保存。";
                return;
            }
            status.ForeColor = P.ink2;
            status.Text = "正在测试连接（trade_cal）…";
            Cursor = Cursors.WaitCursor;
            Application.DoEvents();
            string msg;
            TushareResult r = TushareApi.Test(effective, out msg);
            Cursor = Cursors.Default;
            if (r.ok)
            {
                status.ForeColor = P.fall;
                status.Text = msg + "\r\n关闭后将在后台自动拉取指数/个股日线备份。";
            }
            else
            {
                status.ForeColor = P.rise;
                status.Text = msg + "\r\nToken 已保存；如为 40203 表示该账号暂无对应接口权限。";
            }
            if (afterChange != null) afterChange();
        }
    }
}
