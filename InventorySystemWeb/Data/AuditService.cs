using System;
using System.Collections.Generic;
using System.Data.OleDb;
using InventorySystemWeb.Models;

namespace InventorySystemWeb.Data
{
    public static class AuditService
    {
        // Preferred table name
        private const string PreferredTable = "AuditLogs";
        // Common fallback used in the user's Access DB
        private const string FallbackTable = "Audit_Trail";

        // New overload: accept explicit userId for robust FK handling
        public static void Log(int? userId, string username, string action, string entity, int? entityId, string details)
        {
            bool inserted = false;

            // First attempt: preferred table insert
            try
            {
                using var con = DbHelper.GetConnection();
                con.Open();
                inserted = TryInsertPreferred(con, username, action, entity, entityId, details);
            }
            catch
            {
                // ignore - we'll try to create the table and fallback below
                inserted = false;
            }

            if (inserted) return;

            // Second attempt: try creating preferred table then insert again
            try
            {
                using var con2 = DbHelper.GetConnection();
                con2.Open();
                CreatePreferredTable(con2);
                if (TryInsertPreferred(con2, username, action, entity, entityId, details))
                    return;
            }
            catch
            {
                // ignore creation/insert errors and proceed to fallback
            }

            // Final: insert into fallback (Audit_Trail) if possible
            try
            {
                InsertIntoFallback(userId, username, action, entity, entityId, details);
            }
            catch
            {
                // swallow - auditing must not break main flow
            }
        }

        // Backward-compatible convenience method - resolves userId from username when called without explicit id
        public static void Log(string username, string action, string entity, int? entityId, string details)
        {
            int? userId = null;
            try
            {
                using var con = DbHelper.GetConnection();
                con.Open();
                using var cmd = new OleDbCommand("SELECT user_id FROM Users WHERE username = ?", con);
                cmd.Parameters.AddWithValue("?", username);
                var obj = cmd.ExecuteScalar();
                if (obj != null && obj != DBNull.Value)
                    userId = Convert.ToInt32(obj);
            }
            catch
            {
                // ignore resolution errors
            }

            Log(userId, username, action, entity, entityId, details);
        }

        public static List<AuditLogViewModel> GetRecent(int limit = 5)
        {
            var list = new List<AuditLogViewModel>();
            try
            {
                using var con = DbHelper.GetConnection();
                con.Open();
                // Try preferred table first
                string sql = $"SELECT TOP {limit} id, username, action, entity, entity_id, details, created_at FROM {PreferredTable} ORDER BY created_at DESC";
                using var cmd = new OleDbCommand(sql, con);
                using var dr = cmd.ExecuteReader();
                while (dr.Read())
                {
                    list.Add(new AuditLogViewModel
                    {
                        Id = dr["id"] != DBNull.Value ? Convert.ToInt32(dr["id"]) : 0,
                        Username = dr["username"]?.ToString() ?? string.Empty,
                        Action = dr["action"]?.ToString() ?? string.Empty,
                        Entity = dr["entity"]?.ToString() ?? string.Empty,
                        EntityId = dr["entity_id"] != DBNull.Value ? Convert.ToInt32(dr["entity_id"]) : (int?)null,
                        Details = dr["details"]?.ToString() ?? string.Empty,
                        CreatedAt = dr["created_at"] != DBNull.Value ? Convert.ToDateTime(dr["created_at"]) : DateTime.MinValue
                    });
                }
                return list;
            }
            catch (OleDbException)
            {
                // preferred table not present or other issue - try fallback table schema (Audit_Trail)
            }
            catch (Exception)
            {
                // ignore and attempt fallback
            }

            // Fallback: try Audit_Trail which is common in user DBs
            try
            {
                using var con2 = DbHelper.GetConnection();
                con2.Open();

                // First attempt: Audit_Trail with details column (some DBs include it)
                try
                {
                    string sql2 = $"SELECT TOP {limit} audit_id, user_id, action, details, action_date FROM {FallbackTable} ORDER BY action_date DESC";
                    using var cmd2 = new OleDbCommand(sql2, con2);
                    using var dr2 = cmd2.ExecuteReader();
                    while (dr2.Read())
                    {
                        int idVal = dr2["audit_id"] != DBNull.Value ? Convert.ToInt32(dr2["audit_id"]) : 0;
                        string usernameVal = string.Empty;
                        if (dr2["user_id"] != DBNull.Value)
                        {
                            int uid = Convert.ToInt32(dr2["user_id"]);
                            usernameVal = ResolveUsername(con2, uid) ?? uid.ToString();
                        }
                        list.Add(new AuditLogViewModel
                        {
                            Id = idVal,
                            Username = usernameVal ?? string.Empty,
                            Action = dr2["action"]?.ToString() ?? string.Empty,
                            Details = dr2["details"]?.ToString() ?? string.Empty,
                            CreatedAt = dr2["action_date"] != DBNull.Value ? Convert.ToDateTime(dr2["action_date"]) : DateTime.MinValue,
                            Entity = string.Empty,
                            EntityId = null
                        });
                    }
                    return list;
                }
                catch (OleDbException)
                {
                    // likely details column missing - try simpler schema without details
                }

                // Second attempt: Audit_Trail without details column
                try
                {
                    string sql3 = $"SELECT TOP {limit} audit_id, user_id, action, action_date FROM {FallbackTable} ORDER BY action_date DESC";
                    using var cmd3 = new OleDbCommand(sql3, con2);
                    using var dr3 = cmd3.ExecuteReader();
                    while (dr3.Read())
                    {
                        int idVal = dr3["audit_id"] != DBNull.Value ? Convert.ToInt32(dr3["audit_id"]) : 0;
                        string usernameVal = string.Empty;
                        if (dr3["user_id"] != DBNull.Value)
                        {
                            int uid = Convert.ToInt32(dr3["user_id"]);
                            usernameVal = ResolveUsername(con2, uid) ?? uid.ToString();
                        }
                        list.Add(new AuditLogViewModel
                        {
                            Id = idVal,
                            Username = usernameVal ?? string.Empty,
                            Action = dr3["action"]?.ToString() ?? string.Empty,
                            Details = string.Empty,
                            CreatedAt = dr3["action_date"] != DBNull.Value ? Convert.ToDateTime(dr3["action_date"]) : DateTime.MinValue,
                            Entity = string.Empty,
                            EntityId = null
                        });
                    }
                    return list;
                }
                catch
                {
                    // ignore - final fallback will return empty list
                }
            }
            catch (Exception)
            {
                // final fallback - return empty list
            }

            return list;
        }

        private static void InsertIntoFallback(int? userId, string username, string action, string entity, int? entityId, string details)
        {
            using var con = DbHelper.GetConnection();
            con.Open();

            int? resolvedUserId = userId;

            if (!resolvedUserId.HasValue && !string.IsNullOrEmpty(username))
            {
                resolvedUserId = ResolveUserId(con, username);
            }

            // If still no user id found, try to pick any existing user id to satisfy FK if the DB enforces referential integrity
            if (!resolvedUserId.HasValue)
            {
                resolvedUserId = GetAnyUserId(con);
            }

            // Try insert assuming details column exists, otherwise try without details.
            try
            {
                string sqlWithDetails = $"INSERT INTO {FallbackTable} (user_id, action, details, action_date) VALUES (?,?,?,?)";
                using var cmd = new OleDbCommand(sqlWithDetails, con);
                if (resolvedUserId.HasValue)
                    cmd.Parameters.Add(new OleDbParameter("user_id", OleDbType.Integer) { Value = resolvedUserId.Value });
                else
                    cmd.Parameters.Add(new OleDbParameter("user_id", OleDbType.Integer) { Value = DBNull.Value });
                cmd.Parameters.Add(new OleDbParameter("action", OleDbType.VarChar, 255) { Value = (object)(action ?? string.Empty) });
                cmd.Parameters.Add(new OleDbParameter("details", OleDbType.LongVarChar) { Value = (object)(($"user={username}; entity={entity}; id={entityId}; {details}" ) ?? string.Empty) });
                cmd.Parameters.Add(new OleDbParameter("action_date", OleDbType.Date) { Value = DateTime.Now });
                cmd.ExecuteNonQuery();
                return;
            }
            catch (OleDbException)
            {
                // details column probably missing - try simpler insert
            }

            try
            {
                string sqlNoDetails = $"INSERT INTO {FallbackTable} (user_id, action, action_date) VALUES (?,?,?)";
                using var cmd2 = new OleDbCommand(sqlNoDetails, con);
                if (resolvedUserId.HasValue)
                    cmd2.Parameters.Add(new OleDbParameter("user_id", OleDbType.Integer) { Value = resolvedUserId.Value });
                else
                    cmd2.Parameters.Add(new OleDbParameter("user_id", OleDbType.Integer) { Value = DBNull.Value });
                cmd2.Parameters.Add(new OleDbParameter("action", OleDbType.VarChar, 255) { Value = (object)(action ?? string.Empty) });
                cmd2.Parameters.Add(new OleDbParameter("action_date", OleDbType.Date) { Value = DateTime.Now });
                cmd2.ExecuteNonQuery();
                return;
            }
            catch
            {
                // ignore - will bubble up to caller if needed
            }
        }

        private static int? ResolveUserId(OleDbConnection con, string username)
        {
            try
            {
                using var cmd = new OleDbCommand("SELECT user_id FROM Users WHERE username = ?", con);
                cmd.Parameters.AddWithValue("?", username);
                var obj = cmd.ExecuteScalar();
                if (obj != null && obj != DBNull.Value) return Convert.ToInt32(obj);
            }
            catch
            {
                // ignore
            }
            return null;
        }

        private static int? GetAnyUserId(OleDbConnection con)
        {
            try
            {
                using var cmd = new OleDbCommand("SELECT TOP 1 user_id FROM Users", con);
                var obj = cmd.ExecuteScalar();
                if (obj != null && obj != DBNull.Value) return Convert.ToInt32(obj);
            }
            catch
            {
                // ignore
            }
            return null;
        }

        private static string ResolveUsername(OleDbConnection con, int userId)
        {
            try
            {
                using var cmd = new OleDbCommand("SELECT username FROM Users WHERE user_id = ?", con);
                cmd.Parameters.AddWithValue("?", userId);
                var obj = cmd.ExecuteScalar();
                if (obj != null && obj != DBNull.Value) return obj.ToString();
            }
            catch
            {
                // ignore
            }
            return null;
        }

        // Try to insert into preferred table; returns true on success.
        private static bool TryInsertPreferred(OleDbConnection con, string username, string action, string entity, int? entityId, string details)
        {
            try
            {
                string sql = $"INSERT INTO {PreferredTable} (username, action, entity, entity_id, details, created_at) VALUES (?,?,?,?,?,?)";
                using var cmd = new OleDbCommand(sql, con);
                cmd.Parameters.Add(new OleDbParameter("username", OleDbType.VarChar, 100) { Value = (object)(username ?? string.Empty) });
                cmd.Parameters.Add(new OleDbParameter("action", OleDbType.VarChar, 100) { Value = (object)(action ?? string.Empty) });
                cmd.Parameters.Add(new OleDbParameter("entity", OleDbType.VarChar, 100) { Value = (object)(entity ?? string.Empty) });
                cmd.Parameters.Add(new OleDbParameter("entity_id", OleDbType.Integer) { Value = entityId.HasValue ? (object)entityId.Value : DBNull.Value });
                cmd.Parameters.Add(new OleDbParameter("details", OleDbType.LongVarChar) { Value = (object)(details ?? string.Empty) });
                cmd.Parameters.Add(new OleDbParameter("created_at", OleDbType.Date) { Value = DateTime.Now });
                cmd.ExecuteNonQuery();
                return true;
            }
            catch (OleDbException)
            {
                return false;
            }
            catch
            {
                return false;
            }
        }

        // Attempt to create the preferred AuditLogs table in Access if it does not exist.
        private static void CreatePreferredTable(OleDbConnection con)
        {
            try
            {
                // Access DDL: use AUTOINCREMENT for primary key and MEMO for long text
                string ddl = $"CREATE TABLE {PreferredTable} (id AUTOINCREMENT PRIMARY KEY, username VARCHAR(100), action VARCHAR(100), entity VARCHAR(100), entity_id INTEGER, details MEMO, created_at DATETIME)";
                using var cmd = new OleDbCommand(ddl, con);
                cmd.ExecuteNonQuery();
            }
            catch
            {
                // ignore - creation may fail due to permissions or because table already exists
            }
        }
    }
}
