// Step 2: the passage lives in a data file. Step 4: the full Tanya, chunked and searchable.
using System.Text.Json;
using ChabadRag.Api.Tanya;

var builder = WebApplication.CreateBuilder(args);

// Load and chunk the Tanya once, share it for every request (dependency injection, singleton).
var tanyaPath = Path.Combine(AppContext.BaseDirectory, "data", "tanya", "tanya-kehot-he.json");
builder.Services.AddSingleton(new TanyaIndex(tanyaPath));

var app = builder.Build();

// data/ is copied next to the app at build/publish (see .csproj), so this works locally and on Azure.
var dataPath = Path.Combine(AppContext.BaseDirectory, "data", "passage.json");
var jsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

app.MapGet("/passage", async () =>
{
    // Read the file as text, then turn the JSON text into a Passage record (deserialize).
    var json = await File.ReadAllTextAsync(dataPath);
    var passage = JsonSerializer.Deserialize<Passage>(json, jsonOptions);
    return passage is null ? Results.Problem("passage.json is empty or invalid") : Results.Ok(passage);
});

// How the Tanya was cut: total chunks, per part, average size.
app.MapGet("/chunks/stats", (TanyaIndex index) => Results.Ok(new
{
    total = index.Chunks.Count,
    averageChars = index.Chunks.Count == 0 ? 0 : (int)index.Chunks.Average(c => c.Text.Length),
    parts = index.Chunks.GroupBy(c => c.PartName).Select(g => new { part = g.Key, chunks = g.Count() }),
}));

// One chunk by id, e.g. /chunks/1-5-1
app.MapGet("/chunks/{id}", (string id, TanyaIndex index) =>
    index.Chunks.FirstOrDefault(c => c.Id == id) is { } chunk ? Results.Ok(chunk) : Results.NotFound());

// Keyword search (first retrieval), e.g. /search?q=נפש האלקית
app.MapGet("/search", (string q, int? top, TanyaIndex index) =>
    Results.Ok(index.Search(q, top ?? 5).Select(x => new
    {
        x.Chunk.Id,
        x.Chunk.Citation,
        x.Score,
        x.Chunk.Text,
    })));

app.Run();

// A record = a small immutable data type. ASP.NET turns it into JSON automatically.
record Passage(string Source, string Text);
