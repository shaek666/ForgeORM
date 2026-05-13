using MiniOrm.Data;
using MiniOrm.Migrations.Commands;

var connStr = Environment.GetEnvironmentVariable("MINIORM_CONN");
if (string.IsNullOrWhiteSpace(connStr))
{
    Console.Error.WriteLine("ERROR: Set MINIORM_CONN environment variable to a PostgreSQL connection string.");
    return 1;
}

// Use the MiniOrm assembly to discover entities
var entityAssembly = typeof(AppDbContext).Assembly;
var runner = new MigrationRunner(connStr, entityAssembly);

var cliArgs = Environment.GetCommandLineArgs().Skip(1).ToArray();

if (cliArgs.Length < 2 || cliArgs[0] != "migrations")
{
    Console.WriteLine("Usage: dotnet run -- migrations <command> [args]");
    Console.WriteLine("Commands:");
    Console.WriteLine("  add <Name>       Generate a new migration file");
    Console.WriteLine("  apply            Run all pending migrations");
    Console.WriteLine("  list             List all migrations with status");
    Console.WriteLine("  rollback         Revert the last applied migration");
    return 1;
}

var command = cliArgs[1].ToLowerInvariant();

switch (command)
{
    case "add":
        if (cliArgs.Length < 3)
        {
            Console.WriteLine("Usage: dotnet run -- migrations add <Name>");
            return 1;
        }
        runner.Add(cliArgs[2]);
        break;

    case "apply":
        runner.Apply();
        break;

    case "list":
        runner.List();
        break;

    case "rollback":
        runner.Rollback();
        break;

    default:
        Console.WriteLine($"Unknown command: {command}");
        return 1;
}

return 0;
