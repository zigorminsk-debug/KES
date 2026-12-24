using System;
using System.Diagnostics;
using System.Text;

namespace KesTuner
{
    internal static class WindowsTuning
    {
        public static string Apply()
        {
            var sb = new StringBuilder();
            sb.AppendLine(Run("powercfg", "/setactive 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", "План электропитания: высокая производительность"));
            sb.AppendLine(Run("powercfg", "/change standby-timeout-ac 0", "Спящий режим от сети отключён"));
            sb.AppendLine(Run("powercfg", "/hibernate off", "Гибернация отключена"));
            sb.AppendLine();
            sb.AppendLine("Исключения Kaspersky смотрите во вкладке 2 и в инструкции (вкладка 3).");
            return sb.ToString();
        }

        private static string Run(string file, string args, string title)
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
                    return (p.ExitCode == 0 ? "[OK] " : "[!!] ") + title;
                }
            }
            catch (Exception ex)
            {
                return "[!!] " + title + ": " + ex.Message;
            }
        }
    }
}
