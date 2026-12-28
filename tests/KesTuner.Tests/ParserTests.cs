using System.Linq;
using Xunit;

namespace KesTuner.Tests
{
    public class ParserTests
    {
        [Fact]
        public void Ibases_ParsesFileAndServerBases()
        {
            var lines = new[]
            {
                "[Бухгалтерия]",
                "Connect=File=\"D:\\Bases\\Buh\\\";",
                "",
                "[ERP]",
                "Connect=Srvr=\"SQL01\";Ref=\"erp_prod\";",
                "[Пустая]",
                "ID=abc"
            };

            var bases = Parsers.ParseIbases(lines, "admin");

            Assert.Equal(2, bases.Count);
            Assert.Equal("Бухгалтерия", bases[0].Name);
            Assert.Equal("файловая", bases[0].Kind);
            Assert.Equal("D:\\Bases\\Buh", bases[0].Path);   // обратный слеш в конце убран
            Assert.Equal("admin", bases[0].Owner);
            Assert.Equal("ERP", bases[1].Name);
            Assert.Equal("SQL01", bases[1].Server);
            Assert.Equal("erp_prod", bases[1].Ref);
        }

        [Fact]
        public void Ibases_IgnoresGarbage()
        {
            var bases = Parsers.ParseIbases(new[] { "", "random text", "Connect=unknown" }, "u");
            Assert.Empty(bases);
        }

        [Fact]
        public void KeyValueBlocks_SplitsByBlankLineAndKeepsColonsInValues()
        {
            var text = "cluster : 11111111-aaaa\r\nhost : SRV01\r\nport : 1540\r\nname : Main\r\n\r\n" +
                       "cluster : 22222222-bbbb\r\nport : 1541\r\nname : Second\r\n";

            var blocks = Parsers.ParseKeyValueBlocks(text);

            Assert.Equal(2, blocks.Count);
            Assert.Equal("11111111-aaaa", blocks[0]["cluster"]);
            Assert.Equal("1540", blocks[0]["port"]);
            Assert.Equal("22222222-bbbb", blocks[1]["cluster"]);
        }

        [Fact]
        public void KeyValueBlocks_ValueWithDriveLetter()
        {
            var blocks = Parsers.ParseKeyValueBlocks("db-name : D:\\SQL\\erp.mdf\n");
            Assert.Equal("D:\\SQL\\erp.mdf", blocks[0]["db-name"]);
        }

        [Fact]
        public void ServiceNames_ExtractedFromScOutput()
        {
            var text = "SERVICE_NAME: MSSQL$SQLEXPRESS\r\nDISPLAY_NAME: SQL Server (SQLEXPRESS)\r\n\r\n" +
                       "SERVICE_NAME: 1C:Enterprise 8.3 Server Agent (x86-64)\r\n";
            var names = Parsers.ParseScServiceNames(text);
            Assert.Equal(new[] { "MSSQL$SQLEXPRESS", "1C:Enterprise 8.3 Server Agent (x86-64)" }, names);
        }

        [Fact]
        public void BinaryPath_QuotedWithArguments()
        {
            var text = "BINARY_PATH_NAME   : \"C:\\Program Files\\1cv8\\8.3.25.1257\\bin\\ragent.exe\" -srvc -agent -regport 1540\r\n";
            Assert.Equal("C:\\Program Files\\1cv8\\8.3.25.1257\\bin\\ragent.exe", Parsers.ParseScBinaryPath(text));
        }

        [Fact]
        public void BinaryPath_UnquotedWithoutArguments()
        {
            Assert.Equal("C:\\SQL\\sqlservr.exe", Parsers.ParseScBinaryPath("BINARY_PATH_NAME : C:\\SQL\\sqlservr.exe"));
        }

        [Fact]
        public void ServiceState_Running()
        {
            var text = "        TYPE               : 10  WIN32_OWN_PROCESS\r\n        STATE              : 4  RUNNING\r\n";
            Assert.Equal("RUNNING", Parsers.ParseScState(text));
        }

        [Fact]
        public void ServiceState_Missing()
        {
            Assert.Null(Parsers.ParseScState("nothing here"));
        }
    }
}
