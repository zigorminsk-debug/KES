using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace KesTuner
{
    // Работа с кластером 1С через rac.exe (RAS). Синтаксис: rac <хост:порт> <объект> <команда>.
    // Формат вывода зависит от версии платформы: сырой вывод пишется в журнал для диагностики.
    public static class Rac
    {
        public static string FindExe(IEnumerable<string> binDirs)
        {
            foreach (var dir in binDirs)
            {
                var p = Path.Combine(dir, "rac.exe");
                if (File.Exists(p)) return p;
            }
            return null;
        }

        private static string Auth(string user, string pwd)
        {
            if (string.IsNullOrEmpty(user)) return "";
            return " --cluster-user=\"" + user + "\" --cluster-pwd=\"" + (pwd ?? "") + "\"";
        }

        private static List<Dictionary<string, string>> Exec(string rac, string args, List<string> log, string what)
        {
            var res = ProcessRunner.Run(rac, args, 60000, Util.Oem());
            if (res.StartError != null || res.TimedOut || res.ExitCode != 0)
            {
                // В журнал пишем только описание действия, без аргументов с паролем
                var reason = res.StartError ?? (res.TimedOut ? "таймаут" : (res.Error + " " + res.Output).Trim());
                log.Add("rac (" + what + ") не выполнен: " + reason);
                return new List<Dictionary<string, string>>();
            }
            return Parsers.ParseKeyValueBlocks(res.Output);
        }

        public static List<RacCluster> Clusters(string rac, string ras, List<string> log)
        {
            var result = new List<RacCluster>();
            foreach (var b in Exec(rac, "\"" + ras + "\" cluster list", log, "cluster list"))
            {
                int port;
                int.TryParse(Get(b, "port"), out port);
                result.Add(new RacCluster
                {
                    Id = Get(b, "cluster"),
                    Host = Get(b, "host"),
                    Port = port,
                    Name = Get(b, "name")
                });
            }
            log.Add("Кластеров 1С через RAS: " + result.Count);
            return result;
        }

        public static List<RacInfobase> Infobases(string rac, string ras, string clusterId, string user, string pwd, List<string> log)
        {
            var result = new List<RacInfobase>();
            var list = Exec(rac, "\"" + ras + "\" infobase --cluster=" + clusterId + Auth(user, pwd) + " summary list", log, "infobase summary list");
            foreach (var b in list)
            {
                var id = Get(b, "infobase");
                if (id.Length == 0) continue;

                // Подробности базы: СУБД, сервер БД, имя БД в SQL
                var info = Exec(rac, "\"" + ras + "\" infobase --cluster=" + clusterId + Auth(user, pwd) +
                                     " info --infobase=" + id, log, "infobase info");
                var details = info.FirstOrDefault() ?? new Dictionary<string, string>();
                result.Add(new RacInfobase
                {
                    ClusterId = clusterId,
                    Name = Get(b, "name"),
                    Dbms = Get(details, "dbms"),
                    DbServer = Get(details, "db-server"),
                    DbName = Get(details, "db-name")
                });
            }
            log.Add("Баз 1С в кластере " + clusterId + ": " + result.Count);
            return result;
        }

        private static string Get(Dictionary<string, string> d, string key)
        {
            string v;
            return d.TryGetValue(key, out v) ? v : "";
        }
    }
}
