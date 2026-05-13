# ForgeORM

Lightweight reflection-based ORM for PostgreSQL built with pure ADO.NET and Npgsql. Features attribute-driven entity mapping, generic CRUD operations, and a command-line migration system inspired by Entity Framework Core.

## Prerequisites

- .NET 10 SDK
- PostgreSQL 14+ (running locally, via Docker, or remotely)
- Npgsql (included via NuGet — the only third-party dependency)

## Project Structure

```
MiniOrm/                  ORM library + demo
├── Attributes/           Custom attributes for entity mapping
│   ├── TableAttribute.cs
│   ├── ColumnAttribute.cs
│   └── PrimaryKeyAttribute.cs
├── Models/               Entity definitions
│   ├── Product.cs
│   └── Order.cs
├── Data/                 Core ORM engine
│   ├── DbContext.cs      Base context class
│   ├── AppDbContext.cs   Concrete context
│   ├── DbSet.cs          Generic CRUD operations
│   ├── TypeMapper.cs     Reflection-based type mapping
│   └── EntityMetadata.cs Runtime metadata models
└── Program.cs            Step-by-step demo

MiniOrm.Migrations/       Migration CLI tool
├── Commands/
│   └── MigrationRunner.cs
└── Program.cs            CLI entry point
```

## Setup

### Option A: Docker (quick start)

```bash
docker run -d \
  --name miniorm-pg \
  -e POSTGRES_USER=postgres \
  -e POSTGRES_PASSWORD=password \
  -e POSTGRES_DB=miniorm_demo \
  -p 5432:5432 \
  postgres:16
```

### Option B: Local PostgreSQL installation

Create a database:

```bash
createdb miniorm_demo
```

Or via SQL:

```sql
CREATE DATABASE miniorm_demo;
```

### Set the connection string

```bash
# PowerShell
$env:MINIORM_CONN = "Host=localhost;Port=5432;Database=miniorm_demo;Username=postgres;Password=password"

# macOS / Linux
export MINIORM_CONN="Host=localhost;Port=5432;Database=miniorm_demo;Username=postgres;Password=password"

# Windows CMD
set MINIORM_CONN=Host=localhost;Port=5432;Database=miniorm_demo;Username=postgres;Password=password
```

## Running Migrations

From the `MiniOrm.Migrations` directory:

```bash
cd MiniOrm.Migrations

# Generate a migration file (CREATE TABLE for all entities)
dotnet run -- migrations add Initial

# Apply all pending migrations to the database
dotnet run -- migrations apply

# List migrations with [applied] or [pending] status
dotnet run -- migrations list

# Rollback the last applied migration
dotnet run -- migrations rollback
```

### Migration file format

Generated files live in `MiniOrm.Migrations/Migrations/` and use this format:

```sql
-- up
CREATE TABLE IF NOT EXISTS products (
  id SERIAL PRIMARY KEY,
  name TEXT NOT NULL,
  price NUMERIC NOT NULL,
  discount NUMERIC NULL,
  in_stock BOOLEAN NOT NULL
);

-- down
DROP TABLE IF EXISTS products;
```

When you add new entities or columns, subsequent `migrations add` commands generate only the differences (ADD COLUMN for new columns on existing tables).

## Running the Demo

After applying migrations, run the demo from the `MiniOrm` directory:

```bash
cd MiniOrm
dotnet run
```

The demo performs all CRUD operations and prints output at each step:

1. Creates a `DbContext` from the connection string
2. Inserts entities with nullable and non-nullable fields
3. Queries by primary key
4. Updates an entity and verifies the change
5. Lists all products
6. Deletes a product and verifies

## Type Mapping

Properties must be annotated with `[Column]` or `[PrimaryKey]` to be mapped. Any property without these attributes is ignored (navigation properties).

| C# type | Postgres type | Nullability |
|---|---|---|
| `int` (PrimaryKey) | `SERIAL` | `PRIMARY KEY` |
| `int` | `INTEGER` | `NOT NULL` |
| `long` | `BIGINT` | `NOT NULL` |
| `float` | `REAL` | `NOT NULL` |
| `double` | `DOUBLE PRECISION` | `NOT NULL` |
| `decimal` | `NUMERIC` | `NOT NULL` |
| `bool` | `BOOLEAN` | `NOT NULL` |
| `DateTime` | `TIMESTAMP` | `NOT NULL` |
| `Guid` | `UUID` | `NOT NULL` |
| `int?`, `long?`, `float?`, `double?`, `decimal?`, `bool?`, `DateTime?`, `Guid?` | same type | `NULL` |
| `string` | `TEXT` | `NOT NULL` |
| `string?` | `TEXT` | `NULL` |

Null detection uses `Nullable.GetUnderlyingType()` for value types and `NullabilityInfoContext` for reference types. Null values in the database round-trip correctly via `DBNull.Value`.

## API

### DbContext

Abstract base class. Concrete contexts inherit and expose `DbSet<T>` properties:

```csharp
public class AppDbContext : DbContext
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Order> Orders => Set<Order>();
    public AppDbContext(string connStr) : base(connStr) { }
}
```

### DbSet\<T\>

| Method | Description |
|---|---|
| `Insert(T entity)` | Parameterised INSERT, returns new row ID via `RETURNING id` |
| `FindById(int id)` | SELECT on PK, maps result to T (null columns → nullable properties) |
| `GetAll()` | SELECT all rows as `List<T>` |
| `Update(T entity)` | SET on all non-PK columns, WHERE on PK |
| `Delete(int id)` | DELETE on PK |

All queries are parameterised with `NpgsqlParameter`. No values are concatenated into SQL strings.

## Docker Cleanup

To stop and remove the container when done:

```bash
docker stop miniorm-pg
docker rm miniorm-pg
```

## Restrictions

- **Only Npgsql** is permitted as a third-party NuGet dependency
- No Dapper, EF Core, or other data-access libraries
- No LINQ provider, lazy loading, or relationship mapping
