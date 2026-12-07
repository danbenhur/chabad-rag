namespace ChabadRag.Api.Tanya;

/// <summary>
/// One searchable piece of the Tanya (~1,200 characters), always inside a single chapter,
/// so every answer can cite exactly where it came from.
/// </summary>
/// <param name="Id">Stable id, e.g. "1-5-2" = part 1, chapter 5, chunk 2 ("1-foreword-1" for named sections).</param>
/// <param name="Text">Original text with nikud (for display and quotes).</param>
/// <param name="PlainText">Same text without nikud (for search and, later, embeddings).</param>
public record TanyaChunk(string Id, int Part, string PartName, string Section, int Index, string Text, string PlainText)
{
    public string Citation => $"תניא, {PartName}, {Section}";
}
