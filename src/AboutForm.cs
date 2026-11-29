using System;
using System.Drawing;
using System.Windows.Forms;

namespace LxFluentBar
{
    /// <summary>关于页：应用信息与作者。</summary>
    public class AboutForm : Form
    {
        public AboutForm()
        {
            Text = "关于";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(400, 286);
            BackColor = Color.FromArgb(250, 250, 252);
            Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular, GraphicsUnit.Point);

            PictureBox icon = new PictureBox();
            icon.SetBounds(22, 24, 48, 48);
            icon.SizeMode = PictureBoxSizeMode.Zoom;
            try
            {
                using (Icon appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath))
                {
                    if (appIcon != null) icon.Image = appIcon.ToBitmap();
                }
            }
            catch { }
            Controls.Add(icon);

            Label title = new Label();
            title.Text = "洛雪音乐控制条";
            title.Font = new Font("Microsoft YaHei UI", 14f, FontStyle.Bold, GraphicsUnit.Point);
            title.AutoSize = true;
            title.Location = new Point(86, 24);
            Controls.Add(title);

            Label sub = new Label();
            sub.Text = "LxFluentBar · 版本 1.0";
            sub.ForeColor = Color.FromArgb(120, 120, 128);
            sub.AutoSize = true;
            sub.Location = new Point(88, 56);
            Controls.Add(sub);

            Label body = new Label();
            body.Text = "为洛雪音乐提供桌面悬浮控制条与任务栏音乐条。\n\n" +
                        "作者：Moore\n" +
                        "AI 协作：Trae · DeepSeek-V4.1-Flash\n" +
                        "技术支持：洛雪音乐 HTTP 控制 API";
            body.AutoSize = false;
            body.SetBounds(26, 96, 348, 126);
            Controls.Add(body);

            Button ok = new Button();
            ok.Text = "确定";
            ok.SetBounds(300, 238, 80, 30);
            ok.DialogResult = DialogResult.OK;
            Controls.Add(ok);

            AcceptButton = ok;
            CancelButton = ok;
        }
    }
}
