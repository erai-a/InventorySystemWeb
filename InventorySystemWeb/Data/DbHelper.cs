using System.Data.OleDb;
using System.IO;

namespace InventorySystemWeb.Data
{
    public class DbHelper
    {
        // Provider string without Data Source - actual path resolved at runtime
        private const string Provider = "Provider=Microsoft.ACE.OLEDB.12.0;";
        private const string DbRelativePath = "Database" +
#if NETFRAMEWORK
            "\\"
#else
            "\\"
#endif
            + "InventorySystem_be.accdb";

        private static string BuildConnectionString()
        {
            // Search common locations for the database file
            string[] candidates = new[]
            {
                Path.Combine(AppContext.BaseDirectory, "Database", "InventorySystem_be.accdb"),
                Path.Combine(Directory.GetCurrentDirectory(), "Database", "InventorySystem_be.accdb"),
                Path.Combine(AppContext.BaseDirectory, "InventorySystem_be.accdb"),
                Path.Combine(Directory.GetCurrentDirectory(), "InventorySystem_be.accdb")
            };

            foreach (var path in candidates)
            {
                try
                {
                    if (File.Exists(path))
                    {
                        return Provider + $"Data Source={path};Persist Security Info=False;";
                    }
                }
                catch
                {
                    // ignore IO errors here and continue
                }
            }

            // Last fallback to original relative path - allow OleDb to produce the error
            return Provider + "Data Source=Database\\InventorySystem_be.accdb;";
        }

        public static OleDbConnection GetConnection()
        {
            var connString = BuildConnectionString();
            return new OleDbConnection(connString);
        }

        // Optional: Test connection
        public static void TestConnection()
        {
            using (var con = GetConnection())
            {
                try
                {
                    con.Open();
                    Console.WriteLine("Connection OK!");
                }
                catch (Exception ex)
                {
                    Console.WriteLine("Error: " + ex.Message);
                }
            }
        }
    }
}
