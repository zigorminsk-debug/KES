using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace KesTuner
{
    // Чистые функции разбора текста. Покрыты тестами, не требуют Windows-окружения.
    public static class Parsers
    {
        // Файл ibases.v8i: секции [Имя базы] и строки Connect=...
        public static List<OneCBaseInfo> ParseIbases(IEnumerable<string> lines, string owner)
        {
            var list = new List<OneCBaseInfo>();
            string currentName = null;
            foreach (var raw in lines)
            {
                var line = (raw ?? "").Trim();
                if (line.Length == 0) continue;
                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    currentName = line.Substring(1, line.Length - 2);
                    continue;
                }
                if (!line.StartsWith("Connect=", StringComparison.OrdinalIgnoreCase)) continue;

                var b = ParseConnect(line.Substring("Connect=".Length));
                if (b == null) continue;
                b.Name = currentName ?? "(без имени)";
                b.Owner = owner ?? "";
                list.Add(b);
            }
            return list;
        }

        public static OneCBaseInfo ParseConnect(string connect)
        {
            var fm = Regex.Match(connect ?? "", "File=\"([^\"]+)\"", RegexOptions.IgnoreCase);
            if (fm.Success)
            {
                return new OneCBaseInfo
                {
                    Kind = "файловая",
                    Path = fm.Groups[1].Value.TrimEnd('\\')
                };
            }

            var sm = Regex.Match(connect ?? "", "Srvr=\"([^\"]+)\";\\s*Ref=\"([^\"]+)\"", RegexOptions.IgnoreCase);
            if (sm.Success)
            {
                return new OneCBaseInfo
                {
                    Kind = "клиент-серверная",
                    Server = sm.Groups[1].Value,
                    Ref = sm.Groups[2].Value
                };
            }
            return null;
        }

        // Вывод rac: блоки «ключ : значение», блоки разделены пустой строкой
        public static List<Dictionary<string, string>> ParseKeyValueBlocks(string text)
        {
            var blocks = new List<Dictionary<string, string>>();
            var cur = new Dictionary<string, string>(Util.Ic);
            foreach (var raw in (text ?? "").Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
            {
                var line = raw.Trim();
                if (line.Length == 0)
                {
                    if (cur.Count > 0) { blocks.Add(cur); cur = new Dictionary<string, string>(Util.Ic); }
                    continue;
                }
                int idx = line.IndexOf(':');
                if (idx <= 0) continue;
                var key = line.Substring(0, idx).Trim();
                var val = line.Substring(idx + 1).Trim();
                if (!cur.ContainsKey(key)) cur[key] = val;
            }
            if (cur.Count > 0) blocks.Add(cur);
            return blocks;
        }

        // Вывод sc query: строки SERVICE_NAME: имя
        public static List<string> ParseScServiceNames(string text)
        {
            var names = new List<string>();
            foreach (Match m in Regex.Matches(text ?? "", @"SERVICE_NAME:\s*(.+)"))
                names.Add(m.Groups[1].Value.Trim());
            return names;
        }

        // Вывод sc qc: BINARY_PATH_NAME : "C:\...\ragent.exe" -d ... или без кавычек
        public static string ParseScBinaryPath(string text)
        {
            var m = Regex.Match(text ?? "", @"BINARY_PATH_NAME\s*:\s*(.+)");
            if (!m.Success) return null;
            var value = m.Groups[1].Value.Trim();
            var exeEnd = value.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exeEnd < 0) return value.Trim('"');
            var path = value.Substring(0, exeEnd + 4).Trim().Trim('"');
            return path.Length == 0 ? null : path;
        }

        // Вывод sc query: STATE : 4  RUNNING
        public static string ParseScState(string text)
        {
            var m = Regex.Match(text ?? "", @"STATE\s*:\s*\d+\s+(\w+)");
            return m.Success ? m.Groups[1].Value : null;
        }
    }
}
