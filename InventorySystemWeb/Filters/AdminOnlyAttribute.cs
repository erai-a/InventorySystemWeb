using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace InventorySystemWeb.Filters
{
    public class AdminOnlyAttribute : ActionFilterAttribute
    {
        public override void OnActionExecuting(ActionExecutingContext context)
        {
            var role = context.HttpContext.Session.GetString("role");
            if (string.IsNullOrEmpty(role) || role != "Admin")
            {
                // If the request is an AJAX call, return 401 so client-side can handle it
                var xhr = context.HttpContext.Request.Headers["X-Requested-With"];
                if (!string.IsNullOrEmpty(xhr) && xhr == "XMLHttpRequest")
                {
                    context.Result = new StatusCodeResult(401);
                }
                else
                {
                    context.Result = new RedirectToActionResult("Login", "Account", null);
                }
            }
        }
    }
}
