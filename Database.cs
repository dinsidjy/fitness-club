using System;
using System.Configuration;
using System.Data;
using System.Data.SqlClient;

namespace FitnessClub
{
    public static class Database
    {
        private static readonly string ConnectionString =
            ConfigurationManager.ConnectionStrings["FitnessClub"].ConnectionString;

        public static SqlConnection OpenConnection()
        {
            var connection = new SqlConnection(ConnectionString);
            connection.Open();
            return connection;
        }

        public static DataTable Query(string sql, params SqlParameter[] parameters)
        {
            using (var connection = OpenConnection())
            using (var command = new SqlCommand(sql, connection))
            using (var adapter = new SqlDataAdapter(command))
            {
                if (parameters != null) command.Parameters.AddRange(parameters);
                var table = new DataTable();
                adapter.Fill(table);
                return table;
            }
        }

        public static int Execute(string sql, params SqlParameter[] parameters)
        {
            using (var connection = OpenConnection())
            using (var command = new SqlCommand(sql, connection))
            {
                if (parameters != null) command.Parameters.AddRange(parameters);
                return command.ExecuteNonQuery();
            }
        }

        public static object Scalar(string sql, params SqlParameter[] parameters)
        {
            using (var connection = OpenConnection())
            using (var command = new SqlCommand(sql, connection))
            {
                if (parameters != null) command.Parameters.AddRange(parameters);
                return command.ExecuteScalar();
            }
        }

        public static SqlParameter P(string name, object value)
        {
            return new SqlParameter(name, value ?? DBNull.Value);
        }

        public static void EnsureDemoAccounts()
        {
            try
            {
                using (var connection = OpenConnection())
                using (var transaction = connection.BeginTransaction())
                {
                    try
                    {
                        // Add each demo account only if it is absent. Registration can happen before the first login.
                        InsertUserIfMissing(connection, transaction, "admin", "Admin2026!", "Admin", null, null, "Администратор");
                        InsertUserIfMissing(connection, transaction, "trainer1", "Trainer2026!", "Trainer", null, 1, "Анна Смирнова");
                        InsertUserIfMissing(connection, transaction, "client1", "Client2026!", "Client", 1, null, "Мария Иванова");
                        transaction.Commit();
                    }
                    catch
                    {
                        transaction.Rollback();
                        throw;
                    }
                }
            }
            catch
            {
                // If schema is not yet installed, the user will see the database connection prompt in the UI.
            }
        }

        private static void InsertUserIfMissing(SqlConnection connection, SqlTransaction transaction,
            string login, string password, string role, int? clientId, int? trainerId, string name)
        {
            using (var check = new SqlCommand("SELECT COUNT(*) FROM dbo.[3Users] WHERE LoginName=@login", connection, transaction))
            {
                check.Parameters.AddWithValue("@login", login);
                if (Convert.ToInt32(check.ExecuteScalar()) > 0) return;
            }

            string salt = Security.CreateSalt();
            string hash = Security.HashPassword(password, salt);
            using (var cmd = new SqlCommand(
                @"INSERT INTO dbo.[3Users](LoginName, PasswordSalt, PasswordHash, UserRole, ClientId, TrainerId, DisplayName, IsActive)
                  VALUES(@login,@salt,@hash,@role,@client,@trainer,@name,1)", connection, transaction))
            {
                cmd.Parameters.AddWithValue("@login", login);
                cmd.Parameters.AddWithValue("@salt", salt);
                cmd.Parameters.AddWithValue("@hash", hash);
                cmd.Parameters.AddWithValue("@role", role);
                cmd.Parameters.AddWithValue("@client", (object)clientId ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@trainer", (object)trainerId ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@name", name);
                cmd.ExecuteNonQuery();
            }
        }

        public static AppUser Authenticate(string login, string password)
        {
            var table = Query(
                @"SELECT UserId, LoginName, PasswordSalt, PasswordHash, UserRole, ClientId, TrainerId, DisplayName
                  FROM dbo.[3Users] WHERE LoginName=@login AND IsActive=1",
                P("@login", login.Trim()));
            if (table.Rows.Count == 0) return null;
            var row = table.Rows[0];
            if (!Security.VerifyPassword(password, Convert.ToString(row["PasswordSalt"]), Convert.ToString(row["PasswordHash"])))
                return null;
            return new AppUser
            {
                UserId = Convert.ToInt32(row["UserId"]),
                Login = Convert.ToString(row["LoginName"]),
                Role = Convert.ToString(row["UserRole"]),
                ClientId = row["ClientId"] == DBNull.Value ? (int?)null : Convert.ToInt32(row["ClientId"]),
                TrainerId = row["TrainerId"] == DBNull.Value ? (int?)null : Convert.ToInt32(row["TrainerId"]),
                DisplayName = Convert.ToString(row["DisplayName"])
            };
        }

        public static void RegisterClient(string name, string phone, DateTime birthDate, string login, string password)
        {
            using (var connection = OpenConnection())
            using (var transaction = connection.BeginTransaction())
            {
                try
                {
                    using (var cmd = new SqlCommand(
                        "INSERT INTO dbo.[3Clients](FullName, Phone, BirthDate) VALUES(@name,@phone,@birth); SELECT SCOPE_IDENTITY();",
                        connection, transaction))
                    {
                        cmd.Parameters.AddWithValue("@name", name);
                        cmd.Parameters.AddWithValue("@phone", phone);
                        cmd.Parameters.AddWithValue("@birth", birthDate.Date);
                        int clientId = Convert.ToInt32(cmd.ExecuteScalar());

                        string salt = Security.CreateSalt();
                        string hash = Security.HashPassword(password, salt);
                        using (var userCmd = new SqlCommand(
                            @"INSERT INTO dbo.[3Users](LoginName,PasswordSalt,PasswordHash,UserRole,ClientId,DisplayName,IsActive)
                              VALUES(@login,@salt,@hash,'Client',@client,@name,1)", connection, transaction))
                        {
                            userCmd.Parameters.AddWithValue("@login", login);
                            userCmd.Parameters.AddWithValue("@salt", salt);
                            userCmd.Parameters.AddWithValue("@hash", hash);
                            userCmd.Parameters.AddWithValue("@client", clientId);
                            userCmd.Parameters.AddWithValue("@name", name);
                            userCmd.ExecuteNonQuery();
                        }
                    }
                    transaction.Commit();
                }
                catch
                {
                    transaction.Rollback();
                    throw;
                }
            }
        }
    }
}
