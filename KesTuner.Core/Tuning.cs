using System.Text;

namespace KesTuner
{
    public static class WindowsTuning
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
            var res = ProcessRunner.Run(file, args, 60000, Util.Oem());
            if (res.StartError != null) return "[!!] " + title + ": " + res.StartError;
            return (res.ExitCode == 0 ? "[OK] " : "[!!] ") + title;
        }
    }
}
