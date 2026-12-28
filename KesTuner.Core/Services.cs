using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace KesTuner
{
    // Службы 1С и SQL через sc.exe: работает на любой Windows без дополнительных компонентов
    public static class ServiceScanner
    {
        private static readonly Regex Wanted = new Regex(
            @"^(MSSQL\$.+|MSSQLSERVER|SQLAgent\$.+|SQLSERVERAGENT|SQLBrowser|1C:Enterprise.*)$",
            RegexOptions.IgnoreCase);

        public static List<ServiceInfo> Find(List<string> log)
        {
            var list = new List<ServiceInfo>();
            var all = ProcessRunner.Run("sc.exe", "query type= service state= all", 30000, Util.Oem());
            if (all.StartError != null || all.TimedOut)
            {
                log.Add("sc query не выполнен, службы не проверены");
                return list;
            }

            foreach (var name in Parsers.ParseScServiceNames(all.Output))
            {
                if (!Wanted.IsMatch(name)) continue;

                var qc = ProcessRunner.Run("sc.exe", "qc \"" + name + "\"", 15000, Util.Oem());
                var st = ProcessRunner.Run("sc.exe", "query \"" + name + "\"", 15000, Util.Oem());
                list.Add(new ServiceInfo
                {
                    Name = name,
                    BinaryPath = Parsers.ParseScBinaryPath(qc.Output) ?? "",
                    State = Parsers.ParseScState(st.Output) ?? ""
                });
            }
            log.Add("Служб 1С и SQL найдено: " + list.Count);
            return list;
        }
    }
}
