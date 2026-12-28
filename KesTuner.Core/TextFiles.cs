using System.IO;
using System.Text;

namespace KesTuner
{
    public static class TextFiles
    {
        // Определяет кодировку: BOM, затем строгий UTF-8, затем Windows-1251 (русские старые файлы 1С)
        public static string Read(string path)
        {
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
                return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            try
            {
                return new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                return Util.GetCodePage(1251).GetString(bytes);
            }
        }
    }
}
