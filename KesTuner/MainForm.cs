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

namespace KesTuner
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
        private CheckBox chkWinAuth;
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
            Height = 800;
            MinimumSize = new Size(960, 640);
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
                Text = "Использовать Windows-аутентификацию (вход под текущим администратором)",
                Location = new Point(15, 70),
                AutoSize = true
            };
            tabConnect.Controls.Add(chkWinAuth);

            AddLabel(tabConnect, "Дополнительные серверы SQL через «;» (например SQL01 или SQL01\\SQLEXPRESS):", 15, 100);
            txtExtraSql = AddText(tabConnect, 15, 122, 705);

            AddLabel(tabConnect, "Папки для поиска файловых баз 1С через «;» (например D:\\1C;E:\\Bases). Ищутся файлы 1Cv8.1CD:", 15, 155);
            txtOneCRoots = AddText(tabConnect, 15, 177, 705);

            btnRun = AddButton(tabConnect, "Исследовать систему", 15, 215, 260, 40, async (s, e) => await RunDiscoveryAsync());
            AddLabel(tabConnect, "Найдёт Kaspersky, установки 1С, базы 1С, экземпляры SQL, их файлы и бэкапы, и подготовит пункты для вставки в KES.", 290, 228);

            txtSummary = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                Location = new Point(15, 275),
                Size = new Size(1080, 430),
                Font = new System.Drawing.Font("Consolas", 9.5F)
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
            AddButton(tabPaths, "Сохранить отчёт и CSV", 430, 595, 200, 34, (s, e) => SaveReport());
            AddButton(tabPaths, "Открыть папку отчётов", 640, 595, 200, 34, (s, e) => OpenReportDir());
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

            AddButton(tabKav, "Статус защиты (STATUS)", 10, 120, 200, 34, async (s, e) => await RunKavAsync("STATUS", "STATUS"));
            AddButton(tabKav, "Профили EXPORT (HELP EXPORT)", 220, 120, 230, 34, async (s, e) => await RunKavAsync("HELP EXPORT", "HELP EXPORT"));
            AddLabel(tabKav, "Профиль:", 462, 129);
            txtProfile = AddText(tabKav, 520, 126, 150);
            AddButton(tabKav, "Экспорт настроек (KES)", 680, 120, 220, 34, async (s, e) => await ExportAsync());

            AddButton(tabKav, "Оптимизация Windows для сервера", 10, 160, 280, 34, async (s, e) => await TuningAsync());

            txtKavOut = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Location = new Point(10, 205),
                Size = new Size(1080, 450),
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

        // ---------------- запуск ----------------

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
            SetStatus("Введите данные SQL при необходимости и нажмите «Исследовать систему».");
        }

        private async Task RunDiscoveryAsync()
        {
            btnRun.Enabled = false;
            SetStatus("Исследование системы... Подождите, это может занять до минуты.");

            var opt = new DiscoveryOptions
            {
                SqlLogin = txtLogin.Text.Trim(),
                SqlPassword = txtPassword.Text,
                UseWindowsAuth = chkWinAuth.Checked,
                ExtraSqlServers = Util.SplitList(txtExtraSql.Text),
                OneCSearchRoots = Util.SplitList(txtOneCRoots.Text)
            };

            try
            {
                var result = await Task.Run(() => Discovery.Run(opt));
                txtPassword.Clear();
                opt.SqlPassword = "";

                last = result;
                foreach (var line in result.Log) Log(line);
                ShowResult(result);

                SetStatus("Готово. Пунктов для вставки: " + result.Items.Count + ". Перейдите на вкладку «2. Пути и исключения».");
                tabs.SelectedTab = tabPaths;
            }
            catch (Exception ex)
            {
                Log("ОШИБКА: " + ex);
                MessageBox.Show(this, ex.Message, "Ошибка исследования", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                btnRun.Enabled = true;
            }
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
            sb.AppendLine("1С:ПРЕДПРИЯТИЕ");
            sb.AppendLine("  каталогов bin: " + r.OneCBinDirs.Count + ";  исполняемых файлов: " + r.OneCExePaths.Count + ";  баз: " + r.OneCBases.Count);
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
            Log("Отчёт сохранён: " + files[0]);
            Log("CSV сохранён: " + files[1]);
            SetStatus("Отчёт сохранён: " + files[0]);
            MessageBox.Show(this,
                "Отчёт: " + files[0] + Environment.NewLine + "CSV для Excel: " + files[1],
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

        // ---------------- Kaspersky ----------------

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
