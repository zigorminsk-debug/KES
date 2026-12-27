using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;

namespace KesTuner
{
    public static class Util
    {
        public static readonly StringComparer Ic = StringComparer.OrdinalIgnoreCase;

        public static string S(object o)
        {
            return o == null || o == DBNull.Value ? "" : o.ToString();
        }

        // Разделитель «;» или перевод строки. Запятую не используем: в путях Windows она встречается.
        public static List<string> SplitList(string text)
        {
            return (text ?? "")
                .Split(new[] { ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim())
                .Where(x => x.Length > 0)
                .Distinct(Ic)
                .ToList();
        }

        public static List<string> ProgramFilesRoots()
        {
            var roots = new List<string>
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
            };
            return roots.Where(r => !string.IsNullOrEmpty(r) && Directory.Exists(r)).Distinct(Ic).ToList();
        }

        public static IEnumerable<string> SafeDirs(string dir)
        {
            try { return Directory.GetDirectories(dir); }
            catch (Exception) { return new string[0]; }
        }

        public static bool IsAdmin()
        {
            using (var id = WindowsIdentity.GetCurrent())
            {
                return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
            }
        }

        public static Encoding GetCodePage(int codePage)
        {
            try
            {
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                return Encoding.GetEncoding(codePage);
            }
            catch (Exception)
            {
                return Encoding.UTF8;
            }
        }

        // Вывод консольных утилит Windows (avp.com, rac.exe, sc.exe) идёт в OEM-кодировке
        public static Encoding Oem()
        {
            return GetCodePage(866);
        }
    }
}
