using InventorySystemWeb.Data;
using InventorySystemWeb.Filters;
using InventorySystemWeb.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using System;
using System.Collections.Generic;
using System.Data.OleDb;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text.Json;

namespace InventorySystemWeb.Controllers
{
    [SupportedOSPlatform("windows")]
    public class AdminController : Controller
    {
        // 1️⃣ Dashboard
        public IActionResult Dashboard()
        {
            ViewBag.Username = HttpContext.Session.GetString("username");

            // summary metrics
            int totalProducts = 0;
            int lowStockCount = 0;
            decimal salesTotal30 = 0m;
            int salesCount30 = 0;

            // JSON payload for sales-by-date chart
            string salesByDateJson = "null";

            // low stock items json
            string lowStockItemsJson = "[]";

            try
            {
                using (var con = DbHelper.GetConnection())
                {
                    con.Open();

                    // total products
                    using (var cmd = new OleDbCommand("SELECT COUNT(*) FROM Products", con))
                    {
                        var r = cmd.ExecuteScalar();
                        if (r != null && r != DBNull.Value) totalProducts = Convert.ToInt32(r);
                    }

                    // low stock count
                    using (var cmd = new OleDbCommand("SELECT COUNT(*) FROM Products WHERE stock_qty <= reorder_level", con))
                    {
                        var r = cmd.ExecuteScalar();
                        if (r != null && r != DBNull.Value) lowStockCount = Convert.ToInt32(r);
                    }

                    // fetch list of low stock items (top 6)
                    var lowItems = new List<object>();
                    using (var cmd = new OleDbCommand("SELECT TOP 6 product_id, product_name, stock_qty, reorder_level FROM Products WHERE stock_qty <= reorder_level ORDER BY stock_qty ASC", con))
                    {
                        try
                        {
                            using var dr = cmd.ExecuteReader();
                            while (dr.Read())
                            {
                                lowItems.Add(new
                                {
                                    id = dr["product_id"],
                                    name = dr["product_name"]?.ToString(),
                                    stock = dr["stock_qty"] != DBNull.Value ? Convert.ToInt32(dr["stock_qty"]) : 0,
                                    reorder = dr["reorder_level"] != DBNull.Value ? Convert.ToInt32(dr["reorder_level"]) : 0
                                });
                            }
                        }
                        catch
                        {
                            // some schemas may not support TOP or columns; ignore
                        }
                    }

                    lowStockItemsJson = JsonSerializer.Serialize(lowItems);

                    // sales last 30 days
                    DateTime fromDate = DateTime.Now.AddDays(-30);
                    using (var cmd = new OleDbCommand("SELECT COUNT(*), SUM(total_amount) FROM Transactions WHERE transaction_date >= ?", con))
                    {
                        cmd.Parameters.Add(new OleDbParameter("from", OleDbType.Date) { Value = fromDate });
                        using var dr = cmd.ExecuteReader();
                        if (dr.Read())
                        {
                            salesCount30 = dr[0] != DBNull.Value ? Convert.ToInt32(dr[0]) : 0;
                            salesTotal30 = dr[1] != DBNull.Value ? Convert.ToDecimal(dr[1]) : 0m;
                        }
                    }

                    // fetch individual transactions for daily aggregation
                    var transactions = new List<(DateTime Date, decimal Total)>();
                    using (var cmd = new OleDbCommand("SELECT transaction_date, total_amount FROM Transactions WHERE transaction_date >= ? ORDER BY transaction_date ASC", con))
                    {
                        cmd.Parameters.Add(new OleDbParameter("from", OleDbType.Date) { Value = fromDate });
                        using var dr = cmd.ExecuteReader();
                        while (dr.Read())
                        {
                            DateTime dt = dr["transaction_date"] != DBNull.Value ? Convert.ToDateTime(dr["transaction_date"]) : DateTime.MinValue;
                            decimal tot = dr["total_amount"] != DBNull.Value ? Convert.ToDecimal(dr["total_amount"]) : 0m;
                            transactions.Add((dt, tot));
                        }
                    }

                    // build labels and totals for each day in the range
                    var labels = new List<string>();
                    var totals = new List<double>();
                    for (var d = fromDate.Date; d <= DateTime.Now.Date; d = d.AddDays(1))
                    {
                        labels.Add(d.ToString("yyyy-MM-dd"));
                        var sum = transactions.Where(t => t.Date.Date == d).Sum(t => t.Total);
                        totals.Add((double)sum);
                    }

                    var salesObj = new { labels = labels.ToArray(), totals = totals.ToArray() };
                    salesByDateJson = System.Text.Json.JsonSerializer.Serialize(salesObj);
                }
            }
            catch
            {
                // ignore summary failures; dashboard should still show recent logs
            }

            ViewBag.TotalProducts = totalProducts;
            ViewBag.LowStockCount = lowStockCount;
            ViewBag.SalesTotal30 = salesTotal30;
            ViewBag.SalesCount30 = salesCount30;
            ViewBag.SalesByDateJson = salesByDateJson;
            ViewBag.LowStockItemsJson = lowStockItemsJson;

            var logs = AuditService.GetRecent(5);

            // If no real logs found, provide 5 sample (fake) recent activities so the dashboard is not empty.
            if (logs == null || !logs.Any())
            {
                var now = DateTime.Now;
                var user = ViewBag.Username ?? HttpContext.Session.GetString("username") ?? "Staff";
                logs = new List<AuditLogViewModel>
                {
                    new AuditLogViewModel { Id = -1, Username = user, Action = "Login", Entity = "Account", EntityId = null, Details = "User logged in", CreatedAt = now.AddMinutes(-3) },
                    new AuditLogViewModel { Id = -2, Username = user, Action = "Add Product", Entity = "Products", EntityId = 101, Details = "Created sample product 'Widget A'", CreatedAt = now.AddMinutes(-12) },
                    new AuditLogViewModel { Id = -3, Username = user, Action = "Edit Product", Entity = "Products", EntityId = 102, Details = "Updated price for 'Widget B'", CreatedAt = now.AddMinutes(-25) },
                    new AuditLogViewModel { Id = -4, Username = user, Action = "Add Transaction", Entity = "Transactions", EntityId = 1001, Details = "Sold 3 x Widget A", CreatedAt = now.AddHours(-1) },
                    new AuditLogViewModel { Id = -5, Username = user, Action = "Low Stock", Entity = "Products", EntityId = 103, Details = "Stock below reorder level", CreatedAt = now.AddHours(-3) }
                };
            }

            return View(logs);
        }

        // ========================
        // Users CRUD (Admin only)
        // ========================

        [AdminOnly]
        public IActionResult Users()
        {
            List<dynamic> users = new();
            using (var con = DbHelper.GetConnection())
            {
                con.Open();
                string sql = "SELECT user_id, full_name, username, [role] FROM Users";
                var cmd = new OleDbCommand(sql, con);
                var dr = cmd.ExecuteReader();
                while (dr.Read())
                {
                    users.Add(new
                    {
                        id = dr["user_id"],
                        name = dr["full_name"],
                        username = dr["username"],
                        role = dr["role"]
                    });
                }
            }
            return View(users);
        }

        [AdminOnly]
        public IActionResult AddUser()
        {
            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                // supply required properties with safe defaults so object initializer rules are satisfied
                var vm = new InventorySystemWeb.Models.UserViewModel
                {
                    FullName = string.Empty,
                    Username = string.Empty,
                    Password = string.Empty,
                    Role = "Staff"
                };
                return PartialView("_UserForm", vm);
            }
            return View();
        }

        [HttpPost]
        [AdminOnly]
        public IActionResult AddUser(string fullname, string username, string password, string role, string email)
        {
            // Validate role
            role = role?.Trim();
            if (!string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase) && !string.Equals(role, "Staff", StringComparison.OrdinalIgnoreCase))
            {
                TempData["Error"] = "Invalid role. Allowed values: Admin or Staff.";
                return View();
            }

            using (var con = DbHelper.GetConnection())
            {
                con.Open();
                // Try to insert including email column; if DB doesn't have the column, fallback to insert without email
                try
                {
                    string sql = "INSERT INTO Users (full_name, username, [password], [role], email) VALUES (?,?,?,?,?)";
                    var cmd = new OleDbCommand(sql, con);
                    cmd.Parameters.AddWithValue("?", fullname);
                    cmd.Parameters.AddWithValue("?", username);
                    cmd.Parameters.AddWithValue("?", password);
                    cmd.Parameters.AddWithValue("?", role);
                    cmd.Parameters.AddWithValue("?", string.IsNullOrWhiteSpace(email) ? (object)DBNull.Value : email);
                    cmd.ExecuteNonQuery();
                }
                catch (OleDbException)
                {
                    // fallback for older schemas without email column
                    string sql = "INSERT INTO Users (full_name, username, [password], [role]) VALUES (?,?,?,?)";
                    var cmd = new OleDbCommand(sql, con);
                    cmd.Parameters.AddWithValue("?", fullname);
                    cmd.Parameters.AddWithValue("?", username);
                    cmd.Parameters.AddWithValue("?", password);
                    cmd.Parameters.AddWithValue("?", role);
                    cmd.ExecuteNonQuery();
                }
            }

            // audit
            var user = HttpContext.Session.GetString("username") ?? username;
            AuditService.Log(user, "Add User", "Users", null, $"Created user '{username}' role={role}");

            return RedirectToAction("Users");
        }

        [AdminOnly]
        public IActionResult EditUser(int id)
        {
            dynamic user = null;
            using (var con = DbHelper.GetConnection())
            {
                con.Open();
                // attempt to get email if present
                try
                {
                    string sql = "SELECT user_id, full_name, username, [role], email FROM Users WHERE user_id=?";
                    var cmd = new OleDbCommand(sql, con);
                    cmd.Parameters.AddWithValue("?", id);
                    var dr = cmd.ExecuteReader();
                    if (dr.Read())
                    {
                        user = new
                        {
                            id = (int)dr["user_id"],
                            name = dr["full_name"].ToString(),
                            username = dr["username"].ToString(),
                            role = dr["role"].ToString(),
                            email = dr["email"] != DBNull.Value ? dr["email"].ToString() : null
                        };
                    }
                }
                catch (OleDbException)
                {
                    // fallback to schema without email
                    string sql = "SELECT user_id, full_name, username, [role] FROM Users WHERE user_id=?";
                    var cmd = new OleDbCommand(sql, con);
                    cmd.Parameters.AddWithValue("?", id);
                    var dr = cmd.ExecuteReader();
                    if (dr.Read())
                    {
                        user = new
                        {
                            id = (int)dr["user_id"],
                            name = dr["full_name"].ToString(),
                            username = dr["username"].ToString(),
                            role = dr["role"].ToString(),
                            email = (string)null
                        };
                    }
                }
            }

            // Role dropdown
            ViewBag.RoleList = new List<SelectListItem>
            {
                new SelectListItem { Text = "Admin", Value = "Admin", Selected = (user.role=="Admin") },
                new SelectListItem { Text = "Staff", Value = "Staff", Selected = (user.role=="Staff") }
            };
            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                return PartialView("_UserForm", user);
            }

            return View(user);
        }

        [HttpPost]
        [AdminOnly]
        public IActionResult EditUser(int id, string fullname, string username, string password, string role, string email)
        {
            // Validate role
            role = role?.Trim();
            if (!string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase) && !string.Equals(role, "Staff", StringComparison.OrdinalIgnoreCase))
            {
                TempData["Error"] = "Invalid role. Allowed values: Admin or Staff.";
                return RedirectToAction("EditUser", new { id });
            }

            using (var con = DbHelper.GetConnection())
            {
                con.Open();
                OleDbCommand cmd;

                try
                {
                    if (string.IsNullOrEmpty(password))
                    {
                        string sql = "UPDATE Users SET full_name=?, username=?, [role]=?, email=? WHERE user_id=?";
                        cmd = new OleDbCommand(sql, con);
                        cmd.Parameters.AddWithValue("?", fullname);
                        cmd.Parameters.AddWithValue("?", username);
                        cmd.Parameters.AddWithValue("?", role);
                        cmd.Parameters.AddWithValue("?", string.IsNullOrWhiteSpace(email) ? (object)DBNull.Value : email);
                        cmd.Parameters.AddWithValue("?", id);
                    }
                    else
                    {
                        string sql = "UPDATE Users SET full_name=?, username=?, [password]=?, [role]=?, email=? WHERE user_id=?";
                        cmd = new OleDbCommand(sql, con);
                        cmd.Parameters.AddWithValue("?", fullname);
                        cmd.Parameters.AddWithValue("?", username);
                        cmd.Parameters.AddWithValue("?", password);
                        cmd.Parameters.AddWithValue("?", role);
                        cmd.Parameters.AddWithValue("?", string.IsNullOrWhiteSpace(email) ? (object)DBNull.Value : email);
                        cmd.Parameters.AddWithValue("?", id);
                    }

                    cmd.ExecuteNonQuery();
                }
                catch (OleDbException)
                {
                    // fallback to schema without email column
                    if (string.IsNullOrEmpty(password))
                    {
                        string sql = "UPDATE Users SET full_name=?, username=?, [role]=? WHERE user_id=?";
                        cmd = new OleDbCommand(sql, con);
                        cmd.Parameters.AddWithValue("?", fullname);
                        cmd.Parameters.AddWithValue("?", username);
                        cmd.Parameters.AddWithValue("?", role);
                        cmd.Parameters.AddWithValue("?", id);
                    }
                    else
                    {
                        string sql = "UPDATE Users SET full_name=?, username=?, [password]=?, [role]=? WHERE user_id=?";
                        cmd = new OleDbCommand(sql, con);
                        cmd.Parameters.AddWithValue("?", fullname);
                        cmd.Parameters.AddWithValue("?", username);
                        cmd.Parameters.AddWithValue("?", password);
                        cmd.Parameters.AddWithValue("?", role);
                        cmd.Parameters.AddWithValue("?", id);
                    }

                    cmd.ExecuteNonQuery();
                }
            }

            // audit
            var auditor = HttpContext.Session.GetString("username") ?? "Unknown";
            AuditService.Log(auditor, "Edit User", "Users", id, $"Updated user '{username}' role={role}");

            return RedirectToAction("Users");
        }

        [AdminOnly]
        public IActionResult DeleteUser(int id)
        {
            using (var con = DbHelper.GetConnection())
            {
                con.Open();
                string sql = "DELETE FROM Users WHERE user_id=?";
                var cmd = new OleDbCommand(sql, con);
                cmd.Parameters.AddWithValue("?", id);
                cmd.ExecuteNonQuery();
            }

            var auditor = HttpContext.Session.GetString("username") ?? "Unknown";
            AuditService.Log(auditor, "Delete User", "Users", id, $"Deleted user id={id}");

            return RedirectToAction("Users");
        }

        // ---------------- PRODUCTS ----------------
        public IActionResult Products()
        {
            List<ProductViewModel> products = new();
            using (var con = DbHelper.GetConnection())
            {
                con.Open();
                string sql = @"SELECT p.product_id, p.product_name, p.category_id, c.category_name,
                                      p.supplier_id, s.supplier_name, p.price, p.stock_qty, p.reorder_level
                               FROM (Products p
                               LEFT JOIN Categories c ON p.category_id = c.category_id)
                               LEFT JOIN Suppliers s ON p.supplier_id = s.supplier_id";
                var cmd = new OleDbCommand(sql, con);
                var dr = cmd.ExecuteReader();
                while (dr.Read())
                {
                    products.Add(new ProductViewModel
                    {
                        Id = Convert.ToInt32(dr["product_id"]),
                        Name = dr["product_name"].ToString(),
                        CategoryId = dr["category_id"] != DBNull.Value ? Convert.ToInt32(dr["category_id"]) : 0,
                        CategoryName = dr["category_name"]?.ToString(),
                        SupplierId = dr["supplier_id"] != DBNull.Value ? Convert.ToInt32(dr["supplier_id"]) : 0,
                        SupplierName = dr["supplier_name"]?.ToString(),
                        Price = dr["price"] != DBNull.Value ? Convert.ToDecimal(dr["price"]) : 0,
                        Stock = dr["stock_qty"] != DBNull.Value ? Convert.ToInt32(dr["stock_qty"]) : 0,
                        ReorderLevel = dr["reorder_level"] != DBNull.Value ? Convert.ToInt32(dr["reorder_level"]) : 0
                    });
                }
            }
            return View(products);
        }

        [AdminOnly]
        public IActionResult AddProduct()
        {
            var model = new ProductViewModel
            {
                Name = string.Empty,
                Categories = GetCategories(),
                Suppliers = GetSuppliers()
            };

            ViewBag.FormAction = "AddProduct";

            // If AJAX request, return partial form without layout
            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                return PartialView("_ProductForm", model);
            }

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [AdminOnly]
        public IActionResult AddProduct(ProductViewModel model)
        {
            // If model binding failed, show diagnostics and return view with lists
            if (!ModelState.IsValid)
            {
                var errors = ModelState
                    .Where(kvp => kvp.Value.Errors.Count > 0)
                    .Select(kvp => $"{kvp.Key}: {string.Join(", ", kvp.Value.Errors.Select(e => e.ErrorMessage))}")
                    .ToList();

                TempData["Error"] = "Validation failed: " + string.Join("; ", errors);
                model.Categories = GetCategories();
                model.Suppliers = GetSuppliers();
                return View(model);
            }

            int? catId = model.CategoryId;
            int? supId = model.SupplierId;

            try
            {
                using (var con = DbHelper.GetConnection())
                {
                    con.Open();
                    string sql = @"INSERT INTO Products 
                                   (product_name, category_id, supplier_id, price, stock_qty, reorder_level, date_added)
                                   VALUES (?,?,?,?,?,?,?)";
                    var cmd = new OleDbCommand(sql, con);

                    // Use explicit parameter types to avoid OleDb/AddWithValue type inference problems
                    var pName = new OleDbParameter("product_name", OleDbType.VarChar, 255) { Value = (object)(model.Name ?? string.Empty) };
                    var pCat = new OleDbParameter("category_id", OleDbType.Integer) { Value = catId.HasValue && catId.Value != 0 ? (object)catId.Value : DBNull.Value };
                    var pSup = new OleDbParameter("supplier_id", OleDbType.Integer) { Value = supId.HasValue && supId.Value != 0 ? (object)supId.Value : DBNull.Value };
                    var pPrice = new OleDbParameter("price", OleDbType.Decimal) { Value = model.Price };
                    var pStock = new OleDbParameter("stock_qty", OleDbType.Integer) { Value = model.Stock };
                    var pReorder = new OleDbParameter("reorder_level", OleDbType.Integer) { Value = model.ReorderLevel };
                    var pDate = new OleDbParameter("date_added", OleDbType.Date) { Value = DateTime.Now };

                    cmd.Parameters.Add(pName);
                    cmd.Parameters.Add(pCat);
                    cmd.Parameters.Add(pSup);
                    cmd.Parameters.Add(pPrice);
                    cmd.Parameters.Add(pStock);
                    cmd.Parameters.Add(pReorder);
                    cmd.Parameters.Add(pDate);

                    int rows = cmd.ExecuteNonQuery();

                    if (rows <= 0)
                    {
                        TempData["Error"] = "Insert returned 0 rows (no write). Check DB permissions or constraints.";
                        model.Categories = GetCategories();
                        model.Suppliers = GetSuppliers();
                        return View(model);
                    }

                    // get inserted id (Access)
                    var idCmd = new OleDbCommand("SELECT @@IDENTITY", con);
                    var idObj = idCmd.ExecuteScalar();
                    int newId = idObj != null && idObj != DBNull.Value ? Convert.ToInt32(idObj) : 0;

                    // audit
                    var auditor = HttpContext.Session.GetString("username") ?? "Unknown";
                    AuditService.Log(auditor, "Add Product", "Products", newId, $"Name={model.Name}; Price={model.Price}; Stock={model.Stock}");
                }
            }
            catch (Exception ex)
            {
                // surface the exception to the UI for debugging; in production log instead
                Console.WriteLine("AddProduct error: " + ex);
                TempData["Error"] = "Database error: " + ex.Message;
                model.Categories = GetCategories();
                model.Suppliers = GetSuppliers();
                return View(model);
            }

            return RedirectToAction("Products");
        }

        // ---------------- CATEGORIES ----------------
        public IActionResult Categories()
        {
            var categories = new List<dynamic>();
            using (var con = DbHelper.GetConnection())
            {
                con.Open();
                var cmd = new OleDbCommand("SELECT category_id, category_name, description FROM Categories", con);
                var dr = cmd.ExecuteReader();
                while (dr.Read())
                {
                    categories.Add(new
                    {
                        Id = dr["category_id"],
                        Name = dr["category_name"],
                        Description = dr["description"]
                    });
                }
            }
            return View(categories);
        }

        [AdminOnly]
        public IActionResult AddCategory()
        {
            // render partial for AJAX requests (modal)
            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                // return a small typed anonymous model so the partial sees expected properties
                var model = new { Id = (int?)null, Name = string.Empty, Description = string.Empty };
                return PartialView("_CategoryForm", model);
            }
            return View();
        }

        [HttpPost]
        [AdminOnly]
        public IActionResult AddCategory(string name, string description)
        {
            using (var con = DbHelper.GetConnection())
            {
                con.Open();
                string sql = "INSERT INTO Categories (category_name, description) VALUES (?,?)";
                var cmd = new OleDbCommand(sql, con);
                cmd.Parameters.AddWithValue("?", name);
                cmd.Parameters.AddWithValue("?", description);
                cmd.ExecuteNonQuery();
            }

            var auditor = HttpContext.Session.GetString("username") ?? "Unknown";
            AuditService.Log(auditor, "Add Category", "Categories", null, $"Name={name}");

            return RedirectToAction("Categories");
        }

        // ---------------- SUPPLIERS ----------------
        public IActionResult Suppliers()
        {
            var suppliers = new List<dynamic>();
            using (var con = DbHelper.GetConnection())
            {
                con.Open();
                var cmd = new OleDbCommand("SELECT supplier_id, supplier_name, contact_person, phone, email FROM Suppliers", con);
                var dr = cmd.ExecuteReader();
                while (dr.Read())
                {
                    suppliers.Add(new
                    {
                        Id = dr["supplier_id"],
                        Name = dr["supplier_name"],
                        Contact = dr["contact_person"],
                        Phone = dr["phone"],
                        Email = dr["email"]
                    });
                }
            }
            return View(suppliers);
        }

        [AdminOnly]
        public IActionResult AddSupplier()
        {
            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                var model = new { Id = (int?)null, Name = string.Empty, Contact = string.Empty, Phone = string.Empty, Email = string.Empty };
                return PartialView("_SupplierForm", model);
            }
            return View();
        }

        [HttpPost]
        [AdminOnly]
        public IActionResult AddSupplier(string name, string contact, string phone, string email)
        {
            using (var con = DbHelper.GetConnection())
            {
                con.Open();
                string sql = "INSERT INTO Suppliers (supplier_name, contact_person, phone, email) VALUES (?,?,?,?)";
                var cmd = new OleDbCommand(sql, con);
                cmd.Parameters.AddWithValue("?", name);
                cmd.Parameters.AddWithValue("?", contact);
                cmd.Parameters.AddWithValue("?", phone);
                cmd.Parameters.AddWithValue("?", email);
                cmd.ExecuteNonQuery();
            }

            var auditor = HttpContext.Session.GetString("username") ?? "Unknown";
            AuditService.Log(auditor, "Add Supplier", "Suppliers", null, $"Name={name}; Contact={contact}");

            return RedirectToAction("Suppliers");
        }

        // ---------------- HELPERS ----------------
        private List<SelectListItem> GetCategories()
        {
            var list = new List<SelectListItem>();
            using (var con = DbHelper.GetConnection())
            {
                con.Open();
                var cmd = new OleDbCommand("SELECT category_id, category_name FROM Categories", con);
                var dr = cmd.ExecuteReader();
                while (dr.Read())
                {
                    list.Add(new SelectListItem
                    {
                        Text = dr["category_name"].ToString(),
                        Value = dr["category_id"].ToString()
                    });
                }
            }
            return list;
        }

        private List<SelectListItem> GetSuppliers()
        {
            var list = new List<SelectListItem>();
            using (var con = DbHelper.GetConnection())
            {
                con.Open();
                var cmd = new OleDbCommand("SELECT supplier_id, supplier_name FROM Suppliers", con);
                var dr = cmd.ExecuteReader();
                while (dr.Read())
                {
                    list.Add(new SelectListItem
                    {
                        Text = dr["supplier_name"].ToString(),
                        Value = dr["supplier_id"].ToString()
                    });
                }
            }
            return list;
        }

        // Resolve current logged-in user's id from session username
        private int? GetCurrentUserId()
        {
            var username = HttpContext.Session.GetString("username");
            if (string.IsNullOrEmpty(username)) return null;
            try
            {
                using var con = DbHelper.GetConnection();
                con.Open();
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

        // Helper to get session username (fallback to 'Unknown')
        private string GetCurrentUsername() => HttpContext.Session.GetString("username") ?? "Unknown";

        // GET: allow Admin and Staff to view product details (read-only for Staff)
        public IActionResult EditProduct(int id)
        {
            ProductViewModel model = null;
            using (var con = DbHelper.GetConnection())
            {
                con.Open();
                string sql = @"SELECT product_id, product_name, category_id, supplier_id, price, stock_qty, reorder_level
                               FROM Products WHERE product_id=?";
                var cmd = new OleDbCommand(sql, con);
                cmd.Parameters.AddWithValue("?", id);
                var dr = cmd.ExecuteReader();
                if (dr.Read())
                {
                    model = new ProductViewModel
                    {
                        Id = Convert.ToInt32(dr["product_id"]),
                        Name = dr["product_name"]?.ToString(),
                        CategoryId = dr["category_id"] != DBNull.Value ? Convert.ToInt32(dr["category_id"]) : (int?)null,
                        SupplierId = dr["supplier_id"] != DBNull.Value ? Convert.ToInt32(dr["supplier_id"]) : (int?)null,
                        Price = dr["price"] != DBNull.Value ? Convert.ToDecimal(dr["price"]) : 0m,
                        Stock = dr["stock_qty"] != DBNull.Value ? Convert.ToInt32(dr["stock_qty"]) : 0,
                        ReorderLevel = dr["reorder_level"] != DBNull.Value ? Convert.ToInt32(dr["reorder_level"]) : 0
                    };
                }
                else
                {
                    return RedirectToAction("Products");
                }
            }

            model.Categories = GetCategories();
            model.Suppliers = GetSuppliers();

            ViewBag.FormAction = "EditProduct";

            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                return PartialView("_ProductForm", model);
            }

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        // Allow Staff or Admin to edit product
        public IActionResult EditProduct(InventorySystemWeb.Models.ProductViewModel model)
        {
            // Basic role check: either Admin or Staff
            var role = HttpContext.Session.GetString("role");
            if (string.IsNullOrEmpty(role) || (role != "Admin" && role != "Staff"))
            {
                return RedirectToAction("Login", "Account");
            }

            if (!ModelState.IsValid)
            {
                model.Categories = GetCategories();
                model.Suppliers = GetSuppliers();
                return View(model);
            }

            try
            {
                using (var con = DbHelper.GetConnection())
                {
                    con.Open();
                    string sql = "UPDATE Products SET product_name=?, category_id=?, supplier_id=?, price=?, stock_qty=?, reorder_level=? WHERE product_id=?";
                    var cmd = new OleDbCommand(sql, con);

                    cmd.Parameters.Add(new OleDbParameter("product_name", OleDbType.VarChar, 255) { Value = (object)(model.Name ?? string.Empty) });
                    cmd.Parameters.Add(new OleDbParameter("category_id", OleDbType.Integer) { Value = model.CategoryId.HasValue && model.CategoryId.Value != 0 ? (object)model.CategoryId.Value : DBNull.Value });
                    cmd.Parameters.Add(new OleDbParameter("supplier_id", OleDbType.Integer) { Value = model.SupplierId.HasValue && model.SupplierId.Value != 0 ? (object)model.SupplierId.Value : DBNull.Value });
                    cmd.Parameters.Add(new OleDbParameter("price", OleDbType.Decimal) { Value = model.Price });
                    cmd.Parameters.Add(new OleDbParameter("stock_qty", OleDbType.Integer) { Value = model.Stock });
                    cmd.Parameters.Add(new OleDbParameter("reorder_level", OleDbType.Integer) { Value = model.ReorderLevel });
                    cmd.Parameters.Add(new OleDbParameter("product_id", OleDbType.Integer) { Value = model.Id });

                    int rows = cmd.ExecuteNonQuery();
                    if (rows <= 0)
                    {
                        TempData["Error"] = "Update returned 0 rows.";
                        model.Categories = GetCategories();
                        model.Suppliers = GetSuppliers();
                        return View(model);
                    }
                }

                // audit
                var auditor = HttpContext.Session.GetString("username") ?? "Unknown";
                AuditService.Log(auditor, "Edit Product", "Products", model.Id, $"Name={model.Name}; Price={model.Price}; Stock={model.Stock}");
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Database error: " + ex.Message;
                model.Categories = GetCategories();
                model.Suppliers = GetSuppliers();
                return View(model);
            }

            return RedirectToAction("Products");
        }

        [AdminOnly]
        public IActionResult DeleteProduct(int id)
        {
            try
            {
                using (var con = DbHelper.GetConnection())
                {
                    con.Open();
                    string sql = "DELETE FROM Products WHERE product_id=?";
                    var cmd = new OleDbCommand(sql, con);
                    cmd.Parameters.AddWithValue("?", id);
                    int rows = cmd.ExecuteNonQuery();
                    if (rows <= 0)
                    {
                        TempData["Error"] = "No product deleted (not found or FK constraint).";
                    }
                    else
                    {
                        var auditor = HttpContext.Session.GetString("username") ?? "Unknown";
                        AuditService.Log(auditor, "Delete Product", "Products", id, $"Deleted product id={id}");
                    }
                }
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Delete failed: " + ex.Message;
            }
            return RedirectToAction("Products");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [AdminOnly]
        public IActionResult DeleteProductPost(int id)
        {
            // mirror behavior of existing DeleteProduct but via POST (safer)
            try
            {
                using (var con = DbHelper.GetConnection())
                {
                    con.Open();
                    string sql = "DELETE FROM Products WHERE product_id=?";
                    var cmd = new OleDbCommand(sql, con);
                    cmd.Parameters.AddWithValue("?", id);
                    int rows = cmd.ExecuteNonQuery();
                    if (rows <= 0)
                    {
                        TempData["Error"] = "No product deleted (not found or FK constraint).";
                    }
                    else
                    {
                        var auditor = HttpContext.Session.GetString("username") ?? "Unknown";
                        AuditService.Log(auditor, "Delete Product", "Products", id, $"Deleted product id={id}");
                    }
                }
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Delete failed: " + ex.Message;
            }
            return RedirectToAction("Products");
        }

        private List<SelectListItem> GetProducts()
        {
            var list = new List<SelectListItem>();
            using var con = DbHelper.GetConnection();
            con.Open();
            var cmd = new OleDbCommand("SELECT product_id, product_name, price FROM Products", con);
            var dr = cmd.ExecuteReader();
            while (dr.Read())
            {
                var text = $"{dr["product_name"]} ({dr["price"]})";
                list.Add(new SelectListItem { Text = text, Value = dr["product_id"].ToString() });
            }
            return list;
        }

        [HttpGet]
        public JsonResult GetProductStock(int id)
        {
            try
            {
                using var con = DbHelper.GetConnection();
                con.Open();
                var cmd = new OleDbCommand("SELECT stock_qty, reorder_level FROM Products WHERE product_id = ?", con);
                cmd.Parameters.AddWithValue("?", id);
                using var dr = cmd.ExecuteReader();
                if (dr.Read())
                {
                    var stock = dr["stock_qty"] != DBNull.Value ? Convert.ToInt32(dr["stock_qty"]) : 0;
                    var reorder = dr["reorder_level"] != DBNull.Value ? Convert.ToInt32(dr["reorder_level"]) : 0;
                    return Json(new { ok = true, stock, reorder });
                }
                return Json(new { ok = false, message = "Product not found" });
            }
            catch (Exception ex)
            {
                return Json(new { ok = false, message = ex.Message });
            }
        }

        // New: search endpoint used by transaction autocomplete
        [HttpGet]
        public JsonResult SearchProducts(string q)
        {
            try
            {
                var items = new List<object>();
                using var con = DbHelper.GetConnection();
                con.Open();
                // Use parameterized LIKE query (Access supports % as wildcard)
                var cmd = new OleDbCommand("SELECT TOP 10 product_id, product_name, price, stock_qty FROM Products WHERE product_name LIKE ? OR CStr(product_id) LIKE ? ORDER BY product_name ASC", con);
                var term = "%" + (q ?? string.Empty) + "%";
                cmd.Parameters.AddWithValue("?", term);
                cmd.Parameters.AddWithValue("?", term);
                using var dr = cmd.ExecuteReader();
                while (dr.Read())
                {
                    items.Add(new
                    {
                        id = Convert.ToInt32(dr["product_id"]),
                        name = dr["product_name"]?.ToString() ?? string.Empty,
                        price = dr["price"] != DBNull.Value ? Convert.ToDecimal(dr["price"]) : 0m,
                        stock = dr["stock_qty"] != DBNull.Value ? Convert.ToInt32(dr["stock_qty"]) : 0
                    });
                }

                return Json(new { ok = true, items });
            }
            catch (Exception ex)
            {
                return Json(new { ok = false, message = ex.Message });
            }
        }

        // General search across users, products, categories, suppliers
        [HttpGet]
        public JsonResult SearchAll(string q)
        {
            try
            {
                var term = "%" + (q ?? string.Empty) + "%";
                var users = new List<object>();
                var products = new List<object>();
                var categories = new List<object>();
                var suppliers = new List<object>();

                using var con = DbHelper.GetConnection();
                con.Open();

                // Users
                try
                {
                    using var ucmd = new OleDbCommand("SELECT TOP 8 user_id, full_name, username FROM Users WHERE full_name LIKE ? OR username LIKE ? ORDER BY full_name ASC", con);
                    ucmd.Parameters.AddWithValue("?", term);
                    ucmd.Parameters.AddWithValue("?", term);
                    using var dr = ucmd.ExecuteReader();
                    while (dr.Read())
                    {
                        users.Add(new
                        {
                            id = dr["user_id"],
                            name = dr["full_name"]?.ToString(),
                            username = dr["username"]?.ToString()
                        });
                    }
                }
                catch { /* ignore users if table/schema missing */ }

                // Products
                try
                {
                    using var pcmd = new OleDbCommand("SELECT TOP 10 product_id, product_name, price FROM Products WHERE product_name LIKE ? OR CStr(product_id) LIKE ? ORDER BY product_name ASC", con);
                    pcmd.Parameters.AddWithValue("?", term);
                    pcmd.Parameters.AddWithValue("?", term);
                    using var dr = pcmd.ExecuteReader();
                    while (dr.Read())
                    {
                        products.Add(new
                        {
                            id = Convert.ToInt32(dr["product_id"]),
                            name = dr["product_name"]?.ToString(),
                            price = dr["price"] != DBNull.Value ? Convert.ToDecimal(dr["price"]) : 0m
                        });
                    }
                }
                catch { }

                // Categories
                try
                {
                    using var ccmd = new OleDbCommand("SELECT TOP 8 category_id, category_name FROM Categories WHERE category_name LIKE ? ORDER BY category_name ASC", con);
                    ccmd.Parameters.AddWithValue("?", term);
                    using var dr = ccmd.ExecuteReader();
                    while (dr.Read())
                    {
                        categories.Add(new
                        {
                            id = dr["category_id"],
                            name = dr["category_name"]?.ToString()
                        });
                    }
                }
                catch { }

                // Suppliers
                try
                {
                    using var scmd = new OleDbCommand("SELECT TOP 8 supplier_id, supplier_name FROM Suppliers WHERE supplier_name LIKE ? ORDER BY supplier_name ASC", con);
                    scmd.Parameters.AddWithValue("?", term);
                    using var dr = scmd.ExecuteReader();
                    while (dr.Read())
                    {
                        suppliers.Add(new
                        {
                            id = dr["supplier_id"],
                            name = dr["supplier_name"]?.ToString()
                        });
                    }
                }
                catch { }

                return Json(new { ok = true, users, products, categories, suppliers });
            }
            catch (Exception ex)
            {
                return Json(new { ok = false, message = ex.Message });
            }
        }

        public IActionResult AddTransaction()
        {
            var model = new InventorySystemWeb.Models.TransactionCreateViewModel
            {
                Products = GetProducts()
            };
            // start with one empty line
            model.Lines.Add(new InventorySystemWeb.Models.TransactionLine { Quantity = 1 });
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult AddTransaction(InventorySystemWeb.Models.TransactionCreateViewModel model)
        {
            model.Lines = model.Lines?.Where(l => l.ProductId != 0 && l.Quantity > 0).ToList() ?? new List<InventorySystemWeb.Models.TransactionLine>();
            if (!model.Lines.Any())
            {
                TempData["Error"] = "Add at least one product with quantity > 0.";
                model.Products = GetProducts();
                return View(model);
            }

            // fetch product price and check availability (read first, enforce on update)
            var enriched = new List<(int ProductId, string Name, decimal Price, int Qty)>();
            using (var con = DbHelper.GetConnection())
            {
                con.Open();
                foreach (var line in model.Lines)
                {
                    var cmd = new OleDbCommand("SELECT product_name, price, stock_qty FROM Products WHERE product_id=?", con);
                    cmd.Parameters.AddWithValue("?", line.ProductId);
                    using var dr = cmd.ExecuteReader();
                    if (!dr.Read())
                    {
                        TempData["Error"] = $"Product not found (id={line.ProductId}).";
                        model.Products = GetProducts();
                        return View(model);
                    }
                    var name = dr["product_name"]?.ToString() ?? $"#{line.ProductId}";
                    var price = dr["price"] != DBNull.Value ? Convert.ToDecimal(dr["price"]) : 0m;
                    var stock = dr["stock_qty"] != DBNull.Value ? Convert.ToInt32(dr["stock_qty"]) : 0;
                    if (line.Quantity > stock)
                    {
                        TempData["Error"] = $"Insufficient stock for {name}. Available: {stock}";
                        model.Products = GetProducts();
                        return View(model);
                    }
                    enriched.Add((line.ProductId, name, price, line.Quantity));
                }
            }

            // insert transaction + details inside DB transaction; update stock with conditional UPDATE to avoid race
            using (var con = DbHelper.GetConnection())
            {
                con.Open();
                using var tran = con.BeginTransaction();
                try
                {
                    decimal total = enriched.Sum(x => x.Price * x.Qty);

                    // attempt to include user_id if Transactions table requires it
                    int? userId = null;
                    var username = HttpContext.Session.GetString("username");
                    if (!string.IsNullOrEmpty(username))
                    {
                        try
                        {
                            using var ucmd = new OleDbCommand("SELECT user_id FROM Users WHERE username=?", con, tran);
                            ucmd.Parameters.AddWithValue("?", username);
                            var uo = ucmd.ExecuteScalar();
                            if (uo != null && uo != DBNull.Value) userId = Convert.ToInt32(uo);
                        }
                        catch { /* ignore */ }
                    }

                    bool hasUserIdColumn = false;
                    try
                    {
                        using var chk = new OleDbCommand("SELECT TOP 1 [user_id] FROM Transactions", con, tran);
                        chk.ExecuteScalar();
                        hasUserIdColumn = true;
                    }
                    catch (OleDbException)
                    {
                        hasUserIdColumn = false;
                    }

                    OleDbCommand insertTrans;
                    if (hasUserIdColumn)
                    {
                        insertTrans = new OleDbCommand("INSERT INTO Transactions (transaction_date, total_amount, user_id) VALUES (?,?,?)", con, tran);
                        insertTrans.Parameters.Add(new OleDbParameter("transaction_date", OleDbType.Date) { Value = DateTime.Now });
                        insertTrans.Parameters.Add(new OleDbParameter("total_amount", OleDbType.Decimal) { Value = total });

                        if (userId.HasValue)
                        {
                            insertTrans.Parameters.Add(new OleDbParameter("user_id", OleDbType.Integer) { Value = userId.Value });
                        }
                        else
                        {
                            // try to supply any existing user_id to satisfy FK if necessary
                            try
                            {
                                var any = new OleDbCommand("SELECT TOP 1 user_id FROM Users", con, tran).ExecuteScalar();
                                if (any != null && any != DBNull.Value)
                                    insertTrans.Parameters.Add(new OleDbParameter("user_id", OleDbType.Integer) { Value = Convert.ToInt32(any) });
                                else
                                    insertTrans.Parameters.Add(new OleDbParameter("user_id", OleDbType.Integer) { Value = DBNull.Value });
                            }
                            catch
                            {
                                insertTrans.Parameters.Add(new OleDbParameter("user_id", OleDbType.Integer) { Value = DBNull.Value });
                            }
                        }
                    }
                    else
                    {
                        insertTrans = new OleDbCommand("INSERT INTO Transactions (transaction_date, total_amount) VALUES (?,?)", con, tran);
                        insertTrans.Parameters.Add(new OleDbParameter("transaction_date", OleDbType.Date) { Value = DateTime.Now });
                        insertTrans.Parameters.Add(new OleDbParameter("total_amount", OleDbType.Decimal) { Value = total });
                    }

                    insertTrans.ExecuteNonQuery();

                    var idCmd = new OleDbCommand("SELECT @@IDENTITY", con, tran);
                    var idObj = idCmd.ExecuteScalar();
                    int transactionId = Convert.ToInt32(idObj);

                    foreach (var item in enriched)
                    {
                        // conditional update to ensure stock is still sufficient
                        var upd = new OleDbCommand("UPDATE Products SET stock_qty = stock_qty - ? WHERE product_id = ? AND stock_qty >= ?", con, tran);
                        upd.Parameters.Add(new OleDbParameter("qty", OleDbType.Integer) { Value = item.Qty });
                        upd.Parameters.Add(new OleDbParameter("pid", OleDbType.Integer) { Value = item.ProductId });
                        upd.Parameters.Add(new OleDbParameter("req", OleDbType.Integer) { Value = item.Qty });
                        int affected = upd.ExecuteNonQuery();
                        if (affected == 0)
                        {
                            tran.Rollback();
                            TempData["Error"] = $"Insufficient stock for {item.Name} (concurrent update).";
                            model.Products = GetProducts();
                            return View(model);
                        }

                        var insertDet = new OleDbCommand("INSERT INTO Transaction_Details (transaction_id, product_id, quantity, unit_price) VALUES (?,?,?,?)", con, tran);
                        insertDet.Parameters.Add(new OleDbParameter("transaction_id", OleDbType.Integer) { Value = transactionId });
                        insertDet.Parameters.Add(new OleDbParameter("product_id", OleDbType.Integer) { Value = item.ProductId });
                        insertDet.Parameters.Add(new OleDbParameter("quantity", OleDbType.Integer) { Value = item.Qty });
                        insertDet.Parameters.Add(new OleDbParameter("unit_price", OleDbType.Decimal) { Value = item.Price });
                        insertDet.ExecuteNonQuery();
                    }

                    tran.Commit();

                    // audit after successful commit
                    var auditor = HttpContext.Session.GetString("username") ?? "Unknown";
                    AuditService.Log(auditor, "Add Transaction", "Transactions", transactionId, $"Total={total}; Items={enriched.Count}");
                }
                catch (OleDbException ex)
                {
                    tran.Rollback();
                    TempData["Error"] = "Database error: " + ex.Message;
                    model.Products = GetProducts();
                    return View(model);
                }
                catch (Exception ex)
                {
                    tran.Rollback();
                    TempData["Error"] = "Database error: " + ex.Message;
                    model.Products = GetProducts();
                    return View(model);
                }
            }

            return RedirectToAction("Products");
        }

        // ========================
        // Reports
        // ========================

        public IActionResult ProductStock()
        {
            var products = new List<ProductViewModel>();
            using (var con = DbHelper.GetConnection())
            {
                con.Open();
                string sql = @"SELECT p.product_id, p.product_name, p.category_id, c.category_name,
                                      p.supplier_id, s.supplier_name, p.price, p.stock_qty, p.reorder_level
                               FROM (Products p
                               LEFT JOIN Categories c ON p.category_id = c.category_id)
                               LEFT JOIN Suppliers s ON p.supplier_id = s.supplier_id";
                var cmd = new OleDbCommand(sql, con);
                using var dr = cmd.ExecuteReader();
                while (dr.Read())
                {
                    products.Add(new ProductViewModel
                    {
                        Id = Convert.ToInt32(dr["product_id"]),
                        Name = dr["product_name"]?.ToString(),
                        CategoryId = dr["category_id"] != DBNull.Value ? Convert.ToInt32(dr["category_id"]) : (int?)null,
                        CategoryName = dr["category_name"]?.ToString(),
                        SupplierId = dr["supplier_id"] != DBNull.Value ? Convert.ToInt32(dr["supplier_id"]) : (int?)null,
                        SupplierName = dr["supplier_name"]?.ToString(),
                        Price = dr["price"] != DBNull.Value ? Convert.ToDecimal(dr["price"]) : 0m,
                        Stock = dr["stock_qty"] != DBNull.Value ? Convert.ToInt32(dr["stock_qty"]) : 0,
                        ReorderLevel = dr["reorder_level"] != DBNull.Value ? Convert.ToInt32(dr["reorder_level"]) : 0
                    });
                }
            }
            return View(products);
        }

        public IActionResult LowStock()
        {
            var list = new List<dynamic>();
            using (var con = DbHelper.GetConnection())
            {
                con.Open();
                string sql = "SELECT product_name, stock_qty FROM Products WHERE stock_qty <= reorder_level ORDER BY stock_qty ASC";
                var cmd = new OleDbCommand(sql, con);
                using var dr = cmd.ExecuteReader();
                while (dr.Read())
                {
                    list.Add(new { name = dr["product_name"].ToString(), stock = dr["stock_qty"] });
                }
            }
            return View(list); // uses existing LowStock.cshtml
        }

        public IActionResult SalesByDate(DateTime? start, DateTime? end)
        {
            start ??= DateTime.Now.AddDays(-30);
            end ??= DateTime.Now;
            var list = new List<dynamic>();
            using (var con = DbHelper.GetConnection())
            {
                con.Open();
                string sql = "SELECT transaction_id, transaction_date, total_amount FROM Transactions WHERE transaction_date BETWEEN ? AND ? ORDER BY transaction_date DESC";
                var cmd = new OleDbCommand(sql, con);
                cmd.Parameters.Add(new OleDbParameter("start", OleDbType.Date) { Value = start.Value });
                cmd.Parameters.Add(new OleDbParameter("end", OleDbType.Date) { Value = end.Value });
                using var dr = cmd.ExecuteReader();
                while (dr.Read())
                {
                    list.Add(new { Id = dr["transaction_id"], Date = dr["transaction_date"], Total = dr["total_amount"] });
                }
            }
            ViewBag.Start = start.Value.ToString("yyyy-MM-dd");
            ViewBag.End = end.Value.ToString("yyyy-MM-dd");
            return View(list);
        }

        // Reports page (charts and filters)
        [AdminOnly]
        public IActionResult Reports(DateTime? start, DateTime? end)
        {
            // default to last 30 days
            start ??= DateTime.Now.AddDays(-30);
            end ??= DateTime.Now;
            ViewBag.Start = start.Value.ToString("yyyy-MM-dd");
            ViewBag.End = end.Value.ToString("yyyy-MM-dd");
            return View();
        }

        // Returns JSON data for reports (sales by date and top products)
        [HttpGet]
        [AdminOnly]
        public JsonResult GetReportData(DateTime? start, DateTime? end, string groupBy = "day")
        {
            try
            {
                start ??= DateTime.Now.AddDays(-30);
                end ??= DateTime.Now;

                var salesPoints = new List<(DateTime Date, decimal Total)>();
                var topProducts = new List<object>();

                using (var con = DbHelper.GetConnection())
                {
                    con.Open();

                    // fetch transactions in range
                    using (var cmd = new OleDbCommand("SELECT transaction_date, total_amount FROM Transactions WHERE transaction_date BETWEEN ? AND ? ORDER BY transaction_date ASC", con))
                    {
                        cmd.Parameters.Add(new OleDbParameter("start", System.Data.OleDb.OleDbType.Date) { Value = start.Value });
                        cmd.Parameters.Add(new OleDbParameter("end", System.Data.OleDb.OleDbType.Date) { Value = end.Value });
                        using var dr = cmd.ExecuteReader();
                        while (dr.Read())
                        {
                            DateTime dt = dr["transaction_date"] != DBNull.Value ? Convert.ToDateTime(dr["transaction_date"]) : DateTime.MinValue;
                            decimal tot = dr["total_amount"] != DBNull.Value ? Convert.ToDecimal(dr["total_amount"]) : 0m;
                            salesPoints.Add((dt, tot));
                        }
                    }

                    // top products aggregation from Transaction_Details (unchanged)
                    try
                    {
                        string sql = @"SELECT TOP 10 td.product_id, p.product_name, SUM(td.quantity) AS qty, SUM(td.quantity * td.unit_price) AS revenue
                                       FROM Transaction_Details td
                                       LEFT JOIN Products p ON td.product_id = p.product_id
                                       WHERE td.transaction_id IN (SELECT transaction_id FROM Transactions WHERE transaction_date BETWEEN ? AND ?)
                                       GROUP BY td.product_id, p.product_name
                                       ORDER BY qty DESC";
                        using var pcmd = new OleDbCommand(sql, con);
                        pcmd.Parameters.Add(new OleDbParameter("start", System.Data.OleDb.OleDbType.Date) { Value = start.Value });
                        pcmd.Parameters.Add(new OleDbParameter("end", System.Data.OleDb.OleDbType.Date) { Value = end.Value });
                        using var pdr = pcmd.ExecuteReader();
                        while (pdr.Read())
                        {
                            topProducts.Add(new {
                                product_id = pdr["product_id"],
                                name = pdr["product_name"]?.ToString(),
                                qty = pdr["qty"] != DBNull.Value ? Convert.ToInt32(pdr["qty"]) : 0,
                                revenue = pdr["revenue"] != DBNull.Value ? Convert.ToDecimal(pdr["revenue"]) : 0m
                            });
                        }
                    }
                    catch
                    {
                        // ignore top-products failures (older schema might differ)
                    }
                }

                // compute KPI values
                var totalOrders = salesPoints.Count;
                var totalRevenue = salesPoints.Sum(s => s.Total);
                var avgOrder = totalOrders > 0 ? (double)(totalRevenue / totalOrders) : 0.0;

                // Aggregate by requested granularity
                var dict = new SortedDictionary<DateTime, decimal>();
                Func<DateTime, DateTime> keyFor = d => d.Date;
                groupBy = (groupBy ?? "day").ToLowerInvariant();
                if (groupBy == "week")
                {
                    keyFor = d =>
                    {
                        var day = d.Date;
                        int diff = ((int)day.DayOfWeek + 6) % 7; // Monday=0
                        return day.AddDays(-diff).Date;
                    };
                }
                else if (groupBy == "month")
                {
                    keyFor = d => new DateTime(d.Year, d.Month, 1);
                }

                foreach (var p in salesPoints)
                {
                    var k = keyFor(p.Date);
                    if (!dict.ContainsKey(k)) dict[k] = 0m;
                    dict[k] += p.Total;
                }

                // build labels and totals for the grouped range
                var labels = new List<string>();
                var totals = new List<double>();

                DateTime cursor = keyFor(start.Value);
                DateTime limit = keyFor(end.Value);

                while (cursor <= limit)
                {
                    labels.Add(groupBy == "month" ? cursor.ToString("yyyy-MM") : cursor.ToString("yyyy-MM-dd"));
                    totals.Add((double)(dict.ContainsKey(cursor) ? dict[cursor] : 0m));

                    // advance cursor
                    cursor = groupBy == "month" ? cursor.AddMonths(1) : cursor.AddDays(groupBy == "week" ? 7 : 1);
                }

                return Json(new { ok = true, sales = new { labels = labels.ToArray(), totals = totals.ToArray() }, topProducts, totalOrders, totalRevenue, avgOrder });
            }
            catch (Exception ex)
            {
                return Json(new { ok = false, message = ex.Message });
            }
        }

        [AdminOnly]
        public IActionResult InventoryAdjustmentHistory()
        {
            // Use AuditService which already handles preferred/fallback schemas and errors.
            var logs = AuditService.GetRecent(50)
                        .Where(a => string.Equals(a.Entity, "Products", StringComparison.OrdinalIgnoreCase))
                        .ToList();

            return View(logs);
        }

        // ---------------- CATEGORY CRUD (Edit/Delete) ----------------
        [AdminOnly]
        public IActionResult EditCategory(int id)
        {
            dynamic cat = null;
            using (var con = DbHelper.GetConnection())
            {
                con.Open();
                var cmd = new OleDbCommand("SELECT category_id, category_name, description FROM Categories WHERE category_id=?", con);
                cmd.Parameters.AddWithValue("?", id);
                using var dr = cmd.ExecuteReader();
                if (dr.Read())
                {
                    cat = new
                    {
                        Id = Convert.ToInt32(dr["category_id"]),
                        Name = dr["category_name"]?.ToString(),
                        Description = dr["description"]?.ToString()
                    };
                }
            }
            if (cat == null) return RedirectToAction("Categories");
            // If AJAX request (modal) return partial without layout
            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                return PartialView("_CategoryForm", cat);
            }
            return View(cat);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [AdminOnly]
        public IActionResult EditCategory(int id, string name, string description)
        {
            try
            {
                using var con = DbHelper.GetConnection();
                con.Open();
                var cmd = new OleDbCommand("UPDATE Categories SET category_name=?, description=? WHERE category_id=?", con);
                cmd.Parameters.AddWithValue("?", name);
                cmd.Parameters.AddWithValue("?", description);
                cmd.Parameters.AddWithValue("?", id);
                int rows = cmd.ExecuteNonQuery();
                if (rows <= 0) TempData["Error"] = "Update returned 0 rows.";
                else
                {
                    var auditor = HttpContext.Session.GetString("username") ?? "Unknown";
                    AuditService.Log(auditor, "Edit Category", "Categories", id, $"Name={name}");
                }
            }
            catch (OleDbException ex)
            {
                TempData["Error"] = "Database error: " + ex.Message;
            }
            return RedirectToAction("Categories");
        }

        [AdminOnly]
        public IActionResult DeleteCategory(int id)
        {
            try
            {
                using var con = DbHelper.GetConnection();
                con.Open();
                var cmd = new OleDbCommand("DELETE FROM Categories WHERE category_id=?", con);
                cmd.Parameters.AddWithValue("?", id);
                int rows = cmd.ExecuteNonQuery();
                if (rows <= 0)
                {
                    TempData["Error"] = "No category deleted (not found or FK constraint).";
                }
                else
                {
                    var auditor = HttpContext.Session.GetString("username") ?? "Unknown";
                    AuditService.Log(auditor, "Delete Category", "Categories", id, $"Deleted category id={id}");
                }
            }
            catch (OleDbException ex)
            {
                // likely FK constraint
                TempData["Error"] = "Delete failed - related records exist. Remove or reassign dependent products first.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Delete failed: " + ex.Message;
            }
            return RedirectToAction("Categories");
        }

        // ---------------- SUPPLIER CRUD (Edit/Delete) ----------------
        [AdminOnly]
        public IActionResult EditSupplier(int id)
        {
            dynamic sup = null;
            using (var con = DbHelper.GetConnection())
            {
                con.Open();
                var cmd = new OleDbCommand("SELECT supplier_id, supplier_name, contact_person, phone, email FROM Suppliers WHERE supplier_id=?", con);
                cmd.Parameters.AddWithValue("?", id);
                using var dr = cmd.ExecuteReader();
                if (dr.Read())
                {
                    sup = new
                    {
                        Id = Convert.ToInt32(dr["supplier_id"]),
                        Name = dr["supplier_name"]?.ToString(),
                        Contact = dr["contact_person"]?.ToString(),
                        Phone = dr["phone"]?.ToString(),
                        Email = dr["email"]?.ToString()
                    };
                }
            }
            if (sup == null) return RedirectToAction("Suppliers");
            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                return PartialView("_SupplierForm", sup);
            }
            return View(sup);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [AdminOnly]
        public IActionResult EditSupplier(int id, string name, string contact, string phone, string email)
        {
            try
            {
                using var con = DbHelper.GetConnection();
                con.Open();
                var cmd = new OleDbCommand("UPDATE Suppliers SET supplier_name=?, contact_person=?, phone=?, email=? WHERE supplier_id=?", con);
                cmd.Parameters.AddWithValue("?", name);
                cmd.Parameters.AddWithValue("?", contact);
                cmd.Parameters.AddWithValue("?", phone);
                cmd.Parameters.AddWithValue("?", email);
                cmd.Parameters.AddWithValue("?", id);
                int rows = cmd.ExecuteNonQuery();
                if (rows <= 0) TempData["Error"] = "Update returned 0 rows.";
                else
                {
                    var auditor = HttpContext.Session.GetString("username") ?? "Unknown";
                    AuditService.Log(auditor, "Edit Supplier", "Suppliers", id, $"Name={name}; Contact={contact}");
                }
            }
            catch (OleDbException ex)
            {
                TempData["Error"] = "Database error: " + ex.Message;
            }
            return RedirectToAction("Suppliers");
        }

        [AdminOnly]
        public IActionResult DeleteSupplier(int id)
        {
            try
            {
                using var con = DbHelper.GetConnection();
                con.Open();

                // Check dependent products
                var chk = new OleDbCommand("SELECT COUNT(*) FROM Products WHERE supplier_id = ?", con);
                chk.Parameters.AddWithValue("?", id);
                var cntObj = chk.ExecuteScalar();
                int dependent = cntObj != null && cntObj != DBNull.Value ? Convert.ToInt32(cntObj) : 0;

                if (dependent > 0)
                {
                    TempData["Error"] = $"Cannot delete supplier - {dependent} product(s) are assigned to this supplier. Reassign or remove those products first.";
                    return RedirectToAction("Suppliers");
                }

                var cmd = new OleDbCommand("DELETE FROM Suppliers WHERE supplier_id=?", con);
                cmd.Parameters.AddWithValue("?", id);
                int rows = cmd.ExecuteNonQuery();
                if (rows <= 0)
                {
                    TempData["Error"] = "No supplier deleted (not found).";
                }
                else
                {
                    var auditorId = GetCurrentUserId();
                    var auditorName = GetCurrentUsername();
                    AuditService.Log(auditorId, auditorName, "Delete Supplier", "Suppliers", id, $"Deleted supplier id={id}");
                    TempData["Success"] = "Supplier deleted.";
                }
            }
            catch (OleDbException ex)
            {
                TempData["Error"] = "Delete failed - database error: " + ex.Message;
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Delete failed: " + ex.Message;
            }
            return RedirectToAction("Suppliers");
        }

        // Returns current low-stock products for notification
        [HttpGet]
        public JsonResult GetLowStockNotifications(int max = 6)
        {
            try
            {
                var items = new List<object>();
                using var con = DbHelper.GetConnection();
                con.Open();
                // Access SQL: use TOP when max provided
                var sql = max > 0 ? $"SELECT TOP {max} product_id, product_name, stock_qty, reorder_level FROM Products WHERE stock_qty <= reorder_level ORDER BY stock_qty ASC" :
                                    "SELECT product_id, product_name, stock_qty, reorder_level FROM Products WHERE stock_qty <= reorder_level ORDER BY stock_qty ASC";
                using var cmd = new OleDbCommand(sql, con);
                using var dr = cmd.ExecuteReader();
                while (dr.Read())
                {
                    items.Add(new
                    {
                        id = dr["product_id"],
                        name = dr["product_name"]?.ToString(),
                        stock = dr["stock_qty"] != DBNull.Value ? Convert.ToInt32(dr["stock_qty"]) : 0,
                        reorder = dr["reorder_level"] != DBNull.Value ? Convert.ToInt32(dr["reorder_level"]) : 0
                    });
                }
                return Json(new { ok = true, items });
            }
            catch (Exception ex)
            {
                return Json(new { ok = false, message = ex.Message });
            }
        }

        // Diagnostic: list static image files under wwwroot/images and wwwroot/images/team
        [HttpGet]
        public JsonResult ListStaticImages()
        {
            try
            {
                var root = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "images");
                var teamDir = Path.Combine(root, "team");

                var result = new Dictionary<string, object>();

                if (Directory.Exists(root))
                {
                    result["images"] = Directory.GetFiles(root).Select(f => Path.GetFileName(f)).ToArray();
                }
                else
                {
                    result["images"] = new string[0];
                }

                if (Directory.Exists(teamDir))
                {
                    result["team"] = Directory.GetFiles(teamDir).Select(f => Path.GetFileName(f)).ToArray();
                }
                else
                {
                    result["team"] = new string[0];
                }

                return Json(new { ok = true, root = root, teamDir = teamDir, files = result });
            }
            catch (Exception ex)
            {
                return Json(new { ok = false, message = ex.Message });
            }
        }
    }
}
