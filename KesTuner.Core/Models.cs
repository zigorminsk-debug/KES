using System.Collections.Generic;

namespace KesTuner
{
    // Одна строка для вставки в настройки Kaspersky
    public sealed class PathItem
    {
        public string Category;
        public string Value;
        public string Note;
    }

    public sealed class KavInfo
    {
        public string ProductName;
        public string Dir;
        public string CommandExe;   // avp.com (KES) или avp.exe (KIS)
        public bool IsKes;
    }

    public sealed class OneCBaseInfo
    {
        public string Name = "";
        public string Kind = "";
        public string Owner = "";
        public string Path = "";     // для файловых баз: папка с 1Cv8.1CD
        public string Server = "";   // для серверных баз
        public string Ref = "";
    }

    public sealed class SqlFileInfo
    {
        public string Database = "";
        public string Path = "";
        public string Type = "";
    }

    public sealed class SqlInstanceInfo
    {
        public string Name = "";
        public string ServerName = "";
        public string BinRoot = "";
        public string DataRoot = "";
        public string DefaultDataPath = "";
        public string DefaultLogPath = "";
        public string Version = "";
        public string Edition = "";
        public string AuthMode = "";
        public string Error = "";
        public bool Connected;
        public bool Manual;
        public List<SqlFileInfo> Files = new List<SqlFileInfo>();
        public List<string> Backups = new List<string>();
        public List<string> Databases = new List<string>();
    }
}

namespace KesTuner
{
    public sealed class ServiceInfo
    {
        public string Name = "";
        public string BinaryPath = "";
        public string State = "";
    }

    public sealed class RacCluster
    {
        public string Id = "";
        public string Host = "";
        public int Port;
        public string Name = "";
    }

    public sealed class RacInfobase
    {
        public string ClusterId = "";
        public string Name = "";
        public string Dbms = "";
        public string DbServer = "";
        public string DbName = "";
    }
}
