using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace LegionGamesSetup
{
    internal sealed class MainForm : Form
    {
        private readonly Panel _welcomePanel;
        private readonly Panel _progressPanel;
        private readonly Panel _finishPanel;
        private readonly Label _statusLabel;
        private readonly ProgressBar _progressBar;
        private readonly Label _finishTitle;
        private readonly Label _finishText;
        private readonly Button _launchButton;
        private readonly BackgroundWorker _worker;
        private InstallerResult _result;

        public MainForm()
        {
            Text = "LegionGames Installer";
            ClientSize = new Size(560, 340);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9F);

            _welcomePanel = BuildWelcome();
            _progressPanel = BuildProgress();
            _finishPanel = BuildFinish();
            Controls.Add(_welcomePanel);
            Controls.Add(_progressPanel);
            Controls.Add(_finishPanel);

            _worker = new BackgroundWorker();
            _worker.WorkerReportsProgress = true;
            _worker.DoWork += WorkerDoWork;
            _worker.ProgressChanged += WorkerProgressChanged;
            _worker.RunWorkerCompleted += WorkerCompleted;
        }

        private Panel BuildWelcome()
        {
            Panel panel = new Panel();
            panel.Dock = DockStyle.Fill;
            Label title = new Label();
            title.Text = "LegionGames Installer";
            title.Font = new Font("Segoe UI", 18F, FontStyle.Bold);
            title.AutoSize = true;
            title.Location = new Point(32, 36);
            panel.Controls.Add(title);

            Label text = new Label();
            text.Text = "Установит Moonlight и NetBird.\r\n" +
                        "Установщик скачает последние версии с pkgs.legiongames.ru,\r\n" +
                        "проверит контрольные суммы и установит оба приложения.";
            text.AutoSize = true;
            text.MaximumSize = new Size(490, 0);
            text.Location = new Point(34, 92);
            panel.Controls.Add(text);

            Button install = new Button();
            install.Text = "Install";
            install.Size = new Size(140, 40);
            install.Location = new Point(232, 250);
            install.Click += InstallClick;
            panel.Controls.Add(install);

            Button exit = new Button();
            exit.Text = "Exit";
            exit.Size = new Size(140, 40);
            exit.Location = new Point(388, 250);
            exit.Click += delegate { Close(); };
            panel.Controls.Add(exit);
            AcceptButton = install;
            return panel;
        }

        private Panel BuildProgress()
        {
            Panel panel = new Panel();
            panel.Dock = DockStyle.Fill;
            panel.Visible = false;
            Label title = new Label();
            title.Text = "Установка";
            title.Font = new Font("Segoe UI", 14F, FontStyle.Bold);
            title.AutoSize = true;
            title.Location = new Point(32, 40);
            panel.Controls.Add(title);

            _statusLabel = new Label();
            _statusLabel.Text = "Подготовка...";
            _statusLabel.AutoSize = true;
            _statusLabel.Location = new Point(34, 112);
            panel.Controls.Add(_statusLabel);

            _progressBar = new ProgressBar();
            _progressBar.Location = new Point(36, 156);
            _progressBar.Size = new Size(488, 24);
            _progressBar.Minimum = 0;
            _progressBar.Maximum = 100;
            panel.Controls.Add(_progressBar);
            return panel;
        }

        private Panel BuildFinish()
        {
            Panel panel = new Panel();
            panel.Dock = DockStyle.Fill;
            panel.Visible = false;
            _finishTitle = new Label();
            _finishTitle.Text = "Установка завершена";
            _finishTitle.Font = new Font("Segoe UI", 14F, FontStyle.Bold);
            _finishTitle.AutoSize = true;
            _finishTitle.Location = new Point(32, 40);
            panel.Controls.Add(_finishTitle);

            _finishText = new Label();
            _finishText.AutoSize = true;
            _finishText.MaximumSize = new Size(490, 0);
            _finishText.Location = new Point(34, 100);
            panel.Controls.Add(_finishText);

            _launchButton = new Button();
            _launchButton.Text = "Launch";
            _launchButton.Size = new Size(140, 40);
            _launchButton.Location = new Point(232, 250);
            _launchButton.Click += LaunchClick;
            panel.Controls.Add(_launchButton);

            Button exit = new Button();
            exit.Text = "Exit";
            exit.Size = new Size(140, 40);
            exit.Location = new Point(388, 250);
            exit.Click += delegate { Close(); };
            panel.Controls.Add(exit);
            return panel;
        }

        private void ShowPanel(Panel panel)
        {
            _welcomePanel.Visible = false;
            _progressPanel.Visible = false;
            _finishPanel.Visible = false;
            panel.Visible = true;
            panel.BringToFront();
        }

        private void InstallClick(object sender, EventArgs e)
        {
            ShowPanel(_progressPanel);
            _progressBar.Value = 0;
            _statusLabel.Text = "Подготовка...";
            _worker.RunWorkerAsync();
        }

        private void WorkerDoWork(object sender, DoWorkEventArgs e)
        {
            InstallerEngine engine = new InstallerEngine(delegate (int percent, string text)
            {
                _worker.ReportProgress(percent, text);
            });
            e.Result = engine.Run();
        }

        private void WorkerProgressChanged(object sender, ProgressChangedEventArgs e)
        {
            int percent = Math.Max(0, Math.Min(100, e.ProgressPercentage));
            _progressBar.Value = percent;
            if (e.UserState is string)
            {
                _statusLabel.Text = (string)e.UserState;
            }
        }

        private void WorkerCompleted(object sender, RunWorkerCompletedEventArgs e)
        {
            if (e.Error != null)
            {
                _finishTitle.Text = "Ошибка установки";
                _finishText.Text = "Установка не завершена.\r\n\r\n" + e.Error.Message +
                    "\r\n\r\nЖурнал: %LOCALAPPDATA%\\LegionGames\\install.log";
                _launchButton.Visible = false;
                ShowPanel(_finishPanel);
                return;
            }
            _result = e.Result as InstallerResult;
            string text = "";
            if (_result != null)
            {
                text = "Moonlight " + _result.MoonlightVersion + "\r\n" +
                       "NetBird " + _result.NetBirdVersion + "\r\n\r\n" +
                       "Оба приложения установлены.";
                if (string.IsNullOrEmpty(_result.MoonlightExe))
                {
                    text += "\r\nПуть к Moonlight не найден автоматически; запустите его из меню Пуск.";
                    _launchButton.Enabled = false;
                }
            }
            _finishTitle.Text = "Установка завершена";
            _finishText.Text = text;
            _launchButton.Visible = true;
            ShowPanel(_finishPanel);
        }

        private void LaunchClick(object sender, EventArgs e)
        {
            try
            {
                if (_result != null && !string.IsNullOrEmpty(_result.MoonlightExe))
                {
                    Process.Start(_result.MoonlightExe);
                }
                else
                {
                    Process.Start(new ProcessStartInfo("legiongames://") { UseShellExecute = true });
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось запустить Moonlight:\r\n" + ex.Message,
                    "LegionGames Installer", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            Close();
        }
    }
}
