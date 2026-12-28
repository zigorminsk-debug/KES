using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;

namespace KesTuner
{
    // Проверка после настройки: службы, SQL (время отклика), RAS, KES STATUS, скорость чтения базы
    public static class HealthCheck
    {
        public static List<string> Run(DiscoveryResult r, DiscoveryOptions opt)
        {
            var lines = new List<string>();
            if (r == null)
            {
                lines.Add("[!!] Сначала выполните исследование системы (вкладка 1).");
                return lines;
            }

            if (r.Services.Count == 0) lines.Add("[??] Службы 1С и SQL не найдены");
            foreach (var s in r.Services)
            {
                var ok = string.Equals(s.State, "RUNNING", StringComparison.OrdinalIgnoreCase);
                // Служба WID (##WID) — внутренняя база Windows, не SQL Server для 1С: её остановка не ошибка
                var isWid = s.Name.IndexOf("##WID", StringComparison.OrdinalIgnoreCase) >= 0;
                var prefix = ok ? "[OK] " : (isWid ? "[??] " : "[!!] ");
                var note = isWid ? " (внутренняя база Windows WID, не ваш SQL: игнорировать, если не используется)" : "";
                lines.Add(prefix + "Служба " + s.Name + ": " + (string.IsNullOrEmpty(s.State) ? "состояние неизвестно" : s.State) + note);
            }

            foreach (var s in r.SqlInstances)
            {
                if (!s.Connected)
                {
                    lines.Add("[!!] SQL " + s.ServerName + " недоступен: " + (s.Error ?? "нет данных"));
                    continue;
                }
                lines.Add(SqlLatency(s, opt));
            }

            if (r.RacPath != null)
            {
                lines.Add(r.Clusters.Count > 0
                    ? "[OK] RAS отвечает, кластеров: " + r.Clusters.Count
                    : "[!!] RAS не вернул кластеры (проверьте адрес «" + opt.RasHost + "» и порт)");
            }

            if (r.Kav != null)
            {
                lines.Add("[??] KES / KIS STATUS:");
                foreach (var l in KavCommand.Run(r.Kav, "STATUS").Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
                {
                    if (l.Trim().Length > 0) lines.Add("     " + l.Trim());
                }
            }

            var baseFile = FirstOneCdFile(r);
            if (baseFile != null) lines.Add(DiskSpeed(baseFile));
            else lines.Add("[??] Файловая база 1С не найдена: замер скорости диска пропущен");

            return lines;
        }

        private static string SqlLatency(SqlInstanceInfo s, DiscoveryOptions opt)
        {
            try
            {
                using (var conn = SqlConn.Open(s.ServerName, opt.SqlLogin, opt.SqlPassword, opt.UseWindowsAuth, opt.TrustServerCertificate))
                {
                    SqlConn.Query(conn, "SELECT 1");   // прогрев
                    var sw = Stopwatch.StartNew();
                    for (int i = 0; i < 10; i++) SqlConn.Query(conn, "SELECT 1");
                    sw.Stop();
                    var ms = sw.Elapsed.TotalMilliseconds / 10.0;
                    return "[OK] SQL " + s.ServerName + ": среднее время запроса " + ms.ToString("0.0", CultureInfo.InvariantCulture) + " мс";
                }
            }
            catch (Exception ex)
            {
                return "[!!] SQL " + s.ServerName + ": " + ex.Message;
            }
        }

        private static string FirstOneCdFile(DiscoveryResult r)
        {
            foreach (var b in r.OneCBases)
            {
                if (string.IsNullOrEmpty(b.Path) || !Directory.Exists(b.Path)) continue;
                var f = Directory.EnumerateFiles(b.Path, "*.1CD").FirstOrDefault();
                if (f != null) return f;
            }
            return null;
        }

        // Читаем до 64 МБ файла базы и показываем скорость. Файл открывается только для чтения.
        private static string DiskSpeed(string file)
        {
            try
            {
                const int limit = 64 * 1024 * 1024;
                var buffer = new byte[1024 * 1024];
                long total = 0;
                var sw = Stopwatch.StartNew();
                using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, buffer.Length))
                {
                    int n;
                    while (total < limit && (n = fs.Read(buffer, 0, buffer.Length)) > 0) total += n;
                }
                sw.Stop();
                var mbps = (total / 1048576.0) / Math.Max(sw.Elapsed.TotalSeconds, 0.001);
                return "[OK] Чтение файла базы " + Path.GetFileName(file) + ": " +
                       mbps.ToString("0.0", CultureInfo.InvariantCulture) + " МБ/с (" + (total / 1048576) + " МБ)";
            }
            catch (Exception ex)
            {
                return "[!!] Чтение файла базы " + Path.GetFileName(file) + ": " + ex.Message;
            }
        }
    }
}
