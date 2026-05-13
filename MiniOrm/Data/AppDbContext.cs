using MiniOrm.Models;

namespace MiniOrm.Data;

public class AppDbContext : DbContext
{
    public DbSet<Product> Products => 
    Set<Product>();
    public DbSet<Order> Orders => Set<Order>();

    public AppDbContext(string connStr) : base(connStr) { }
}
