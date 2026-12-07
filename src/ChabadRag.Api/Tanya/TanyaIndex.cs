namespace ChabadRag.Api.Tanya;

/// <summary>
/// Holds all chunks in memory (loaded once at startup — a singleton) and offers a first,
/// simple retrieval: keyword search. This is the "R" of RAG in its plainest form;
/// step 5 adds meaning search (embeddings), and later we combine both (hybrid search).
/// </summary>
public class TanyaIndex(string path)
{
    public IReadOnlyList<TanyaChunk> Chunks { get; } = TanyaChunker.Load(path);

    public IEnumerable<(TanyaChunk Chunk, int Score)> Search(string query, int top = 5)
    {
        var words = TanyaChunker.ToPlain(query)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0) return [];

        return Chunks
            .Select(c => (Chunk: c, Score: words.Sum(w => Count(c.PlainText, w))))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .Take(Math.Clamp(top, 1, 20));
    }

    static int Count(string text, string word)
    {
        int count = 0, i = 0;
        while ((i = text.IndexOf(word, i, StringComparison.Ordinal)) >= 0) { count++; i += word.Length; }
        return count;
    }
}
