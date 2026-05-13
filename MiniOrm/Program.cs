using MiniOrm.Data;
using MiniOrm.Models;

// Step 1: Already have entities defined in Models/Product.cs and Models/Order.cs
// with [Table], [PrimaryKey], and [Column] attributes.
Console.WriteLine("=== MiniOrm Demo ===");
Console.WriteLine();

// Step 2: Get connection string from environment variable
var connStr = Environment.GetEnvironmentVariable("MINIORM_CONN");
if (string.IsNullOrWhiteSpace(connStr))
{
    Console.Error.WriteLine("ERROR: Set MINIORM_CONN environment variable to a PostgreSQL connection string.");
    Console.Error.WriteLine("Example: $env:MINIORM_CONN = 'Host=localhost;Database=miniorm_demo;Username=postgres;Password=...'");
    return;
}

// Step 3: Create DbContext
Console.WriteLine("Step 1 — Creating DbContext...");
using var db = new AppDbContext(connStr);
Console.WriteLine("  AppDbContext created ✓");
Console.WriteLine();

// Step 3b: Run migrations first via CLI:
//   cd MiniOrm.Migrations && dotnet run -- migrations apply
Console.WriteLine("NOTE: Before running this demo, apply migrations:");
Console.WriteLine("  cd MiniOrm.Migrations && dotnet run -- migrations apply");
Console.WriteLine();

// Step 4: Insert entities
Console.WriteLine("Step 2 — Inserting entities via DbSet...");

var keyboard = new Product
{
    Name = "Keyboard",
    Price = 89.99m,
    Discount = null,
    InStock = true
};

var keyboardId = db.Products.Insert(keyboard);
Console.WriteLine($"  Inserted Product Id={keyboardId}, Name=Keyboard, Price=89.99, Discount=NULL ✓");

var mouse = new Product
{
    Name = "Mouse",
    Price = 49.99m,
    Discount = 5.00m,
    InStock = true
};

var mouseId = db.Products.Insert(mouse);
Console.WriteLine($"  Inserted Product Id={mouseId}, Name=Mouse, Price=49.99, Discount=5.00 ✓");

var order = new Order
{
    ProductId = keyboardId,
    Quantity = 2,
    Total = 179.98m,
    OrderDate = DateTime.UtcNow,
    Shipped = null
};

var orderId = db.Orders.Insert(order);
Console.WriteLine($"  Inserted Order Id={orderId}, ProductId={keyboardId}, Quantity=2 ✓");

Console.WriteLine();

// Step 5: Query by ID
Console.WriteLine("Step 3 — Querying entities by ID...");

var found = db.Products.FindById(keyboardId);
if (found is not null)
{
    var discountStr = found.Discount?.ToString() ?? "NULL";
    Console.WriteLine($"  Found → {found.Name}, Price={found.Price}, Discount={discountStr}");
}

var foundOrder = db.Orders.FindById(orderId);
if (foundOrder is not null)
{
    var shippedStr = foundOrder.Shipped?.ToString() ?? "NULL";
    Console.WriteLine($"  Found Order → Id={foundOrder.Id}, Total={foundOrder.Total}, Shipped={shippedStr}");
}

Console.WriteLine();

// Step 6: Update entity
Console.WriteLine("Step 4 — Updating entity...");

found!.Price = 79.99m;
found.Discount = 5.00m;
db.Products.Update(found);
Console.WriteLine("  Updated → Price=79.99, Discount=5.00 ✓");

// Verify update
var updated = db.Products.FindById(keyboardId);
var updatedDiscount = updated?.Discount?.ToString() ?? "NULL";
Console.WriteLine($"  Verified → Price={updated?.Price}, Discount={updatedDiscount}");

Console.WriteLine();

// Step 7: GetAll
Console.WriteLine("Step 5 — Listing all products...");

var allProducts = db.Products.GetAll();
Console.WriteLine($"  Total products: {allProducts.Count}");
foreach (var p in allProducts)
{
    Console.WriteLine($"    [{p.Id}] {p.Name} — ${p.Price} (InStock: {p.InStock})");
}

Console.WriteLine();

// Step 8: Delete
Console.WriteLine("Step 6 — Deleting product...");

db.Products.Delete(keyboardId);
Console.WriteLine($"  Deleted Id={keyboardId} ✓");

var remaining = db.Products.GetAll();
Console.WriteLine($"  Remaining products: {remaining.Count}");
