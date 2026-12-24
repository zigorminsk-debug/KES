using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace KesTuner
{
    internal static class Program
    {
        private static readonly string AppVersion =
            typeof(Program).Assembly.GetName().Version?.ToString() ?? "unknown";

        // Названия продуктов Kaspersky, которые ищем в реестре установленных программ.
        // KIS  - Kaspersky Internet Security (исполняемый файл avp.exe)
        // KES  - Kaspersky Endpoint Security for Windows (исполняемый файл avp.com)
        private static readonly string[] KasperskyProductPrefixes =
        {
            "Kaspersky Internet Security",
            "Kaspersky Endpoint Security"
        };

        private static readonly string[] OneCProcesses =
        {
            "ragent.exe", "rphost.exe", "rmngr.exe", "1cv8.exe", "1cv8c.exe", "dbgs.exe"
        };

        private static readonly string[] SqlProcesses =
        {
            "sqlservr.exe", "sqlagent.exe", "sqlwriter.exe", "sqlbrowser.exe", "sqlceip.exe"
        };

        private static readonly string[] Ports =
        {
            "1433 (MS SQL)", "1434/UDP (SQL Browser)",
            "1540-1541 (1C кластер ragent/rmngr)",
            "1560-1591 (1C рабочие процессы rphost)",
            "2500-2512 (1C RAS/клиентские соединения)"
        };

        private static readonly string ReportDir =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "KesTuner");

        private static int Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.Title = "KES Tuner " + AppVersion;

            try
            {
                PrintBanner();

                if (!IsAdministrator())
                {
                    Console.WriteLine("ВНИМАНИЕ: запустите программу от имени администратора.");
                    Console.WriteLine("Нажмите Enter для выхода...");
                    Console.ReadLine();
                    return 1;
                }

                if (args.Length > 0 && args[0].Equals("--auto", StringComparison.OrdinalIgnoreCase))
                {
                    var envAuto = Detect();
                    BuildReport(envAuto);
                    ApplyWindowsTuning();
                    return 0;
                }

                var env = (Environment1)null;
                while (true)
                {
                    Console.WriteLine();
                    Console.WriteLine("1 - Обнаружить 1С, MS SQL и Kaspersky (KIS или KES)");
                    Console.WriteLine("2 - Сформировать рекомендации и отчёт (исключения, порты, процессы)");
                    Console.WriteLine("3 - Применить оптимизации Windows для сервера (план питания, сон)");
                    Console.WriteLine("4 - Статус защиты Kaspersky (avp STATUS)");
                    Console.WriteLine("5 - Резервная копия настроек Kaspersky (avp EXPORT)");
                    Console.WriteLine("0 - Выход");
                    Console.Write("Выберите пункт: ");
                    var choice = (Console.ReadLine() ?? "").Trim();

                    switch (choice)
                    {
                        case "1": env = Detect(); break;
                        case "2": env = env ?? Detect(); BuildReport(env); break;
                        case "3": ApplyWindowsTuning(); break;
                        case "4": KavStatus(env ?? Detect()); break;
                        case "5": KavBackup(env ?? Detect()); break;
                        case "0": return 0;
                        default: Console.WriteLine("Неизвестный пункт."); break;
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("Ошибка: " + ex.Message);
                return 2;
            }
        }

        private static void PrintBanner()
        {
            Console.WriteLine("==============================================================");
            Console.WriteLine(" KES Tuner " + AppVersion + " - настройка Kaspersky для 1С и MS SQL");
            Console.WriteLine(" Поддержка: Kaspersky Internet Security и Endpoint Security for Windows");
            Console.WriteLine("==============================================================");
        }

        private sealed class KavInstall
        {
            public string ProductName;   // из реестра
            public string Dir;           // каталог установки
            public string CommandExe;    // полный путь к avp.com (KES) или avp.exe (KIS)
            public bool IsKes;           // true = Endpoint Security (avp.com)
        }

        private sealed class Environment1
        {
            public KavInstall Kav;
            public List<string> OneCBinDirs = new List<string>();
            public List<string> OneCDataDirs = new List<string>();
            public List<string> SqlBinDirs = new List<string>();
            public List<string> SqlDataDirs = new List<string>();
            public List<string> RunningOneC = new List<string>();
            public List<string> RunningSql = new List<string>();
        }

        private static Environment1 Detect()
        {
            var env = new Environment1();

            Console.WriteLine();
            Console.WriteLine("--- Kaspersky ---");
            env.Kav = FindKavInstall();
            if (env.Kav == null)
            {
                Console.WriteLine("Kaspersky (KIS/KES) не найден ни в реестре, ни в Program Files.");
            }
            else
            {
                Console.WriteLine("Продукт:        " + env.Kav.ProductName);
                Console.WriteLine("Каталог:        " + env.Kav.Dir);
                Console.WriteLine("Командный файл: " + env.Kav.CommandExe +
                                  (env.Kav.IsKes ? "  (KES: avp.com)" : "  (KIS: avp.exe)"));
            }

            Console.WriteLine();
            Console.WriteLine("--- 1С:Предприятие ---");
            foreach (var root in ProgramFilesRoots())
            {
                var v8 = Path.Combine(root, "1cv8");
                if (!Directory.Exists(v8)) continue;
                foreach (var dir in Directory.GetDirectories(v8))
                {
                    var bin = Path.Combine(dir, "bin");
                    if (Directory.Exists(bin)) env.OneCBinDirs.Add(bin);
                }
                var srvinfo = Path.Combine(v8, "srvinfo");
                if (Directory.Exists(srvinfo)) env.OneCDataDirs.Add(srvinfo);
            }
            foreach (var d in env.OneCBinDirs.Distinct(StringComparer.OrdinalIgnoreCase))
                Console.WriteLine("Каталог 1С (bin): " + d);
            foreach (var d in env.OneCDataDirs)
                Console.WriteLine("Каталог кластера 1С (srvinfo): " + d);
            if (env.OneCBinDirs.Count == 0) Console.WriteLine("Установки 1С не найдены в стандартных путях.");

            env.RunningOneC = RunningProcesses(OneCProcesses);
            Console.WriteLine("Запущенные процессы 1С: " + (env.RunningOneC.Count > 0 ? string.Join(", ", env.RunningOneC) : "нет"));

            Console.WriteLine();
            Console.WriteLine("--- Microsoft SQL Server ---");
            foreach (var inst in SqlInstances())
            {
                Console.WriteLine("Экземпляр: " + inst.Name);
                if (!string.IsNullOrEmpty(inst.BinRoot))
                {
                    env.SqlBinDirs.Add(inst.BinRoot);
                    Console.WriteLine("  BinRoot:  " + inst.BinRoot);
                }
                if (!string.IsNullOrEmpty(inst.DataRoot))
                {
                    env.SqlDataDirs.Add(inst.DataRoot);
                    Console.WriteLine("  DataRoot: " + inst.DataRoot);
                }
            }
            if (env.SqlBinDirs.Count == 0 && env.SqlDataDirs.Count == 0)
                Console.WriteLine("Экземпляры MS SQL Server не найдены.");

            env.RunningSql = RunningProcesses(SqlProcesses);
            Console.WriteLine("Запущенные процессы SQL: " + (env.RunningSql.Count > 0 ? string.Join(", ", env.RunningSql) : "нет"));

            return env;
        }

        private static void BuildReport(Environment1 env)
        {
            Directory.CreateDirectory(ReportDir);
            var path = Path.Combine(ReportDir, "KES_recommendations.txt");
            var sb = new StringBuilder();

            sb.AppendLine("KES Tuner " + AppVersion + " - рекомендации для Kaspersky");
            sb.AppendLine("Дата: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            sb.AppendLine("Продукт: " + (env.Kav == null ? "не найден" : env.Kav.ProductName));
            sb.AppendLine(new string('=', 70));
            sb.AppendLine();
            sb.AppendLine("1. Исключения из проверки файлов (раздел исключений Kaspersky:");
            sb.AppendLine("   KIS: Настройки -> Угрозы и исключения -> Исключения;");
            sb.AppendLine("   KES: Настройки приложения -> Угрозы и исключения (Threats and exclusions)):");
            foreach (var d in env.OneCBinDirs.Concat(env.OneCDataDirs)
                                  .Concat(env.SqlBinDirs).Concat(env.SqlDataDirs).Distinct(StringComparer.OrdinalIgnoreCase))
                sb.AppendLine("   - " + d + "  (вместе с подкаталогами)");
            sb.AppendLine("   - Файлы баз данных: *.mdf, *.ldf, *.ndf, *.bak (каталоги данных MS SQL)");
            sb.AppendLine("   - Файлы 1С: *.1CD, *.cf, *.dt (каталоги информационных баз)");
            sb.AppendLine();
            sb.AppendLine("2. Доверенные процессы (исключить из проверки активности и сетевого трафика):");
            foreach (var p in OneCProcesses.Concat(SqlProcesses)) sb.AppendLine("   - " + p);
            sb.AppendLine();
            sb.AppendLine("3. Сетевые порты, рекомендуется исключить из проверки трафика:");
            foreach (var p in Ports) sb.AppendLine("   - " + p);
            sb.AppendLine("   Порты проверяйте по своей конфигурации кластера 1С (ragent, rmngr, rphost, RAS).");
            sb.AppendLine();
            sb.AppendLine("4. Дополнительно:");
            sb.AppendLine("   - Отключить проверку съёмных носителей на сервере, если он не используется для обмена файлами");
            sb.AppendLine("   - Проверку по расписанию выполнять ночью, вне рабочего времени 1С");
            sb.AppendLine("   - Не отключать защиту от шифровальщиков для каталогов данных");
            sb.AppendLine("   - Обновления баз: автоматически, но не в часы пиковой нагрузки");
            sb.AppendLine();
            sb.AppendLine("Применение: исключения вносятся в интерфейсе Kaspersky по этому отчёту.");
            sb.AppendLine("Если продукт управляется Kaspersky Security Center, эти настройки лучше задать политикой.");

            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
            Console.WriteLine();
            Console.WriteLine("Отчёт сохранён: " + path);
        }

        private static void KavStatus(Environment1 env)
        {
            if (env.Kav == null) { Console.WriteLine("Kaspersky не найден."); return; }
            Console.WriteLine();
            Console.WriteLine("--- Статус (" + Path.GetFileName(env.Kav.CommandExe) + " STATUS) ---");
            RunKav(env.Kav, "STATUS");
        }

        private static void KavBackup(Environment1 env)
        {
            if (env.Kav == null) { Console.WriteLine("Kaspersky не найден."); return; }
            if (!env.Kav.IsKes)
            {
                Console.WriteLine("Команда EXPORT через командную строку описана для KES (avp.com).");
                Console.WriteLine("Для KIS сделайте резервную копию из интерфейса: Настройки -> Управление настройками -> Экспорт.");
                return;
            }

            Console.WriteLine();
            Console.WriteLine("--- Список профилей для EXPORT ---");
            RunKav(env.Kav, "HELP EXPORT");

            Console.Write("Введите имя профиля (например, из списка выше): ");
            var profile = (Console.ReadLine() ?? "").Trim();
            if (profile.Length == 0 || profile.Any(c => !(char.IsLetterOrDigit(c) || c == '_' || c == '-')))
            {
                Console.WriteLine("Некорректное имя профиля.");
                return;
            }

            // Файл сохраняем в ProgramData: EXPORT из каталога установки блокируется самозащитой KES.
            Directory.CreateDirectory(ReportDir);
            var file = Path.Combine(ReportDir, "KES_" + profile + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".xml");
            RunKav(env.Kav, "EXPORT " + profile + " \"" + file + "\"");
            if (File.Exists(file)) Console.WriteLine("Резервная копия сохранена: " + file);
            else Console.WriteLine("Файл не создан. Если включена защита паролем, EXPORT может требовать учётные данные.");
        }

        private static void ApplyWindowsTuning()
        {
            Console.WriteLine();
            Console.WriteLine("--- Оптимизация Windows для сервера ---");

            // Высокая производительность: 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c
            RunQuiet("powercfg", "/setactive 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", "План электропитания: высокая производительность");
            RunQuiet("powercfg", "/change standby-timeout-ac 0", "Спящий режим от сети отключён");
            RunQuiet("powercfg", "/hibernate off", "Гибернация отключена");

            Console.WriteLine("Готово. Исключения Kaspersky смотрите в отчёте KES_recommendations.txt.");
        }

        // ---------- Kaspersky helpers ----------

        private static KavInstall FindKavInstall()
        {
            // 1. Реестр (KIS и KES). Ищем по префиксу DisplayName.
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                using (var uninstall = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"))
                {
                    if (uninstall == null) continue;
                    foreach (var name in uninstall.GetSubKeyNames())
                    {
                        using (var k = uninstall.OpenSubKey(name))
                        {
                            var display = k?.GetValue("DisplayName") as string;
                            if (display == null || !KasperskyProductPrefixes.Any(p =>
                                    display.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
                                continue;

                            var loc = (k.GetValue("InstallLocation") as string)?.TrimEnd('\\');
                            var install = BuildInstall(display, loc);
                            if (install != null) return install;
                        }
                    }
                }
            }

            // 2. Запасной вариант: каталоги Kaspersky Lab (KES.*, KIS*, Kaspersky*), где есть avp.com или avp.exe.
            foreach (var root in ProgramFilesRoots())
            {
                var kl = Path.Combine(root, "Kaspersky Lab");
                if (!Directory.Exists(kl)) continue;
                foreach (var dir in Directory.GetDirectories(kl))
                {
                    var install = BuildInstall(Path.GetFileName(dir), dir);
                    if (install != null) return install;
                }
            }
            return null;
        }

        private static KavInstall BuildInstall(string productName, string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;

            // KES использует avp.com, KIS - avp.exe. Приоритет у avp.com.
            var com = Path.Combine(dir, "avp.com");
            var exe = Path.Combine(dir, "avp.exe");
            if (File.Exists(com))
                return new KavInstall { ProductName = productName, Dir = dir, CommandExe = com, IsKes = true };
            if (File.Exists(exe))
                return new KavInstall { ProductName = productName, Dir = dir, CommandExe = exe, IsKes = false };
            return null;
        }

        private static void RunKav(KavInstall kav, string arguments)
        {
            try
            {
                var psi = new ProcessStartInfo(kav.CommandExe, arguments)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WorkingDirectory = Path.GetTempPath()
                };
                using (var p = Process.Start(psi))
                {
                    var stdout = p.StandardOutput.ReadToEnd();
                    var stderr = p.StandardError.ReadToEnd();
                    p.WaitForExit();
                    if (!string.IsNullOrWhiteSpace(stdout)) Console.WriteLine(stdout.Trim());
                    if (!string.IsNullOrWhiteSpace(stderr)) Console.WriteLine(stderr.Trim());
                    Console.WriteLine("Код возврата: " + p.ExitCode);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("Не удалось выполнить команду: " + ex.Message);
            }
        }

        // ---------- common helpers ----------

        private static bool IsAdministrator()
        {
            using (var identity = WindowsIdentity.GetCurrent())
            {
                return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            }
        }

        private static IEnumerable<string> ProgramFilesRoots()
        {
            var roots = new List<string>
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
            };
            return roots.Where(r => !string.IsNullOrEmpty(r) && Directory.Exists(r)).Distinct(StringComparer.OrdinalIgnoreCase);
        }

        private sealed class SqlInstance
        {
            public string Name;
            public string BinRoot;
            public string DataRoot;
        }

        private static IEnumerable<SqlInstance> SqlInstances()
        {
            var result = new List<SqlInstance>();
            using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (var names = root.OpenSubKey(@"SOFTWARE\Microsoft\Microsoft SQL Server\Instance Names\SQL"))
            {
                if (names == null) return result;
                foreach (var instName in names.GetValueNames())
                {
                    var instanceId = names.GetValue(instName) as string;
                    if (string.IsNullOrEmpty(instanceId)) continue;
                    using (var setup = root.OpenSubKey(
                        @"SOFTWARE\Microsoft\Microsoft SQL Server\" + instanceId + @"\Setup"))
                    {
                        result.Add(new SqlInstance
                        {
                            Name = instName,
                            BinRoot = setup?.GetValue("SQLBinRoot") as string,
                            DataRoot = setup?.GetValue("SQLDataRoot") as string
                        });
                    }
                }
            }
            return result;
        }

        private static List<string> RunningProcesses(string[] exeNames)
        {
            var found = new List<string>();
            foreach (var exe in exeNames)
            {
                var name = Path.GetFileNameWithoutExtension(exe);
                try
                {
                    if (Process.GetProcessesByName(name).Length > 0) found.Add(exe);
                }
                catch
                {
                    // процесс мог завершиться во время проверки
                }
            }
            return found;
        }

        private static void RunQuiet(string file, string args, string okText)
        {
            try
            {
                var psi = new ProcessStartInfo(file, args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (var p = Process.Start(psi))
                {
                    p.StandardOutput.ReadToEnd();
                    p.StandardError.ReadToEnd();
                    p.WaitForExit();
                    Console.WriteLine((p.ExitCode == 0 ? "[OK] " : "[!!] ") + okText);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("[!!] " + okText + ": " + ex.Message);
            }
        }
    }
}
