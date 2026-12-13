using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Concurrent;
using System.Data;

namespace FitnessClub
{
    /// <summary>
    /// Lightweight local REST endpoint for coursework demonstration.
    /// The listener is localhost-only and is intended for local integration/testing.
    /// </summary>
    public sealed class ApiServer : IDisposable
    {
        private readonly HttpListener _listener = new HttpListener();
        private CancellationTokenSource _cancel;
        private bool _started;
        private readonly ConcurrentDictionary<string, AppUser> _tokens = new ConcurrentDictionary<string, AppUser>();

        public void Start()
        {
            if (_started) return;
            _listener.Prefixes.Add("http://localhost:5055/");
            _listener.Start();
            _started = true;
            _cancel = new CancellationTokenSource();
            Task.Run(() => ListenLoop(_cancel.Token));
        }

        private async Task ListenLoop(CancellationToken token)
        {
            while (!token.IsCancellationRequested && _listener.IsListening)
            {
                HttpListenerContext context;
                try { context = await _listener.GetContextAsync(); }
                catch { break; }
                Task.Run(() => Handle(context));
            }
        }

        private void Handle(HttpListenerContext context)
        {
            try
            {
                string path = context.Request.Url.AbsolutePath.TrimEnd('/');
                string method = context.Request.HttpMethod;
                if (method == "POST" && path == "/api/auth")
                {
                    string authBody;
                    using (var reader = new StreamReader(context.Request.InputStream, context.Request.ContentEncoding))
                        authBody = reader.ReadToEnd();
                    string login = ReadJsonString(authBody, "login");
                    string password = ReadJsonString(authBody, "password");
                    AppUser user = Database.Authenticate(login, password);
                    if (user == null)
                    {
                        WriteJson(context, 401, "{\"error\":\"invalid credentials\"}");
                        return;
                    }
                    string token = Guid.NewGuid().ToString("N");
                    _tokens[token] = user;
                    WriteJson(context, 200, "{\"token\":\"" + token + "\",\"role\":\"" + Escape(user.Role) + "\"}");
                }
                else if (method == "GET" && path == "/api/classes")
                {
                    DataTable table = Database.Query(
                        @"SELECT c.ClassId,c.ClassName,t.FullName AS Trainer,c.WeekDay,
                          CONVERT(varchar(5),c.StartTime,108) AS StartTime,c.Capacity
                          FROM dbo.[3FitnessClasses] c JOIN dbo.[3Trainers] t ON t.TrainerId=c.TrainerId
                          WHERE c.IsActive=1 ORDER BY c.WeekDay,c.StartTime");
                    WriteJson(context, 200, TableToJson(table));
                }
                else if (method == "GET" && path.StartsWith("/api/memberships/"))
                {
                    AppUser user = GetBearerUser(context);
                    if (user == null) { WriteJson(context, 401, "{\"error\":\"bearer token required\"}"); return; }
                    int clientId;
                    if (!int.TryParse(path.Substring("/api/memberships/".Length), out clientId))
                    { WriteJson(context, 400, "{\"error\":\"clientId must be integer\"}"); return; }
                    if (user.Role != "Admin" && (user.Role != "Client" || user.ClientId != clientId))
                    { WriteJson(context, 403, "{\"error\":\"forbidden\"}"); return; }
                    DataTable table = Database.Query(
                        @"SELECT mt.TypeName,cm.StartDate,cm.EndDate,cm.Status
                          FROM dbo.[3ClientMemberships] cm JOIN dbo.[3MembershipTypes] mt ON mt.MembershipTypeId=cm.MembershipTypeId
                          WHERE cm.ClientId=@id ORDER BY cm.EndDate DESC", Database.P("@id",clientId));
                    WriteJson(context, 200, TableToJson(table));
                }
                else if (method == "POST" && path == "/api/bookings")
                {
                    AppUser user = GetBearerUser(context);
                    if (user == null) { WriteJson(context, 401, "{\"error\":\"bearer token required\"}"); return; }
                    if (user.Role != "Admin" && user.Role != "Client")
                    { WriteJson(context, 403, "{\"error\":\"only Admin or Client can book\"}"); return; }
                    string body;
                    using (var reader = new StreamReader(context.Request.InputStream, context.Request.ContentEncoding))
                        body = reader.ReadToEnd();
                    int clientId = ReadJsonInt(body, "clientId");
                    int classId = ReadJsonInt(body, "classId");
                    DateTime date = ReadJsonDate(body, "date");
                    if (user.Role == "Client" && clientId != user.ClientId)
                    { WriteJson(context, 403, "{\"error\":\"cannot book for another client\"}"); return; }
                    if (clientId <= 0 || classId <= 0 || date == DateTime.MinValue || date.Date < DateTime.Today)
                    { WriteJson(context, 400, "{\"error\":\"invalid client, class or date\"}"); return; }
                    int validMembership = Convert.ToInt32(Database.Scalar(
                        "SELECT COUNT(*) FROM dbo.[3ClientMemberships] WHERE ClientId=@client AND Status='Активен' AND @date BETWEEN StartDate AND EndDate",
                        Database.P("@client",clientId),Database.P("@date",date.Date)));
                    if (validMembership == 0)
                    { WriteJson(context, 403, "{\"error\":\"active membership required\"}"); return; }
                    int capacity = Convert.ToInt32(Database.Scalar("SELECT Capacity FROM dbo.[3FitnessClasses] WHERE ClassId=@id AND IsActive=1",Database.P("@id",classId)));
                    int booked = Convert.ToInt32(Database.Scalar("SELECT COUNT(*) FROM dbo.[3Bookings] WHERE ClassId=@class AND BookingDate=@date AND Status='Записан'",
                        Database.P("@class",classId),Database.P("@date",date.Date)));
                    if (booked >= capacity)
                    { WriteJson(context, 409, "{\"error\":\"class is full\"}"); return; }
                    Database.Execute("INSERT INTO dbo.[3Bookings](ClientId,ClassId,BookingDate,Status) VALUES(@c,@class,@date,'Записан')",
                        Database.P("@c",clientId),Database.P("@class",classId),Database.P("@date",date.Date));
                    WriteJson(context, 201, "{\"message\":\"booking created\"}");
                }                else
                {
                    WriteJson(context, 404, "{\"error\":\"endpoint not found\"}");
                }
            }
            catch (Exception ex)
            {
                WriteJson(context, 500, "{\"error\":\"" + Escape(ex.Message) + "\"}");
            }
        }

        private AppUser GetBearerUser(HttpListenerContext context)
        {
            string header = context.Request.Headers["Authorization"];
            if (string.IsNullOrWhiteSpace(header) || !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                return null;
            AppUser user;
            return _tokens.TryGetValue(header.Substring(7).Trim(), out user) ? user : null;
        }

        private static string ReadJsonString(string json, string key)
        {
            var match = System.Text.RegularExpressions.Regex.Match(json, "\"" + key + "\"\\s*:\\s*\"((?:\\\\.|[^\"])*)\"");
            return match.Success ? match.Groups[1].Value.Replace("\\\\", "\\").Replace("\\\"", "\"") : "";
        }

        private static int ReadJsonInt(string json, string key)
        {
            var match = System.Text.RegularExpressions.Regex.Match(json, "\"" + key + "\"\\s*:\\s*(\\d+)");
            return match.Success ? int.Parse(match.Groups[1].Value) : 0;
        }

        private static DateTime ReadJsonDate(string json, string key)
        {
            var match = System.Text.RegularExpressions.Regex.Match(json, "\"" + key + "\"\\s*:\\s*\"([^\"]+)\"");
            DateTime date;
            return match.Success && DateTime.TryParse(match.Groups[1].Value, out date) ? date : DateTime.MinValue;
        }

        private static string TableToJson(DataTable table)
        {
            var sb = new StringBuilder("[");
            for (int i = 0; i < table.Rows.Count; i++)
            {
                if (i > 0) sb.Append(",");
                sb.Append("{");
                for (int j = 0; j < table.Columns.Count; j++)
                {
                    if (j > 0) sb.Append(",");
                    sb.Append("\"").Append(Escape(table.Columns[j].ColumnName)).Append("\":");
                    object value = table.Rows[i][j];
                    if (value == DBNull.Value) sb.Append("null");
                    else if (value is int || value is decimal || value is double || value is bool) sb.Append(Convert.ToString(value,System.Globalization.CultureInfo.InvariantCulture).ToLowerInvariant());
                    else sb.Append("\"").Append(Escape(Convert.ToString(value))).Append("\"");
                }
                sb.Append("}");
            }
            return sb.Append("]").ToString();
        }

        private static string Escape(string value)
        {
            return (value ?? "").Replace("\\","\\\\").Replace("\"","\\\"").Replace("\r","").Replace("\n","\\n");
        }

        private static void WriteJson(HttpListenerContext context, int status, string json)
        {
            byte[] data = Encoding.UTF8.GetBytes(json);
            context.Response.StatusCode = status;
            context.Response.ContentType = "application/json; charset=utf-8";
            context.Response.ContentLength64 = data.Length;
            context.Response.OutputStream.Write(data, 0, data.Length);
            context.Response.Close();
        }

        public void Dispose()
        {
            try
            {
                if (_cancel != null) _cancel.Cancel();
                if (_listener.IsListening) _listener.Stop();
                _listener.Close();
            }
            catch { }
            _started = false;
        }
    }
}
