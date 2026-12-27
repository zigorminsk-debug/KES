using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace KesTuner
{
    // Профиль сохраняет только несекретные поля. Пароли SQL и кластера в файл не пишутся.
    public sealed class SavedProfile
    {
        public string SqlLogin { get; set; } = "";
        public bool UseWindowsAuth { get; set; }
        public bool TrustServerCertificate { get; set; }
        public string RasHost { get; set; } = "localhost:1545";
        public string ClusterUser { get; set; } = "";
        public List<string> ExtraSqlServers { get; set; } = new List<string>();
        public List<string> OneCSearchRoots { get; set; } = new List<string>();
    }

    public static class ProfileStore
    {
        public static string DefaultPath
        {
            get { return Path.Combine(Report.Dir, "profile.json"); }
        }

        public static void Save(SavedProfile profile, string path)
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var json = JsonSerializer.Serialize(profile, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(path, json, new UTF8Encoding(false));
        }

        public static SavedProfile Load(string path)
        {
            if (!File.Exists(path)) return null;
            return JsonSerializer.Deserialize<SavedProfile>(File.ReadAllText(path, Encoding.UTF8));
        }
    }
}
