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

// The notes are the user's data, so they live outside the source code (ADR-001).
var notesPath = builder.Configuration["Engrama:Notes:Path"]
    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "engrama-notes");

// The MCP server does not wait for Ollama: without it, search degrades to keyword-only (ADR-002).
builder.AddDotnetProject("mcp", "../Engrama.Mcp/Engrama.Mcp.csproj")
    .WithReference(database)
    .WithReference(embeddings)
    .WithEnvironment("Engrama__Notes__Path", notesPath)
    .WaitFor(database)
    .WithHttpHealthCheck("/health");

builder.AddDotnetProject("worker", "../Engrama.Worker/Engrama.Worker.csproj")
    .WithReference(database)
    .WithReference(embeddings)
    .WaitFor(database)
    .WaitFor(embeddings);

await builder.Build().RunAsync();
