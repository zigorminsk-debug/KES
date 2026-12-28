using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

namespace KesTuner
{
    public static class Report
    {
        public static string Dir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "KesTuner"); }
        }

        // [0] TXT-отчёт с инструкцией и журналом, [1] CSV-список для вставки, [2] HTML-отчёт
        public static string[] Write(DiscoveryResult r)
        {
            Directory.CreateDirectory(Dir);
            var ts = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var txt = Path.Combine(Dir, "KES_report_" + ts + ".txt");
            var csv = Path.Combine(Dir, "KES_paste_list_" + ts + ".csv");
            var html = Path.Combine(Dir, "KES_report_" + ts + ".html");

            var log = new StringBuilder();
            log.AppendLine();
            log.AppendLine("=== ЖУРНАЛ ===");
            foreach (var line in r.Log) log.AppendLine(line);

            File.WriteAllText(txt, Instructions.Text(r) + log, new UTF8Encoding(true));

            var sb = new StringBuilder();
            sb.AppendLine("Категория;Значение;Примечание");
            foreach (var it in r.Items)
                sb.AppendLine(CsvEscape(it.Category) + ";" + CsvEscape(it.Value) + ";" + CsvEscape(it.Note));
            File.WriteAllText(csv, sb.ToString(), new UTF8Encoding(true));

            File.WriteAllText(html, BuildHtml(r), new UTF8Encoding(true));

            return new[] { txt, csv, html };
        }

        public static string CsvEscape(string s)
        {
            return "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
        }

        public static string BuildHtml(DiscoveryResult r)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<!DOCTYPE html><html lang=\"ru\"><head><meta charset=\"utf-8\">");
            sb.AppendLine("<title>KES Tuner: пути для исключений</title>");
            sb.AppendLine("<style>body{font-family:Segoe UI,Arial,sans-serif;margin:24px}pre{background:#f4f4f4;padding:10px;" +
                          "user-select:all;white-space:pre-wrap}h2{margin-top:28px;color:#234}.note{color:#666;font-size:90%}</style>");
            sb.AppendLine("</head><body>");
            sb.AppendLine("<h1>KES Tuner: пути и исключения для Kaspersky</h1>");
            sb.AppendLine("<p class=\"note\">Сформировано " + WebUtility.HtmlEncode(DateTime.Now.ToString("yyyy-MM-dd HH:mm")) +
                          ". Выделите текст в блоке (двойной щелчок или Ctrl+A внутри блока) и скопируйте в KES.</p>");

            foreach (var g in r.Items.GroupBy(i => i.Category))
            {
                sb.AppendLine("<h2>" + WebUtility.HtmlEncode(g.Key) + "</h2>");
                sb.AppendLine("<pre>");
                foreach (var it in g)
                {
                    sb.Append(WebUtility.HtmlEncode(it.Value));
                    if (!string.IsNullOrEmpty(it.Note)) sb.Append("    <span class=\"note\">" + WebUtility.HtmlEncode(it.Note) + "</span>");
                    sb.AppendLine();
                }
                sb.AppendLine("</pre>");
            }

            sb.AppendLine("<h2>Журнал</h2><pre>");
            foreach (var line in r.Log) sb.AppendLine(WebUtility.HtmlEncode(line));
            sb.AppendLine("</pre></body></html>");
            return sb.ToString();
        }
    }
}
