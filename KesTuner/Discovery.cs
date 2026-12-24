using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Win32;

namespace KesTuner
{
    internal sealed class DiscoveryOptions
    {
        public string SqlLogin = "";
        public string SqlPassword = "";
        public bool UseWindowsAuth;
        public List<string> ExtraSqlServers = new List<string>();
        public List<string> OneCSearchRoots = new List<string>();
    }

    internal sealed class DiscoveryResult
    {
        public KavInfo Kav;
        public List<string> OneCBinDirs = new List<string>();
        public List<string> OneCSrvInfoDirs = new List<string>();
        public List<string> OneCExePaths = new List<string>();
        public List<OneCBaseInfo> OneCBases = new List<OneCBaseInfo>();
        public List<SqlInstanceInfo> SqlInstances = new List<SqlInstanceInfo>();
        public List<string> SqlExePaths = new List<string>();
        public List<PathItem> Items = new List<PathItem>();
        public List<string> Log = new List<string>();
    }

    internal static class Discovery
    {
        public static readonly string[] OneCExeNames =
        {
            "ragent.exe", "rphost.exe", "rmngr.exe", "1cv8.exe", "1cv8c.exe", "dbgs.exe"
        };

        public static readonly string[] SqlExeNames =
        {
            "sqlservr.exe", "sqlagent.exe", "sqlwriter.exe", "sqlbrowser.exe"
        };

        public static readonly string[] Masks =
        {
            "*.mdf", "*.ndf", "*.ldf", "*.bak", "*.trn", "*.1CD", "*.cf", "*.dt"
        };

        // Порт и пояснение. Диапазоны 1С проверьте по своему кластеру (ragent / rmngr / RAS).
        public static readonly string[][] Ports =
        {
            new[] { "1433", "MS SQL Server (TCP)" },
            new[] { "1434 (UDP)", "SQL Server Browser" },
            new[] { "1540-1541", "1С кластер: ragent / rmngr (проверьте по своей конфигурации)" },
            new[] { "1560-1591", "1С рабочие процессы rphost (проверьте диапазон в кластере)" },
            new[] { "2500-2512", "1С RAS и клиентские соединения (проверьте)" }
        };

        public static DiscoveryResult Run(DiscoveryOptions opt)
        {
            var r = new DiscoveryResult();
            r.Kav = KavLocator.Find(r.Log);
            FindOneC(r);
            FindOneCBases(r, opt);
            FindSql(r, opt);
            BuildItems(r);
            r.Log.Add("Пунктов для вставки: " + r.Items.Count);
            return r;
        }

        // ---------------- 1С ----------------

        private static void FindOneC(DiscoveryResult r)
        {
            foreach (var root in Util.ProgramFilesRoots())
            {
                var v8 = Path.Combine(root, "1cv8");
                if (!Directory.Exists(v8)) continue;

                foreach (var dir in Util.SafeDirs(v8))
                {
                    var bin = Path.Combine(dir, "bin");
                    if (Directory.Exists(bin)) r.OneCBinDirs.Add(bin);
                }
                var srv = Path.Combine(v8, "srvinfo");
                if (Directory.Exists(srv)) r.OneCSrvInfoDirs.Add(srv);
            }
            r.OneCBinDirs = r.OneCBinDirs.Distinct(Util.Ic).ToList();
            r.Log.Add("Каталогов bin 1С: " + r.OneCBinDirs.Count);

            foreach (var bin in r.OneCBinDirs)
                foreach (var exe in OneCExeNames)
                {
                    var p = Path.Combine(bin, exe);
                    if (File.Exists(p)) r.OneCExePaths.Add(p);
                }

            foreach (var exe in OneCExeNames)
                r.OneCExePaths.AddRange(RunningPaths(exe));

            r.OneCExePaths = r.OneCExePaths.Distinct(Util.Ic).ToList();
        }

        private static void FindOneCBases(DiscoveryResult r, DiscoveryOptions opt)
        {
            // Список баз 1С (ibases.v8i) каждого пользователя: файловые и клиент-серверные базы
            var usersRoot = Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            if (!string.IsNullOrEmpty(usersRoot) && Directory.Exists(usersRoot))
            {
                foreach (var userDir in Util.SafeDirs(usersRoot))
                {
                    var user = Path.GetFileName(userDir);
                    if (Util.Ic.Equals(user, "Public") || Util.Ic.Equals(user, "Default") ||
                        Util.Ic.Equals(user, "Default User") || Util.Ic.Equals(user, "All Users"))
                        continue;

                    var file = Path.Combine(userDir, "AppData", "Roaming", "1C", "1CEStart", "ibases.v8i");
                    if (File.Exists(file)) ParseIbases(file, user, r);
                }
            }

            // Ручные корни: поиск файлов 1Cv8.1CD
            foreach (var root in opt.OneCSearchRoots)
            {
                if (!Directory.Exists(root))
                {
                    r.Log.Add("Папка для поиска не найдена: " + root);
                    continue;
                }
                var found = new List<string>();
                ScanForOneCd(root, 0, found);
                foreach (var f in found.Distinct(Util.Ic))
                {
                    r.OneCBases.Add(new OneCBaseInfo
                    {
                        Name = Path.GetFileName(f),
                        Kind = "файловая (найдена поиском)",
                        Path = f
                    });
                }
                r.Log.Add("Файловых баз 1С найдено в " + root + ": " + found.Distinct(Util.Ic).Count());
            }
        }

        private static void ParseIbases(string file, string owner, DiscoveryResult r)
        {
            string currentName = null;
            try
            {
                foreach (var raw in File.ReadAllLines(file, Encoding.UTF8))
                {
                    var line = raw.Trim();
                    if (line.StartsWith("[") && line.EndsWith("]"))
                    {
                        currentName = line.Substring(1, line.Length - 2);
                        continue;
                    }
                    if (!line.StartsWith("Connect=", StringComparison.OrdinalIgnoreCase)) continue;

                    var connect = line.Substring("Connect=".Length);
                    var fm = Regex.Match(connect, "File=\"([^\"]+)\"", RegexOptions.IgnoreCase);
                    if (fm.Success)
                    {
                        r.OneCBases.Add(new OneCBaseInfo
                        {
                            Name = currentName ?? "(без имени)",
                            Kind = "файловая",
                            Owner = owner,
                            Path = fm.Groups[1].Value.TrimEnd('\\')
                        });
                        continue;
                    }
                    var sm = Regex.Match(connect, "Srvr=\"([^\"]+)\";\\s*Ref=\"([^\"]+)\"", RegexOptions.IgnoreCase);
                    if (sm.Success)
                    {
                        r.OneCBases.Add(new OneCBaseInfo
                        {
                            Name = currentName ?? "(без имени)",
                            Kind = "клиент-серверная",
                            Owner = owner,
                            Server = sm.Groups[1].Value,
                            Ref = sm.Groups[2].Value
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                r.Log.Add("Не удалось прочитать " + file + ": " + ex.Message);
            }
        }

        private static void ScanForOneCd(string dir, int depth, List<string> found)
        {
            if (depth > 6 || found.Count > 500) return;
            try
            {
                if (Directory.EnumerateFiles(dir, "*.1CD").Any()) found.Add(dir);

                foreach (var sub in Directory.EnumerateDirectories(dir))
                {
                    var name = Path.GetFileName(sub);
                    if (name.StartsWith("$") || Util.Ic.Equals(name, "System Volume Information")) continue;
                    ScanForOneCd(sub, depth + 1, found);
                }
            }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
        }

        // ---------------- SQL ----------------

        private static void FindSql(DiscoveryResult r, DiscoveryOptions opt)
        {
            var machine = Environment.MachineName;

            // Локальные экземпляры из реестра
            using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (var names = root.OpenSubKey(@"SOFTWARE\Microsoft\Microsoft SQL Server\Instance Names\SQL"))
            {
                if (names != null)
                {
                    foreach (var instName in names.GetValueNames())
                    {
                        var instanceId = names.GetValue(instName) as string;
                        if (string.IsNullOrEmpty(instanceId)) continue;

                        var info = new SqlInstanceInfo { Name = instName };
                        info.ServerName = Util.Ic.Equals(instName, "MSSQLSERVER") ? machine : machine + "\\" + instName;

                        using (var setup = root.OpenSubKey(@"SOFTWARE\Microsoft\Microsoft SQL Server\" + instanceId + @"\Setup"))
                        {
                            if (setup != null)
                            {
                                info.BinRoot = Util.S(setup.GetValue("SQLBinRoot"));
                                info.DataRoot = Util.S(setup.GetValue("SQLDataRoot"));
                            }
                        }
                        r.SqlInstances.Add(info);
                    }
                }
            }
            r.Log.Add("Локальных экземпляров SQL в реестре: " + r.SqlInstances.Count);

            // Серверы, указанные вручную
            foreach (var s in opt.ExtraSqlServers)
                r.SqlInstances.Add(new SqlInstanceInfo { Name = "(вручную)", ServerName = s, Manual = true });

            foreach (var info in r.SqlInstances)
                QuerySqlInstance(info, opt, r);

            foreach (var exe in SqlExeNames)
                r.SqlExePaths.AddRange(RunningPaths(exe));
            foreach (var s in r.SqlInstances)
            {
                if (string.IsNullOrEmpty(s.BinRoot)) continue;
                var p = Path.Combine(s.BinRoot, "sqlservr.exe");
                if (File.Exists(p)) r.SqlExePaths.Add(p);
            }
            r.SqlExePaths = r.SqlExePaths.Distinct(Util.Ic).ToList();
        }

        private static void QuerySqlInstance(SqlInstanceInfo info, DiscoveryOptions opt, DiscoveryResult r)
        {
            // Логин пустой или стоит галочка Windows-аутентификации -> интегрированная защита
            bool integrated = opt.UseWindowsAuth || string.IsNullOrWhiteSpace(opt.SqlLogin);

            var csb = new SqlConnectionStringBuilder
            {
                DataSource = info.ServerName,
                InitialCatalog = "master",
                ConnectTimeout = 10,
                Encrypt = true,
                TrustServerCertificate = true,
                IntegratedSecurity = integrated
            };
            if (!integrated)
            {
                csb.UserID = opt.SqlLogin;
                csb.Password = opt.SqlPassword;
            }

            try
            {
                using (var conn = new SqlConnection(csb.ConnectionString))
                {
                    conn.Open();
                    info.Connected = true;
                    info.AuthMode = integrated ? "Windows-аутентификация" : "SQL-логин " + opt.SqlLogin;

                    var props = Query(conn,
                        "SELECT CAST(SERVERPROPERTY('ProductVersion') AS nvarchar(128)), " +
                        "CAST(SERVERPROPERTY('Edition') AS nvarchar(256)), " +
                        "CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS nvarchar(512)), " +
                        "CAST(SERVERPROPERTY('InstanceDefaultLogPath') AS nvarchar(512))");
                    if (props.Count > 0)
                    {
                        info.Version = Util.S(props[0][0]);
                        info.Edition = Util.S(props[0][1]);
                        info.DefaultDataPath = Util.S(props[0][2]);
                        info.DefaultLogPath = Util.S(props[0][3]);
                    }

                    foreach (var row in Query(conn,
                        "SELECT DB_NAME(mf.database_id), mf.physical_name, mf.type_desc " +
                        "FROM sys.master_files AS mf ORDER BY 1, 2"))
                    {
                        info.Files.Add(new SqlFileInfo
                        {
                            Database = Util.S(row[0]),
                            Path = Util.S(row[1]),
                            Type = Util.S(row[2])
                        });
                    }

                    foreach (var row in Query(conn,
                        "SELECT name, state_desc, recovery_model_desc FROM sys.databases ORDER BY name"))
                    {
                        info.Databases.Add(Util.S(row[0]) + " [" + Util.S(row[1]) + ", модель восстановления: " + Util.S(row[2]) + "]");
                    }

                    try
                    {
                        foreach (var row in Query(conn,
                            "SELECT DISTINCT TOP (1000) bmf.physical_device_name " +
                            "FROM msdb.dbo.backupmediafamily AS bmf " +
                            "WHERE bmf.physical_device_name IS NOT NULL"))
                        {
                            info.Backups.Add(Util.S(row[0]));
                        }
                    }
                    catch (SqlException ex)
                    {
                        r.Log.Add(info.ServerName + ": история бэкапов msdb недоступна (" + ex.Message + ")");
                    }
                }
                r.Log.Add("SQL подключено: " + info.ServerName + " (" + info.AuthMode + "), файлов: " + info.Files.Count);
            }
            catch (Exception ex)
            {
                info.Error = ex.Message;
                r.Log.Add("SQL НЕ подключено: " + info.ServerName + " — " + ex.Message);
            }
        }

        private static List<object[]> Query(SqlConnection conn, string sql)
        {
            var rows = new List<object[]>();
            using (var cmd = new SqlCommand(sql, conn) { CommandTimeout = 30 })
            using (var rd = cmd.ExecuteReader())
            {
                while (rd.Read())
                {
                    var row = new object[rd.FieldCount];
                    rd.GetValues(row);
                    rows.Add(row);
                }
            }
            return rows;
        }

        // ---------------- общие ----------------

        private static IEnumerable<string> RunningPaths(string exeName)
        {
            var list = new List<string>();
            foreach (var p in SafeProcesses(exeName))
            {
                try
                {
                    var f = p.MainModule == null ? null : p.MainModule.FileName;
                    if (!string.IsNullOrEmpty(f)) list.Add(f);
                }
                catch (Exception) { }
                finally { p.Dispose(); }
            }
            return list;
        }

        private static Process[] SafeProcesses(string exeName)
        {
            try { return Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exeName)); }
            catch (Exception) { return new Process[0]; }
        }

        // ---------------- пункты для вставки ----------------

        private static void BuildItems(DiscoveryResult r)
        {
            var seen = new HashSet<string>(Util.Ic);

            if (r.Kav != null)
            {
                Add(r, seen, "Справка: Kaspersky (НЕ исключать)", r.Kav.Dir, "Папка установки. В исключения не добавлять.");
                Add(r, seen, "Справка: Kaspersky (НЕ исключать)", r.Kav.CommandExe, "Командный файл для STATUS / EXPORT (вкладка 4).");
            }

            foreach (var bin in r.OneCBinDirs)
                Add(r, seen, "1С: папка bin (исключить папку)", bin, "Исполняемые файлы 1С. Опция: вместе с подкаталогами.");

            foreach (var srv in r.OneCSrvInfoDirs)
                Add(r, seen, "1С: кластер srvinfo (исключить папку)", srv, "Данные кластера 1С (reg_*). Опция: вместе с подкаталогами.");

            foreach (var exe in r.OneCExePaths)
                Add(r, seen, "1С: процесс (полный путь)", exe,
                    "Исключение процесса. Снять проверку файловой и сетевой активности, если такие пункты есть.");

            foreach (var b in r.OneCBases)
            {
                if (!string.IsNullOrEmpty(b.Path))
                    Add(r, seen, "1С: файловая база (папка)", b.Path,
                        b.Name + " · " + b.Kind + (string.IsNullOrEmpty(b.Owner) ? "" : " · пользователь " + b.Owner));
                else
                    Add(r, seen, "1С: серверная база (справка)", "Srvr=\"" + b.Server + "\";Ref=\"" + b.Ref + "\"",
                        b.Name + ". Данные лежат в SQL: см. раздел SQL ниже.");
            }

            var folderDbs = new Dictionary<string, List<string>>(Util.Ic);
            var backupFolders = new Dictionary<string, List<string>>(Util.Ic);

            foreach (var s in r.SqlInstances)
            {
                var title = s.Name + " @ " + s.ServerName;

                if (!s.Connected)
                {
                    Add(r, seen, "SQL: ошибка подключения (справка)", s.ServerName, s.Error ?? "нет данных");
                    continue;
                }

                if (!string.IsNullOrEmpty(s.BinRoot))
                    Add(r, seen, "SQL: папка бинарников (исключить папку)", s.BinRoot, title + ". Исполняемые файлы SQL Server.");
                if (!string.IsNullOrEmpty(s.DefaultDataPath))
                    Add(r, seen, "SQL: папка данных по умолчанию", s.DefaultDataPath, title);
                if (!string.IsNullOrEmpty(s.DefaultLogPath))
                    Add(r, seen, "SQL: папка логов по умолчанию", s.DefaultLogPath, title);
                if (!string.IsNullOrEmpty(s.DataRoot))
                    Add(r, seen, "SQL: папка данных (реестр)", s.DataRoot, title);

                foreach (var f in s.Files)
                {
                    var folder = Path.GetDirectoryName(f.Path);
                    if (string.IsNullOrEmpty(folder)) continue;
                    List<string> dbs;
                    if (!folderDbs.TryGetValue(folder, out dbs)) { dbs = new List<string>(); folderDbs[folder] = dbs; }
                    if (!dbs.Contains(f.Database)) dbs.Add(f.Database);
                }

                foreach (var bk in s.Backups)
                {
                    var folder = Path.GetDirectoryName(bk);
                    if (string.IsNullOrEmpty(folder)) continue;
                    List<string> list;
                    if (!backupFolders.TryGetValue(folder, out list)) { list = new List<string>(); backupFolders[folder] = list; }
                    if (!list.Contains(s.Name)) list.Add(s.Name);
                }

                foreach (var db in s.Databases)
                    Add(r, seen, "SQL: базы (справка)", db, title);
            }

            foreach (var kv in folderDbs)
                Add(r, seen, "SQL: папка файлов БД (*.mdf, *.ndf, *.ldf)", kv.Key,
                    "Базы: " + string.Join(", ", kv.Value) + ". Опция: вместе с подкаталогами.");

            foreach (var kv in backupFolders)
                Add(r, seen, "SQL: папка бэкапов (по истории msdb)", kv.Key,
                    "Экземпляры: " + string.Join(", ", kv.Value) + ". Также папка бэкапов 1С, если она совпадает.");

            foreach (var exe in r.SqlExePaths)
                Add(r, seen, "SQL: процесс (полный путь)", exe,
                    "Исключение процесса SQL Server. Снять проверку файловой и сетевой активности, если такие пункты есть.");

            foreach (var m in Masks)
                Add(r, seen, "Маска файлов (только внутри папок выше)", m,
                    "Не добавлять глобально. Применять только в папках из списка.");

            foreach (var p in Ports)
                Add(r, seen, "Порт / протокол (только при блокировке)", p[0], p[1] + ". Добавлять, только если KES блокирует трафик.");
        }

        private static void Add(DiscoveryResult r, HashSet<string> seen, string category, string value, string note)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            if (!seen.Add(category + "|" + value)) return;
            r.Items.Add(new PathItem { Category = category, Value = value, Note = note ?? "" });
        }
    }
}
