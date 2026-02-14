using Microsoft.AspNetCore.Mvc.Rendering;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace InventorySystemWeb.Models
{
    public class ProductViewModel
    {
        public int Id { get; set; }

        [Required]
        [StringLength(255)]
        public required string Name { get; set; }

        public int? CategoryId { get; set; }
        public string? CategoryName { get; set; }     // made nullable
        public int? SupplierId { get; set; }
        public string? SupplierName { get; set; }     // made nullable

        [Range(0, 99999999.99)]
        public decimal Price { get; set; }

        [Range(0, int.MaxValue)]
        public int Stock { get; set; }

        [Range(0, int.MaxValue)]
        public int ReorderLevel { get; set; }

        public List<SelectListItem>? Categories { get; set; } // made nullable
        public List<SelectListItem>? Suppliers { get; set; }  // made nullable
    }
}
