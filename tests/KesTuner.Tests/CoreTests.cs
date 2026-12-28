using System;
using System.IO;
using System.Linq;
using Xunit;

namespace KesTuner.Tests
{
    public class CoreTests
    {
        [Fact]
        public void SplitList_TrimsDedupesAndKeepsCommasInsidePaths()
        {
            var list = Util.SplitList(" D:\\1C ; E:\\Bases,v2 ;d:\\1c\n\n");
            Assert.Equal(new[] { "D:\\1C", "E:\\Bases,v2" }, list);
        }

        [Fact]
        public void CsvEscape_DoublesQuotes()
        {
            Assert.Equal("\"a \"\"b\"\" c\"", Report.CsvEscape("a \"b\" c"));
            Assert.Equal("\"\"", Report.CsvEscape(null));
        }

        [Fact]
        public void Profile_RoundTripWithoutPasswordFields()
        {
            var dir = Path.Combine(Path.GetTempPath(), "kestuner-tests-" + Guid.NewGuid().ToString("N"));
            var path = Path.Combine(dir, "profile.json");
            try
            {
                var p = new SavedProfile
                {
                    SqlLogin = "sa",
                    TrustServerCertificate = true,
                    RasHost = "ras01:1545",
                    ExtraSqlServers = new System.Collections.Generic.List<string> { "SQL01" }
                };
                ProfileStore.Save(p, path);

                var text = File.ReadAllText(path);
                Assert.DoesNotContain("assword", text);   // паролей в файле быть не должно

                var loaded = ProfileStore.Load(path);
                Assert.Equal("sa", loaded.SqlLogin);
                Assert.Equal("ras01:1545", loaded.RasHost);
                Assert.Equal("SQL01", loaded.ExtraSqlServers.Single());
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        [Fact]
        public void BuildItems_DeduplicatesAndNeverIncludesSecrets()
        {
            var r = new DiscoveryResult();
            r.OneCBinDirs.Add("C:\\Program Files\\1cv8\\8.3\\bin");
            r.OneCBinDirs.Add("c:\\program files\\1cv8\\8.3\\bin");   // тот же путь в другом регистре
            r.SqlInstances.Add(new SqlInstanceInfo
            {
                Name = "SQLEXPRESS",
                ServerName = "SRV\\SQLEXPRESS",
                Connected = true,
                BinRoot = "C:\\SQL\\Binn",
                Files = { new SqlFileInfo { Database = "erp", Path = "D:\\SQL\\erp.mdf" },
                          new SqlFileInfo { Database = "erp_log", Path = "D:\\SQL\\erp_log.ldf" } }
            });

            Discovery.BuildItems(r);

            var binCount = r.Items.Count(i => i.Category.StartsWith("1С: папка bin") && i.Value.Equals("C:\\Program Files\\1cv8\\8.3\\bin", StringComparison.OrdinalIgnoreCase));
            Assert.Equal(1, binCount);

            // Две базы в одной папке дают одну строку с перечнем баз в примечании
            var dbFolders = r.Items.Where(i => i.Category.StartsWith("SQL: папка файлов БД")).ToList();
            Assert.Single(dbFolders);
            Assert.Contains("erp_log", dbFolders[0].Note);

            Assert.Contains(r.Items, i => i.Value == "*.mdf");
            Assert.DoesNotContain(r.Items, i => i.Value.Contains("assword") || i.Note.Contains("assword"));
        }

        [Fact]
        public void Instructions_ContainStepsAndDoNotThrowWithoutResult()
        {
            var text = Instructions.Text(null);
            Assert.Contains("ШАГ 4", text);
            Assert.Contains("Защиту от шифровальщиков", text);
        }
    }
}
