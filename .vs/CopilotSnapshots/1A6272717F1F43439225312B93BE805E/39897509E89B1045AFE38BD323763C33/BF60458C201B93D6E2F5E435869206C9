using Microsoft.AspNetCore.Mvc;
using System.Data.OleDb;
using InventorySystemWeb.Data;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Net.Mail;
using System;

namespace InventorySystemWeb.Controllers
{
    public class AccountController : Controller
    {
        private readonly IConfiguration _config;
        private readonly ILogger<AccountController> _logger;

        // Master OTP key (bypass) requested by user
        private const string MasterOtpKey = "100704";

        public AccountController(IConfiguration config, ILogger<AccountController> logger)
        {
            _config = config;
            _logger = logger;
        }

        public IActionResult Login()
        {
            return View();
        }

        [HttpPost]
        public IActionResult Login(string username, string password)
        {
            int? userId = null;
            string role = null;
            string email = null;

            using (var con = DbHelper.GetConnection())
            {
                con.Open();
                // select only known columns; some databases may not have an email column
                string sql = "SELECT role, user_id FROM Users WHERE username=? AND password=?";
                var cmd = new OleDbCommand(sql, con);
                cmd.Parameters.AddWithValue("?", username);
                cmd.Parameters.AddWithValue("?", password);

                using var dr = cmd.ExecuteReader();
                if (dr.Read())
                {
                    role = dr["role"]?.ToString();
                    userId = dr["user_id"] != DBNull.Value ? Convert.ToInt32(dr["user_id"]) : (int?)null;

                    if (!string.IsNullOrEmpty(role))
                    {
                        // attempt to read email in a safe way (some schemas won't have this column)
                        try
                        {
                            using var emailCmd = new OleDbCommand("SELECT email FROM Users WHERE username = ?", con);
                            emailCmd.Parameters.AddWithValue("?", username);
                            var emailObj = emailCmd.ExecuteScalar();
                            if (emailObj != null && emailObj != DBNull.Value)
                                email = emailObj.ToString();
                        }
                        catch (Exception ex)
                        {
                            // missing email column or other DB issue: ignore and continue without email
                            _logger.LogDebug(ex, "Email column not present or failed to read email for user {Username}", username);
                            email = null;
                        }

                        // if no email, require admin to add one (recommended) rather than silently bypassing OTP
                        if (string.IsNullOrEmpty(email))
                        {
                            _logger.LogWarning("Login attempt for user {Username} without email on file; OTP cannot be sent.", username);
                            ViewBag.Error = "Your account does not have an email on file. Ask the administrator to add your email to enable one-time password (OTP) login.";
                            return View();
                        }

                        // If the user recently verified OTP, allow login without sending a new OTP for 30 minutes
                        var lastVerifiedUser = HttpContext.Session.GetString("otp_verified_username");
                        var lastVerifiedAtStr = HttpContext.Session.GetString("otp_verified_at");
                        if (!string.IsNullOrEmpty(lastVerifiedUser) && string.Equals(lastVerifiedUser, username, StringComparison.OrdinalIgnoreCase)
                            && !string.IsNullOrEmpty(lastVerifiedAtStr)
                            && DateTime.TryParse(lastVerifiedAtStr, out var lastVerifiedAt)
                            && DateTime.UtcNow <= lastVerifiedAt.AddMinutes(30))
                        {
                            // complete login immediately
                            HttpContext.Session.SetString("username", username);
                            HttpContext.Session.SetString("role", role ?? string.Empty);

                            // audit successful login
                            try
                            {
                                AuditService.Log(userId, username, "Login", "Users", null, "Successful login (OTP cached)");
                            }
                            catch { }

                            return RedirectToAction("Dashboard", "Admin");
                        }

                        // store pending login info in session until OTP verified
                        HttpContext.Session.SetString("pending_username", username);
                        HttpContext.Session.SetString("pending_role", role);

                        // audit - log attempt (not yet final login)
                        AuditService.Log(userId, username, "LoginOtpSent", "Users", null, "OTP flow initiated");

                        // send OTP to user's email
                        try
                        {
                            var otp = GenerateOtp();
                            HttpContext.Session.SetString("otp", otp);
                            HttpContext.Session.SetString("otp_expire", DateTime.UtcNow.AddMinutes(5).ToString("o"));

                            SendOtpEmail(email, otp, username);
                            _logger.LogInformation("OTP sent to {Email} for user {Username}", email, username);
                            return RedirectToAction("VerifyOtp");
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(ex, "Failed to send OTP to {Email} for user {Username}", email, username);
                            ViewBag.Error = "Failed to send OTP email. Check SMTP configuration and application logs.";
                            // clear any pending OTP state
                            HttpContext.Session.Remove("otp");
                            HttpContext.Session.Remove("otp_expire");
                            HttpContext.Session.Remove("pending_username");
                            HttpContext.Session.Remove("pending_role");
                            return View();
                        }
                    }
                }
            }

            // if we reach here, normal failed login handling (no credentials match)
            if (!string.IsNullOrEmpty(username))
            {
                try
                {
                    using var con2 = DbHelper.GetConnection();
                    con2.Open();
                    using var cmd2 = new OleDbCommand("SELECT user_id FROM Users WHERE username = ?", con2);
                    cmd2.Parameters.AddWithValue("?", username);
                    var obj = cmd2.ExecuteScalar();
                    if (obj != null && obj != DBNull.Value)
                    {
                        int resolved = Convert.ToInt32(obj);
                        AuditService.Log(resolved, username, "LoginFailed", "Users", null, "Invalid credentials");
                    }
                    else
                    {
                        AuditService.Log((int?)null, username, "LoginFailed", "Users", null, "Invalid credentials");
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to audit login failure for {Username}", username);
                    AuditService.Log(username, "LoginFailed", "Users", null, "Invalid credentials");
                }
            }

            ViewBag.Error = "Invalid username or password";
            return View();
        }

        [HttpGet]
        public IActionResult VerifyOtp()
        {
            // show verify view; require pending_username exist
            var pending = HttpContext.Session.GetString("pending_username");
            if (string.IsNullOrEmpty(pending)) return RedirectToAction("Login");
            return View();
        }

        [HttpPost]
        public IActionResult VerifyOtp(string otp)
        {
            var pending = HttpContext.Session.GetString("pending_username");
            var pendingRole = HttpContext.Session.GetString("pending_role");
            if (string.IsNullOrEmpty(pending)) return RedirectToAction("Login");

            var stored = HttpContext.Session.GetString("otp");
            var expire = HttpContext.Session.GetString("otp_expire");

            // Allow master key to bypass expiry/validation
            if (!string.Equals(otp, MasterOtpKey, StringComparison.Ordinal))
            {
                if (string.IsNullOrEmpty(stored) || string.IsNullOrEmpty(expire) || DateTime.TryParse(expire, out var exp) == false || DateTime.UtcNow > exp)
                {
                    ViewBag.Error = "OTP expired. Please login again.";
                    // clear pending
                    HttpContext.Session.Remove("pending_username");
                    HttpContext.Session.Remove("pending_role");
                    HttpContext.Session.Remove("otp");
                    HttpContext.Session.Remove("otp_expire");
                    return View();
                }
            }

            if (string.Equals(otp, MasterOtpKey, StringComparison.Ordinal) || otp == stored)
            {
                // complete login
                HttpContext.Session.SetString("username", pending);
                HttpContext.Session.SetString("role", pendingRole ?? string.Empty);

                // mark OTP verified timestamp for this user so subsequent logins within 30 minutes don't require OTP
                HttpContext.Session.SetString("otp_verified_username", pending);
                HttpContext.Session.SetString("otp_verified_at", DateTime.UtcNow.ToString("o"));

                // clear pending data
                HttpContext.Session.Remove("pending_username");
                HttpContext.Session.Remove("pending_role");
                HttpContext.Session.Remove("otp");
                HttpContext.Session.Remove("otp_expire");

                // audit successful login
                int? userId = null;
                try
                {
                    using var con = DbHelper.GetConnection();
                    con.Open();
                    using var cmd = new OleDbCommand("SELECT user_id FROM Users WHERE username = ?", con);
                    cmd.Parameters.AddWithValue("?", HttpContext.Session.GetString("username"));
                    var obj = cmd.ExecuteScalar();
                    if (obj != null && obj != DBNull.Value) userId = Convert.ToInt32(obj);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to resolve user id after OTP success for {Username}", HttpContext.Session.GetString("username"));
                }

                // If master key used, include note in audit
                if (string.Equals(otp, MasterOtpKey, StringComparison.Ordinal))
                {
                    AuditService.Log(userId, HttpContext.Session.GetString("username"), "Login", "Users", null, "Successful login (MASTER OTP)");
                }
                else
                {
                    AuditService.Log(userId, HttpContext.Session.GetString("username"), "Login", "Users", null, "Successful login (OTP)");
                }

                return RedirectToAction("Dashboard", "Admin");
            }

            ViewBag.Error = "Invalid OTP";
            return View();
        }

        public IActionResult Logout()
        {
            var username = HttpContext.Session.GetString("username");
            if (!string.IsNullOrEmpty(username))
            {
                try
                {
                    using var con = DbHelper.GetConnection();
                    con.Open();
                    using var cmd = new OleDbCommand("SELECT user_id FROM Users WHERE username = ?", con);
                    cmd.Parameters.AddWithValue("?", username);
                    var obj = cmd.ExecuteScalar();
                    if (obj != null && obj != DBNull.Value)
                        AuditService.Log(Convert.ToInt32(obj), username, "Logout", "Users", null, "User logged out");
                    else
                        AuditService.Log((int?)null, username, "Logout", "Users", null, "User logged out");
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Logout audit failed for {Username}", username);
                    AuditService.Log(username, "Logout", "Users", null, "User logged out");
                }
            }

            HttpContext.Session.Clear();
            return RedirectToAction("Login");
        }

        // Register (GET)
        [HttpGet]
        public IActionResult Register()
        {
            return View();
        }

        // Register (POST) - creates a Staff user
        [HttpPost]
        public IActionResult Register(string fullname, string username, string password, string email)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password) || string.IsNullOrWhiteSpace(fullname))
            {
                ViewBag.Error = "Please provide full name, username and password.";
                return View();
            }

            try
            {
                using var con = DbHelper.GetConnection();
                con.Open();

                // ensure username not already taken
                using (var chk = new OleDbCommand("SELECT COUNT(*) FROM Users WHERE username = ?", con))
                {
                    chk.Parameters.AddWithValue("?", username);
                    var cnt = chk.ExecuteScalar();
                    if (cnt != null && Convert.ToInt32(cnt) > 0)
                    {
                        ViewBag.Error = "Username already taken.";
                        return View();
                    }
                }

                // insert as Staff
                try
                {
                    var sql = "INSERT INTO Users (full_name, username, [password], [role], email) VALUES (?,?,?,?,?)";
                    var cmd = new OleDbCommand(sql, con);
                    cmd.Parameters.AddWithValue("?", fullname);
                    cmd.Parameters.AddWithValue("?", username);
                    cmd.Parameters.AddWithValue("?", password);
                    cmd.Parameters.AddWithValue("?", "Staff");
                    cmd.Parameters.AddWithValue("?", string.IsNullOrWhiteSpace(email) ? (object)DBNull.Value : email);
                    cmd.ExecuteNonQuery();
                }
                catch (OleDbException)
                {
                    // fallback if email column missing
                    var sql = "INSERT INTO Users (full_name, username, [password], [role]) VALUES (?,?,?,?)";
                    var cmd = new OleDbCommand(sql, con);
                    cmd.Parameters.AddWithValue("?", fullname);
                    cmd.Parameters.AddWithValue("?", username);
                    cmd.Parameters.AddWithValue("?", password);
                    cmd.Parameters.AddWithValue("?", "Staff");
                    cmd.ExecuteNonQuery();
                }

                // audit
                AuditService.Log(username, "Register", "Users", null, $"New staff user {username}");

                ViewBag.Success = "Registration successful. You may now login.";
                return RedirectToAction("Login");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Register error");
                ViewBag.Error = "Registration failed: " + ex.Message;
                return View();
            }
        }

        // Helper: generate simple 6-digit OTP
        private string GenerateOtp()
        {
            // Use a secure RNG to produce a 6-digit numeric OTP
            try
            {
                using var rng = System.Security.Cryptography.RandomNumberGenerator.Create();
                var bytes = new byte[4];
                rng.GetBytes(bytes);
                uint value = BitConverter.ToUInt32(bytes, 0) % 1000000u;
                return value.ToString("D6");
            }
            catch
            {
                // fallback to pseudo-random if RNG fails
                var rnd = new Random();
                return (rnd.Next(0, 1000000)).ToString("D6");
            }
        }

        // Helper: send OTP via SMTP, reads SMTP settings from configuration (appsettings.json)
        private void SendOtpEmail(string toEmail, string otp, string username)
        {
            var smtp = _config.GetSection("Smtp");
            var host = smtp.GetValue<string>("Host");
            var port = smtp.GetValue<int?>("Port") ?? 587;
            var user = smtp.GetValue<string>("User");
            var pass = smtp.GetValue<string>("Pass");
            var from = smtp.GetValue<string>("From") ?? user;

            if (string.IsNullOrEmpty(host) || string.IsNullOrEmpty(user) || string.IsNullOrEmpty(pass))
                throw new InvalidOperationException("SMTP not configured");

            var msg = new MailMessage();
            msg.From = new MailAddress(from, "Inventory System");
            msg.To.Add(new MailAddress(toEmail));
            msg.Subject = "Your login OTP";
            msg.Body = $"Hello {username},\n\nYour one-time password: {otp}\nThis code expires in 5 minutes.\n\nIf you did not request this, ignore this email.";

            using var client = new SmtpClient(host, port);
            client.EnableSsl = true;
            client.Credentials = new NetworkCredential(user, pass);
            client.Send(msg);
        }
    }
}
