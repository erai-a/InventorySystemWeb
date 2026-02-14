using InventorySystemWeb.Data;
using Microsoft.AspNetCore.Mvc;
using System.Data.OleDb;

public class ProductController : Controller
{
    public IActionResult Index()
    {
        List<dynamic> products = new();

        using (var con = DbHelper.GetConnection())
        {
            con.Open();
            string sql = "SELECT * FROM Products";
            OleDbCommand cmd = new(sql, con);
            OleDbDataReader dr = cmd.ExecuteReader();

            while (dr.Read())
            {
                products.Add(new
                {
                    product_id = dr["product_id"],
                    product_name = dr["product_name"],
                    price = dr["price"],
                    stock = dr["stock_qty"]
                });
            }
        }
        return View(products);
    }
}
