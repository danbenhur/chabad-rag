# chabad-rag

RAG assistant over Chabad Chassidus, built in C#/ASP.NET on Azure (Azure OpenAI + AI Search).

Personal source of truth: github.com/danbenhur/dan-context. Build detail stays in THIS repo; only the strategy layer goes there.

## Run
```
cd src/ChabadRag.Api
dotnet run
# GET http://localhost:5xxx/passage
```

## Steps
1. ✅ ASP.NET project, `GET /passage` returns one hardcoded Tanya passage as JSON.
2. ✅ Passage moved to `data/passage.json`; endpoint reads and deserializes it.
3. ✅ Deployed to Azure App Service (Free F1, .NET 10) with GitHub Actions — every push to `main` goes live.
4. ✅ Full Tanya (Kehot, via Sefaria, CC-BY-NC) chunked: `Tanya/TanyaChunker.cs` cleans the HTML, keeps chapter boundaries, ~1,200-char chunks with 200 overlap, nikud-free copy for search. Endpoints: `GET /chunks/stats`, `GET /chunks/{id}`, `GET /search?q=...` (keyword search — the plain "R" of RAG).
5. ⏳ Next: embeddings (Azure OpenAI) + vector search (Azure AI Search), then hybrid with keyword.
