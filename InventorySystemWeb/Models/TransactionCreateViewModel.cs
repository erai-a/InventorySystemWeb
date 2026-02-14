using Microsoft.AspNetCore.Mvc.Rendering;
using System.Collections.Generic;

namespace InventorySystemWeb.Models
{
    public class TransactionCreateViewModel
    {
        public List<TransactionLine> Lines { get; set; } = new();
        public List<SelectListItem>? Products { get; set; }
    }
}