using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using KesTuner;

namespace KesTuner.App
{
    internal sealed class MainForm : Form
    {
        private readonly TabControl tabs = new TabControl { Dock = DockStyle.Fill };
        private readonly TabPage tabConnect = new TabPage("1. Подключение");
        private readonly TabPage tabPaths = new TabPage("2. Пути и исключения");
        private readonly TabPage tabInstr = new TabPage("3. Инструкция");
        private readonly TabPage tabKav = new TabPage("4. Kaspersky");
        private readonly TabPage tabLog = new TabPage("5. Журнал");
        private readonly StatusStrip statusBar = new StatusStrip();
        private readonly ToolStripStatusLabel statusText = new ToolStripStatusLabel { Spring = true, TextAlign = ContentAlignment.MiddleLeft };

        private TextBox txtLogin, txtPassword, txtExtraSql, txtOneCRoots, txtSummary;
        private TextBox txtRas, txtClusterUser, txtClusterPwd;
        private CheckBox chkWinAuth, chkTrustCert;
        private Button btnRun;
        private TextBox txtFilter;
        private ListView lv;
        private RichTextBox rtbInstr;
        private TextBox txtKavInfo, txtKavOut, txtProfile, txtLog;
        private DiscoveryResult last;

        public MainForm()
        {
            Text = "KES Tuner " + Application.ProductVersion + " — настройка Kaspersky для 1С и MS SQL";
            Font = new System.Drawing.Font("Segoe UI", 9F);
            Width = 1140;
            Height = 820;
            MinimumSize = new Size(960, 680);
            StartPosition = FormStartPosition.CenterScreen;

            BuildConnectTab();
            BuildPathsTab();
            BuildInstrTab();
            BuildKavTab();
            BuildLogTab();

            tabs.TabPages.Add(tabConnect);
            tabs.TabPages.Add(tabPaths);
            tabs.TabPages.Add(tabInstr);
            tabs.TabPages.Add(tabKav);
            tabs.TabPages.Add(tabLog);

            statusBar.Items.Add(statusText);
            Controls.Add(tabs);
            Controls.Add(statusBar);

            Load += (s, e) => OnLoad();
        }

        // ---------------- построение интерфейса ----------------

        private void BuildConnectTab()
        {
            AddLabel(tabConnect, "Логин SQL (пусто = Windows-аутентификация текущего администратора):", 15, 15);
            txtLogin = AddText(tabConnect, 15, 37, 340);

            AddLabel(tabConnect, "Пароль SQL (только в памяти на время исследования, на диск не пишется):", 380, 15);
            txtPassword = AddText(tabConnect, 380, 37, 340);
            txtPassword.UseSystemPasswordChar = true;

            chkWinAuth = new CheckBox
            {
                Text = "Windows-аутентификация (вход под текущим администратором)",
                Location = new Point(15, 68),
                AutoSize = true
            };
            tabConnect.Controls.Add(chkWinAuth);

            chkTrustCert = new CheckBox
            {
                Text = "Не проверять сертификат SQL (только в доверенной сети)",
                Location = new Point(420, 68),
                AutoSize = true
            };
            tabConnect.Controls.Add(chkTrustCert);

            AddLabel(tabConnect, "Дополнительные серверы SQL через «;» (например SQL01 или SQL01\\SQLEXPRESS):", 15, 98);
            txtExtraSql = AddText(tabConnect, 15, 120, 705);

            AddLabel(tabConnect, "Папки для поиска файловых баз 1С через «;» (например D:\\1C;E:\\Bases). Ищутся файлы 1Cv8.1CD:", 15, 150);
            txtOneCRoots = AddText(tabConnect, 15, 172, 705);

            AddLabel(tabConnect, "Адрес RAS (rac):", 15, 202);
            txtRas = AddText(tabConnect, 15, 224, 200);
            txtRas.Text = "localhost:1545";

            AddLabel(tabConnect, "Пользователь кластера 1С (необязательно):", 230, 202);
            txtClusterUser = AddText(tabConnect, 230, 224, 240);

            AddLabel(tabConnect, "Пароль кластера (необязательно):", 485, 202);
            txtClusterPwd = AddText(tabConnect, 485, 224, 235);
            txtClusterPwd.UseSystemPasswordChar = true;

            btnRun = AddButton(tabConnect, "Исследовать систему", 15, 262, 260, 40, async (s, e) => await RunDiscoveryAsync());
            AddButton(tabConnect, "Сохранить профиль", 290, 262, 170, 40, (s, e) => SaveProfile());
            AddButton(tabConnect, "Загрузить профиль", 470, 262, 170, 40, (s, e) => LoadProfile());
            AddLabel(tabConnect, "Профиль не содержит паролей.", 655, 274);

            txtSummary = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                Location = new Point(15, 315),
                Size = new Size(1080, 400),
                Font = new System.Drawing.Font("Consolas", 9.5F),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };
            tabConnect.Controls.Add(txtSummary);
        }

        private void BuildPathsTab()
        {
            AddLabel(tabPaths, "Фильтр:", 10, 14);
            txtFilter = AddText(tabPaths, 60, 11, 380);
            txtFilter.TextChanged += (s, e) => RefreshList();
            AddLabel(tabPaths, "Двойной щелчок — копировать значение. Ctrl/Shift — выбрать несколько строк.", 460, 14);

            lv = new ListView
            {
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                MultiSelect = true,
                HideSelection = false,
                Location = new Point(10, 42),
                Size = new Size(1080, 540),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };
            lv.Columns.Add("Категория", 300);
            lv.Columns.Add("Что вставить в KES (значение)", 480);
            lv.Columns.Add("Примечание", 280);
            lv.DoubleClick += (s, e) => CopySelected();
            tabPaths.Controls.Add(lv);

            AddButton(tabPaths, "Копировать выбранное", 10, 595, 200, 34, (s, e) => CopySelected());
            AddButton(tabPaths, "Копировать всё (видимое)", 220, 595, 200, 34, (s, e) => CopyAll());
            AddButton(tabPaths, "Сохранить отчёт, CSV и HTML", 430, 595, 220, 34, (s, e) => SaveReport());
            AddButton(tabPaths, "Открыть папку отчётов", 660, 595, 200, 34, (s, e) => OpenReportDir());
        }

        private void BuildInstrTab()
        {
            rtbInstr = new RichTextBox
            {
                ReadOnly = true,
                WordWrap = true,
                Location = new Point(10, 10),
                Size = new Size(1080, 560),
                Font = new System.Drawing.Font("Segoe UI", 10F),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };
            tabInstr.Controls.Add(rtbInstr);

            AddButton(tabInstr, "Копировать инструкцию", 10, 585, 220, 34, (s, e) => CopyText(rtbInstr.Text, "инструкция"));
            AddButton(tabInstr, "Сохранить инструкцию в файл", 240, 585, 240, 34, (s, e) => SaveInstruction());
        }

        private void BuildKavTab()
        {
            txtKavInfo = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                Location = new Point(10, 10),
                Size = new Size(1080, 90)
            };
            tabKav.Controls.Add(txtKavInfo);

            AddButton(tabKav, "Статус защиты (STATUS)", 10, 110, 200, 34, async (s, e) => await RunKavAsync("STATUS", "STATUS"));
            AddButton(tabKav, "Профили EXPORT (HELP EXPORT)", 220, 110, 230, 34, async (s, e) => await RunKavAsync("HELP EXPORT", "HELP EXPORT"));
            AddLabel(tabKav, "Профиль:", 462, 119);
            txtProfile = AddText(tabKav, 520, 116, 150);
            AddButton(tabKav, "Экспорт настроек (KES)", 680, 110, 220, 34, async (s, e) => await ExportAsync());

            AddButton(tabKav, "Оптимизация Windows для сервера", 10, 150, 280, 34, async (s, e) => await TuningAsync());
            AddButton(tabKav, "Проверка после настройки", 300, 150, 280, 34, async (s, e) => await HealthAsync());

            txtKavOut = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Location = new Point(10, 195),
                Size = new Size(1080, 460),
                Font = new System.Drawing.Font("Consolas", 9.5F),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };
            tabKav.Controls.Add(txtKavOut);
        }

        private void BuildLogTab()
        {
            txtLog = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                Location = new Point(10, 10),
                Size = new Size(1080, 600),
                Font = new System.Drawing.Font("Consolas", 9.5F),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };
            tabLog.Controls.Add(txtLog);
        }

        private static TextBox AddText(Control parent, int x, int y, int width)
        {
            var t = new TextBox { Location = new Point(x, y), Width = width };
            parent.Controls.Add(t);
            return t;
        }

        private static Label AddLabel(Control parent, string text, int x, int y)
        {
            var l = new Label { Text = text, AutoSize = true, Location = new Point(x, y) };
            parent.Controls.Add(l);
            return l;
        }

        private static Button AddButton(Control parent, string text, int x, int y, int w, int h, EventHandler click)
        {
            var b = new Button { Text = text, Location = new Point(x, y), Size = new Size(w, h) };
            b.Click += click;
            parent.Controls.Add(b);
            return b;
        }

        // ---------------- запуск и профили ----------------

        private void OnLoad()
        {
            if (!Util.IsAdmin())
            {
                MessageBox.Show(this,
                    "Программа должна быть запущена от имени администратора.\nЗакройте её и запустите через «Запуск от имени администратора».",
                    "Нет прав администратора", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            rtbInstr.Text = Instructions.Text(null);
            Log("Программа запущена. Версия " + Application.ProductVersion);

            if (File.Exists(ProfileStore.DefaultPath))
            {
                ApplyProfile(ProfileStore.Load(ProfileStore.DefaultPath));
                Log("Загружен профиль: " + ProfileStore.DefaultPath);
            }
            SetStatus("Введите данные SQL при необходимости и нажмите «Исследовать систему».");
        }

        private void ApplyProfile(SavedProfile p)
        {
            if (p == null) return;
            txtLogin.Text = p.SqlLogin ?? "";
            chkWinAuth.Checked = p.UseWindowsAuth;
            chkTrustCert.Checked = p.TrustServerCertificate;
            txtRas.Text = string.IsNullOrEmpty(p.RasHost) ? "localhost:1545" : p.RasHost;
            txtClusterUser.Text = p.ClusterUser ?? "";
            txtExtraSql.Text = string.Join("; ", p.ExtraSqlServers ?? new List<string>());
            txtOneCRoots.Text = string.Join("; ", p.OneCSearchRoots ?? new List<string>());
        }

        private void SaveProfile()
        {
            var p = new SavedProfile
            {
                SqlLogin = txtLogin.Text.Trim(),
                UseWindowsAuth = chkWinAuth.Checked,
                TrustServerCertificate = chkTrustCert.Checked,
                RasHost = txtRas.Text.Trim(),
                ClusterUser = txtClusterUser.Text.Trim(),
                ExtraSqlServers = Util.SplitList(txtExtraSql.Text),
                OneCSearchRoots = Util.SplitList(txtOneCRoots.Text)
            };
            ProfileStore.Save(p, ProfileStore.DefaultPath);
            Log("Профиль сохранён: " + ProfileStore.DefaultPath + " (без паролей)");
            SetStatus("Профиль сохранён (без паролей): " + ProfileStore.DefaultPath);
        }

        private void LoadProfile()
        {
            if (!File.Exists(ProfileStore.DefaultPath))
            {
                SetStatus("Профиль не найден: " + ProfileStore.DefaultPath);
                return;
            }
            ApplyProfile(ProfileStore.Load(ProfileStore.DefaultPath));
            Log("Профиль загружен: " + ProfileStore.DefaultPath);
            SetStatus("Профиль загружен. Пароли нужно ввести заново.");
        }

        private DiscoveryOptions CurrentOptions()
        {
            return new DiscoveryOptions
            {
                SqlLogin = txtLogin.Text.Trim(),
                SqlPassword = txtPassword.Text,
                UseWindowsAuth = chkWinAuth.Checked,
                TrustServerCertificate = chkTrustCert.Checked,
                RasHost = string.IsNullOrWhiteSpace(txtRas.Text) ? "localhost:1545" : txtRas.Text.Trim(),
                ClusterUser = txtClusterUser.Text.Trim(),
                ClusterPassword = txtClusterPwd.Text,
                ExtraSqlServers = Util.SplitList(txtExtraSql.Text),
                OneCSearchRoots = Util.SplitList(txtOneCRoots.Text)
            };
        }

        private async Task RunDiscoveryAsync()
        {
            btnRun.Enabled = false;
            SetStatus("Исследование системы... Подождите, это может занять до минуты.");
            var opt = CurrentOptions();
            try
            {
                var result = await Task.Run(() => Discovery.Run(opt));
                ClearPasswords(opt);

                last = result;
                foreach (var line in result.Log) Log(line);
                ShowResult(result);

                SetStatus("Готово. Пунктов для вставки: " + result.Items.Count + ". Перейдите на вкладку «2. Пути и исключения».");
                tabs.SelectedTab = tabPaths;
            }
            catch (Exception ex)
            {
                ClearPasswords(opt);
                Log("ОШИБКА: " + ex);
                MessageBox.Show(this, ex.Message, "Ошибка исследования", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                btnRun.Enabled = true;
            }
        }

        // Пароли сбрасываются из полей и из объекта опций сразу после использования
        private void ClearPasswords(DiscoveryOptions opt)
        {
            txtPassword.Clear();
            txtClusterPwd.Clear();
            opt.SqlPassword = "";
            opt.ClusterPassword = "";
        }

        private void ShowResult(DiscoveryResult r)
        {
            txtSummary.Text = BuildSummary(r);
            txtKavInfo.Text = r.Kav == null
                ? "Kaspersky (KIS/KES) не найден. Проверьте установку."
                : "Продукт: " + r.Kav.ProductName + Environment.NewLine +
                  "Каталог: " + r.Kav.Dir + Environment.NewLine +
                  "Командный файл: " + r.Kav.CommandExe + " (" + (r.Kav.IsKes ? "Kaspersky Endpoint Security: avp.com" : "Kaspersky Internet Security: avp.exe") + ")";
            rtbInstr.Text = Instructions.Text(r);
            RefreshList();
        }

        private static string BuildSummary(DiscoveryResult r)
        {
            var sb = new StringBuilder();
            sb.AppendLine("KASPERSKY");
            sb.AppendLine(r.Kav == null ? "  не найден" : "  " + r.Kav.ProductName + "  →  " + r.Kav.CommandExe);
            sb.AppendLine();
            sb.AppendLine("СЛУЖБЫ 1С И SQL");
            if (r.Services.Count == 0) sb.AppendLine("  не найдены");
            foreach (var s in r.Services)
                sb.AppendLine("  " + s.Name + ": " + (string.IsNullOrEmpty(s.State) ? "состояние неизвестно" : s.State));
            sb.AppendLine();
            sb.AppendLine("1С:ПРЕДПРИЯТИЕ");
            sb.AppendLine("  каталогов bin: " + r.OneCBinDirs.Count + ";  исполняемых файлов: " + r.OneCExePaths.Count +
                          ";  файловых баз: " + r.OneCBases.Count + ";  rac: " + (r.RacPath ?? "не найден"));
            foreach (var c in r.Clusters)
                sb.AppendLine("  кластер «" + c.Name + "» " + c.Host + ":" + c.Port + ", баз: " + r.RacInfobases.Count(b => b.ClusterId == c.Id));
            foreach (var b in r.OneCBases)
            {
                sb.AppendLine("    - " + b.Name + " (" + b.Kind + ")  " +
                    (string.IsNullOrEmpty(b.Path) ? "Srvr=" + b.Server + " Ref=" + b.Ref : b.Path));
            }
            sb.AppendLine();
            sb.AppendLine("MS SQL SERVER");
            if (r.SqlInstances.Count == 0) sb.AppendLine("  экземпляры не найдены (укажите сервер вручную)");
            foreach (var s in r.SqlInstances)
            {
                if (s.Connected)
                    sb.AppendLine("  " + s.Name + " @ " + s.ServerName + ": подключено, " + s.AuthMode +
                        ", версия " + s.Version + ", файлов: " + s.Files.Count + ", баз: " + s.Databases.Count);
                else
                    sb.AppendLine("  " + s.Name + " @ " + s.ServerName + ": НЕ подключено: " + (s.Error ?? "нет данных"));
            }
            sb.AppendLine();
            sb.AppendLine("Пунктов для вставки в KES: " + r.Items.Count);
            sb.AppendLine("Подробности и причины ошибок: вкладка «5. Журнал».");
            return sb.ToString();
        }

        // ---------------- список и копирование ----------------

        private void RefreshList()
        {
            lv.BeginUpdate();
            lv.Items.Clear();
            var f = txtFilter.Text.Trim();
            if (last != null)
            {
                foreach (var it in last.Items)
                {
                    if (f.Length > 0 && !(Contains(it.Category, f) || Contains(it.Value, f) || Contains(it.Note, f)))
                        continue;
                    lv.Items.Add(new ListViewItem(new[] { it.Category, it.Value, it.Note }) { Tag = it });
                }
            }
            lv.EndUpdate();
        }

        private static bool Contains(string text, string f)
        {
            return text != null && text.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void CopySelected()
        {
            var values = lv.SelectedItems.Cast<ListViewItem>()
                .Select(i => ((PathItem)i.Tag).Value).ToList();
            if (values.Count == 0)
            {
                SetStatus("Сначала выберите строку в списке.");
                return;
            }
            CopyText(string.Join(Environment.NewLine, values), values.Count + " шт.");
        }

        private void CopyAll()
        {
            var values = lv.Items.Cast<ListViewItem>()
                .Select(i => ((PathItem)i.Tag).Value).ToList();
            if (values.Count == 0)
            {
                SetStatus("Список пуст. Сначала выполните исследование.");
                return;
            }
            CopyText(string.Join(Environment.NewLine, values), values.Count + " шт. (все видимые)");
        }

        private void CopyText(string text, string what)
        {
            try
            {
                Clipboard.SetText(text);
                SetStatus("Скопировано в буфер: " + what + ". Вставьте в KES (Ctrl+V).");
                Log("Скопировано в буфер: " + what);
            }
            catch (Exception)
            {
                SetStatus("Буфер обмена занят другой программой. Повторите копирование.");
            }
        }

        private void SaveReport()
        {
            if (last == null)
            {
                SetStatus("Сначала выполните исследование.");
                return;
            }
            var files = Report.Write(last);
            foreach (var f in files) Log("Сохранено: " + f);
            SetStatus("Отчёты сохранены в " + Report.Dir);
            MessageBox.Show(this,
                "TXT: " + files[0] + Environment.NewLine +
                "CSV: " + files[1] + Environment.NewLine +
                "HTML: " + files[2],
                "Файлы сохранены", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void SaveInstruction()
        {
            Directory.CreateDirectory(Report.Dir);
            var file = Path.Combine(Report.Dir, "KES_instructions.txt");
            File.WriteAllText(file, Instructions.Text(last), new UTF8Encoding(true));
            Log("Инструкция сохранена: " + file);
            SetStatus("Инструкция сохранена: " + file);
        }

        private void OpenReportDir()
        {
            Directory.CreateDirectory(Report.Dir);
            Process.Start("explorer.exe", "\"" + Report.Dir + "\"");
        }

        // ---------------- Kaspersky, проверки ----------------

        private async Task<KavInfo> GetKavAsync()
        {
            if (last != null && last.Kav != null) return last.Kav;

            var kav = await Task.Run(() => KavLocator.Find(new List<string>()));
            if (kav == null) txtKavOut.Text = "Kaspersky (KIS/KES) не найден.";
            return kav;
        }

        private async Task RunKavAsync(string title, string args)
        {
            var kav = await GetKavAsync();
            if (kav == null) return;

            SetStatus("Выполняется: " + title + " ...");
            var output = await Task.Run(() => KavCommand.Run(kav, args));
            txtKavOut.Text = "=== " + title + " ===" + Environment.NewLine + output;
            Log(title + " — выполнено");
            SetStatus("Готово: " + title);
        }

        private async Task ExportAsync()
        {
            var profile = txtProfile.Text.Trim();
            if (!Regex.IsMatch(profile, "^[A-Za-z0-9_-]{1,32}$"))
            {
                SetStatus("Укажите имя профиля латиницей (см. «Профили EXPORT»).");
                return;
            }

            var kav = await GetKavAsync();
            if (kav == null) return;
            if (!kav.IsKes)
            {
                txtKavOut.Text = "Экспорт из командной строки описан для KES (avp.com).\r\n" +
                                 "Для KIS: Настройки → Управление настройками → Экспорт.";
                return;
            }

            Directory.CreateDirectory(Report.Dir);
            var file = Path.Combine(Report.Dir, "KES_" + profile + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".xml");
            await RunKavAsync("EXPORT " + profile, "EXPORT " + profile + " \"" + file + "\"");
            txtKavOut.AppendText(Environment.NewLine + (File.Exists(file)
                ? "Резервная копия создана: " + file
                : "Файл не создан. Проверьте вывод выше, права KES и пароль защиты."));
        }

        private async Task TuningAsync()
        {
            SetStatus("Применяю настройки Windows ...");
            var text = await Task.Run(() => WindowsTuning.Apply());
            txtKavOut.Text = "=== Оптимизация Windows ===" + Environment.NewLine + text;
            Log("Оптимизация Windows выполнена");
            SetStatus("Готово: оптимизация Windows.");
        }

        private async Task HealthAsync()
        {
            SetStatus("Проверка после настройки... Подождите.");
            var opt = CurrentOptions();
            try
            {
                var lines = await Task.Run(() => HealthCheck.Run(last, opt));
                ClearPasswords(opt);
                txtKavOut.Text = "=== Проверка после настройки " + DateTime.Now.ToString("HH:mm") + " ===" +
                                 Environment.NewLine + string.Join(Environment.NewLine, lines);
                Log("Проверка после настройки выполнена");
                SetStatus("Проверка завершена.");
            }
            catch (Exception ex)
            {
                ClearPasswords(opt);
                Log("ОШИБКА проверки: " + ex);
                SetStatus("Ошибка проверки: " + ex.Message);
            }
        }

        // ---------------- служебное ----------------

        private void Log(string message)
        {
            txtLog.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + message + Environment.NewLine);
        }

        private void SetStatus(string message)
        {
            statusText.Text = message;
        }
    }
}
