using System.Collections.Generic;
using Microsoft.Data.SqlClient;

namespace KesTuner
{
    public static class SqlConn
    {
        // Логин пустой или выбрана Windows-аутентификация -> вход под текущим пользователем.
        // trustCert=false по умолчанию: сертификат сервера проверяется.
        public static SqlConnection Open(string server, string login, string password, bool windowsAuth, bool trustCert)
        {
            bool integrated = windowsAuth || string.IsNullOrWhiteSpace(login);
            var csb = new SqlConnectionStringBuilder
            {
                DataSource = server,
                InitialCatalog = "master",
                ConnectTimeout = 10,
                Encrypt = true,
                TrustServerCertificate = trustCert,
                IntegratedSecurity = integrated
            };
            if (!integrated)
            {
                csb.UserID = login;
                csb.Password = password;
            }
            var conn = new SqlConnection(csb.ConnectionString);
            try
            {
                conn.Open();
                return conn;
            }
            catch
            {
                conn.Dispose();
                throw;
            }
        }

        public static List<object[]> Query(SqlConnection conn, string sql)
        {
            var rows = new List<object[]>();
            using (var cmd = new SqlCommand(sql, conn) { CommandTimeout = 30 })
            using (var rd = cmd.ExecuteReader())
            {
                while (rd.Read())
                {
                    var row = new object[rd.FieldCount];
                    rd.GetValues(row);
                    rows.Add(row);
                }
            }
            return rows;
        }
    }
}
