using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace KesTuner
{
    public static class KavLocator
    {
        private static readonly string[] Prefixes =
        {
            "Kaspersky Internet Security",
            "Kaspersky Endpoint Security"
        };

        public static KavInfo Find(List<string> log)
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
                            var display = k == null ? null : k.GetValue("DisplayName") as string;
                            if (display == null || !Prefixes.Any(p => display.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
                                continue;

                            var loc = k.GetValue("InstallLocation") as string;
                            var info = Build(display, loc == null ? null : loc.TrimEnd('\\'));
                            if (info != null)
                            {
                                log.Add("Kaspersky найден в реестре: " + display);
                                return info;
                            }
                        }
                    }
                }
            }

            // Запасной поиск: Program Files\Kaspersky Lab\*
            foreach (var root in Util.ProgramFilesRoots())
            {
                var kl = Path.Combine(root, "Kaspersky Lab");
                if (!Directory.Exists(kl)) continue;
                foreach (var dir in Util.SafeDirs(kl))
                {
                    var info = Build(Path.GetFileName(dir), dir);
                    if (info != null)
                    {
                        log.Add("Kaspersky найден в каталоге: " + dir);
                        return info;
                    }
                }
            }

            log.Add("Kaspersky (KIS/KES) не найден");
            return null;
        }

        private static KavInfo Build(string productName, string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;

            var com = Path.Combine(dir, "avp.com");   // KES
            var exe = Path.Combine(dir, "avp.exe");   // KIS
            if (File.Exists(com))
                return new KavInfo { ProductName = productName, Dir = dir, CommandExe = com, IsKes = true };
            if (File.Exists(exe))
                return new KavInfo { ProductName = productName, Dir = dir, CommandExe = exe, IsKes = false };
            return null;
        }
    }

    public static class KavCommand
    {
        public static string Run(KavInfo kav, string args)
        {
            var res = ProcessRunner.Run(kav.CommandExe, args, 180000, Util.Oem());
            if (res.TimedOut) return "Таймаут 180 с: процесс остановлен.";
            if (res.StartError != null) return "Не удалось выполнить команду: " + res.StartError;
            return res.Output.Trim() + Environment.NewLine + res.Error.Trim() + Environment.NewLine +
                   "Код возврата: " + res.ExitCode;
        }
    }
}
