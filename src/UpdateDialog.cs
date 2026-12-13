using System;
using System.Drawing;
using System.Windows.Forms;

namespace DockClock
{
    /// <summary>Themed "new version available" dialog with release notes.</summary>
    internal sealed class UpdateDialog : Form
    {
        internal enum UpdateChoice { Later, Install, Skip }

        internal UpdateChoice Choice = UpdateChoice.Later;

        internal UpdateDialog(UpdateInfo info)
        {
            Text = "发现新版本";
            ClientSize = new Size(520, 404);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Head(9f, false);
            KeyPreview = true;

            Label title = new Label();
            title.SetBounds(24, 20, 472, 32);
            title.Text = "发现新版本 " + info.Tag;
            title.Font = Theme.Head(16f, true);
            title.ForeColor = Theme.Text;
            title.BackColor = Color.Transparent;
            title.AutoEllipsis = true;
            Controls.Add(title);

            Label version = new Label();
            version.SetBounds(24, 56, 472, 22);
            version.Text = "当前版本 " + AppInfo.Version + "   →   最新版本 " + info.Version.ToString(3);
            version.Font = Theme.Head(9f, false);
            version.ForeColor = Theme.TextDim;
            version.BackColor = Color.Transparent;
            Controls.Add(version);

            Label notesLabel = new Label();
            notesLabel.SetBounds(24, 92, 200, 20);
            notesLabel.Text = "更新内容";
            notesLabel.Font = Theme.Head(8.5f, false);
            notesLabel.ForeColor = Theme.TextFaint;
            notesLabel.BackColor = Color.Transparent;
            Controls.Add(notesLabel);

            CardPanel notesCard = new CardPanel();
            notesCard.SetBounds(24, 116, 472, 180);
            Controls.Add(notesCard);

            TextBox notes = new TextBox();
            notes.SetBounds(14, 12, 444, 156);
            notes.Multiline = true;
            notes.ReadOnly = true;
            notes.WordWrap = true;
            notes.ScrollBars = ScrollBars.Vertical;
            notes.BorderStyle = BorderStyle.None;
            notes.BackColor = Theme.Surface;
            notes.ForeColor = Theme.TextDim;
            notes.Font = Theme.Head(9f, false);
            notes.TabStop = false;
            string body = (info.Notes ?? "").Trim();
            notes.Text = body.Length == 0 ? "（这个版本没有填写更新说明）" : body;
            notes.SelectionStart = 0;
            notes.SelectionLength = 0;
            notesCard.Controls.Add(notes);

            Label hint = new Label();
            hint.SetBounds(24, 306, 472, 18);
            hint.Text = info.HasInstaller
                ? "安装包来自 GitHub Releases，下载后会自动校验 SHA-256。"
                : "该版本还没有上传安装包，将打开 GitHub 发布页面。";
            hint.Font = Theme.Head(8f, false);
            hint.ForeColor = Theme.TextFaint;
            hint.BackColor = Color.Transparent;
            Controls.Add(hint);

            AccentButton skip = new AccentButton();
            skip.Text = "跳过此版本";
            skip.SetBounds(24, 338, 136, 38);
            skip.Click += delegate { Choice = UpdateChoice.Skip; Close(); };
            Controls.Add(skip);

            AccentButton later = new AccentButton();
            later.Text = "稍后提醒";
            later.SetBounds(244, 338, 100, 38);
            later.Click += delegate { Choice = UpdateChoice.Later; Close(); };
            Controls.Add(later);

            AccentButton install = new AccentButton();
            install.Primary = true;
            install.Text = info.HasInstaller ? "下载并安装" : "打开发布页面";
            install.SetBounds(356, 338, 140, 38);
            install.Click += delegate { Choice = UpdateChoice.Install; Close(); };
            Controls.Add(install);

            KeyDown += delegate (object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape)
                {
                    Choice = UpdateChoice.Later;
                    Close();
                }
            };
        }
    }
}
