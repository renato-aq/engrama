var builder = DistributedApplication.CreateBuilder(args);

// Keep the image versions in sync with docker-compose.yml (ADR-003).
var database = builder.AddPostgres("postgres")
    .WithImage("pgvector/pgvector", "0.8.7-pg18")
    // WithDataVolume picks the path from the image tag and does not understand pgvector's tags.
    .WithVolume("engrama-postgres", "/var/lib/postgresql")
    .AddDatabase("engrama");

var embeddings = builder.AddOllama("ollama")
    .WithImageTag("0.40.19")
    .WithDataVolume("engrama-ollama")
    .AddModel("embeddings", "nomic-embed-text");

// The MCP server does not wait for Ollama: without it, search degrades to keyword-only (ADR-002).
var mcp = builder.AddDotnetProject("mcp", "../Engrama.Mcp/Engrama.Mcp.csproj")
    .WithReference(database)
    .WithReference(embeddings)
    .WaitFor(database)
    .WithHttpHealthCheck("/health");

// The MCP server owns the defaults, so each setting is passed on only when it is set. The name, the
// description and the default project kind of the knowledge base are configuration of every start: only the
// name is recorded (ADR-009, ADR-010).
foreach (var setting in new[] { "Path", "Name", "Description", "DefaultProjectKind" })
{
    var value = builder.Configuration[$"Engrama:Notes:{setting}"];
    if (!string.IsNullOrWhiteSpace(value))
    {
        mcp.WithEnvironment($"Engrama__Notes__{setting}", value);
    }
}

builder.AddDotnetProject("worker", "../Engrama.Worker/Engrama.Worker.csproj")
    .WithReference(database)
    .WithReference(embeddings)
    .WaitFor(database)
    .WaitFor(embeddings);

await builder.Build().RunAsync();
