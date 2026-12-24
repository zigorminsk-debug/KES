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

        // Процессы 1С и MS SQL, которые нужно исключить из проверки KIS.
        private static readonly string[] OneCProcesses =
        {
            "ragent.exe", "rphost.exe", "rmngr.exe", "1cv8.exe", "1cv8c.exe", "dbgs.exe"
        };

        private static readonly string[] SqlProcesses =
        {
            "sqlservr.exe", "sqlagent.exe", "sqlwriter.exe", "sqlbrowser.exe", "sqlceip.exe"
        };

        // Сетевые порты 1С и MS SQL (рекомендуется не проверять трафик на этих портах).
        private static readonly string[] Ports =
        {
            "1433 (MS SQL)", "1434/UDP (SQL Browser)",
            "1540-1541 (1C кластер ragent/rmngr)",
            "1560-1591 (1C рабочие серверы и SQL-порты 1С)",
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
                    return RunAll();
                }

                while (true)
                {
                    Console.WriteLine();
                    Console.WriteLine("1 - Обнаружить 1С, MS SQL и Kaspersky");
                    Console.WriteLine("2 - Сформировать рекомендации и отчёт (исключения, порты, процессы)");
                    Console.WriteLine("3 - Применить оптимизации Windows для сервера (план питания, приоритеты)");
                    Console.WriteLine("0 - Выход");
                    Console.Write("Выберите пункт: ");
                    var choice = (Console.ReadLine() ?? "").Trim();

                    switch (choice)
                    {
                        case "1": Detect(); break;
                        case "2": BuildReport(Detect()); break;
                        case "3": ApplyWindowsTuning(); break;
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
            Console.WriteLine("==============================================================");
        }

        private static int RunAll()
        {
            var env = Detect();
            BuildReport(env);
            ApplyWindowsTuning();
            return 0;
        }

        private sealed class Environment1
        {
            public string KisPath;
            public string KavShell;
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
            Console.WriteLine("--- Kaspersky Internet Security ---");
            env.KisPath = FindKisPath();
            if (env.KisPath == null)
            {
                Console.WriteLine("KIS не найден в реестре установленных программ.");
            }
            else
            {
                Console.WriteLine("Путь установки: " + env.KisPath);
                var kav = Path.Combine(env.KisPath, "avp.exe");
                env.KavShell = File.Exists(Path.Combine(env.KisPath, "kavshell.exe"))
                    ? Path.Combine(env.KisPath, "kavshell.exe") : null;
                Console.WriteLine(File.Exists(kav) ? "Найден avp.exe" : "avp.exe не найден (проверьте установку)");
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

            sb.AppendLine("KES Tuner " + AppVersion + " - рекомендации для Kaspersky Internet Security");
            sb.AppendLine("Дата: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            sb.AppendLine(new string('=', 70));
            sb.AppendLine();
            sb.AppendLine("1. Исключения из проверки файлов (Настройки -> Угрозы и исключения -> Исключения):");
            foreach (var d in env.OneCBinDirs.Concat(env.OneCDataDirs)
                                  .Concat(env.SqlBinDirs).Concat(env.SqlDataDirs).Distinct(StringComparer.OrdinalIgnoreCase))
                sb.AppendLine("   - " + d + "  (вместе с подкаталогами)");
            sb.AppendLine("   - Файлы баз данных: *.mdf, *.ldf, *.ndf, *.bak (каталоги данных MS SQL)");
            sb.AppendLine("   - Файлы 1С: *.1CD, *.cf, *.dt (каталоги информационных баз)");
            sb.AppendLine();
            sb.AppendLine("2. Доверенные процессы (не проверять активность и сетевой трафик):");
            foreach (var p in OneCProcesses.Concat(SqlProcesses)) sb.AppendLine("   - " + p);
            sb.AppendLine();
            sb.AppendLine("3. Сетевые порты, которые рекомендуется исключить из проверки трафика:");
            foreach (var p in Ports) sb.AppendLine("   - " + p);
            sb.AppendLine();
            sb.AppendLine("4. Дополнительно:");
            sb.AppendLine("   - Отключить проверку съёмных носителей на сервере, если он не используется для обмена файлами");
            sb.AppendLine("   - Проверку по расписанию выполнять ночью, вне рабочего времени 1С");
            sb.AppendLine("   - Не трогать 'Защиту от шифровальщиков' для каталогов данных - она должна оставаться включённой");
            sb.AppendLine("   - Обновления баз KIS: автоматически, но не в часы пиковой нагрузки");
            sb.AppendLine();
            sb.AppendLine("Применение: KIS не предоставляет публичного API для изменения исключений,");
            sb.AppendLine("поэтому пункты 1-3 вносятся в интерфейсе KIS по этому отчёту.");

            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
            Console.WriteLine();
            Console.WriteLine("Отчёт сохранён: " + path);
        }

        private static void ApplyWindowsTuning()
        {
            Console.WriteLine();
            Console.WriteLine("--- Оптимизация Windows для сервера ---");

            // Высокопроизводительный план электропитания: 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c
            RunQuiet("powercfg", "/setactive 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", "План электропитания: высокая производительность");

            // Отключаем сон/гибернацию диска для серверного режима
            RunQuiet("powercfg", "/change standby-timeout-ac 0", "Отключён спящий режим (от сети)");
            RunQuiet("powercfg", "/hibernate off", "Гибернация отключена");

            Console.WriteLine("Готово. Пункты исключений KIS смотрите в отчёте KES_recommendations.txt.");
        }

        // ---------- helpers ----------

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

        private static string FindKisPath()
        {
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
                            if (display == null || !display.StartsWith("Kaspersky Internet Security", StringComparison.OrdinalIgnoreCase))
                                continue;
                            var loc = k.GetValue("InstallLocation") as string;
                            if (!string.IsNullOrEmpty(loc) && Directory.Exists(loc)) return loc.TrimEnd('\\');
                        }
                    }
                }
            }
            return null;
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
                    // процесс мог завершиться во время проверки - пропускаем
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
