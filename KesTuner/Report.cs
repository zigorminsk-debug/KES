using System;
using System.IO;
using System.Text;

namespace KesTuner
{
    internal static class Report
    {
        public static string Dir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "KesTuner"); }
        }

        // Возвращает пути: [0] TXT-отчёт с инструкцией и журналом, [1] CSV-список для вставки
        public static string[] Write(DiscoveryResult r)
        {
            Directory.CreateDirectory(Dir);
            var ts = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var txt = Path.Combine(Dir, "KES_report_" + ts + ".txt");
            var csv = Path.Combine(Dir, "KES_paste_list_" + ts + ".csv");

            var log = new StringBuilder();
            log.AppendLine();
            log.AppendLine("=== ЖУРНАЛ ===");
            foreach (var line in r.Log) log.AppendLine(line);

            File.WriteAllText(txt, Instructions.Text(r) + log, new UTF8Encoding(true));

            var sb = new StringBuilder();
            sb.AppendLine("Категория;Значение;Примечание");
            foreach (var it in r.Items)
                sb.AppendLine(Csv(it.Category) + ";" + Csv(it.Value) + ";" + Csv(it.Note));
            File.WriteAllText(csv, sb.ToString(), new UTF8Encoding(true));

            return new[] { txt, csv };
        }

        private static string Csv(string s)
        {
            return "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
        }
    }
}
