using Engrama.Mcp;
using Engrama.ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.Services.AddEngramaMcpServer();

var app = builder.Build();

app.UseSameOriginOnly();

app.MapDefaultEndpoints();
app.MapMcp("/mcp");

await app.RunAsync();
