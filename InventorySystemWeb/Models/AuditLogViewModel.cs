using System;

namespace InventorySystemWeb.Models
{
    public class AuditLogViewModel
    {
        public int Id { get; set; }
        public required string Username { get; set; }
        public required string Action { get; set; }
        public required string Entity { get; set; }
        public int? EntityId { get; set; }
        public required string Details { get; set; }
        public DateTime CreatedAt { get; set; }
    }
}
