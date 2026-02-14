namespace InventorySystemWeb.Models
{
    public class UserViewModel
    {
        public int Id { get; set; }
        public required string FullName { get; set; }
        public required string Username { get; set; }
        public required string Password { get; set; }
        public required string Role { get; set; }
    }
}
