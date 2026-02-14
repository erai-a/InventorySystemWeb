using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace InventorySystemWeb.Filters
{
    public class StaffOrAdminAttribute : ActionFilterAttribute
    {
        public override void OnActionExecuting(ActionExecutingContext context)
        {
            var role = context.HttpContext.Session.GetString("role");
            if (string.IsNullOrEmpty(role) || (role != "Admin" && role != "Staff"))
            {
                context.Result = new RedirectToActionResult("Login", "Account", null);
            }
        }
    }
}