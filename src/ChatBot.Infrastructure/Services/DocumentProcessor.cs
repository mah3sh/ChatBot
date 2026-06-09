using ChatBot.Domain.Interfaces;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace ChatBot.Infrastructure.Services;

public class DocumentProcessor : IDocumentProcessor
{
    private const int ChunkSize = 800;
    private const int ChunkOverlap = 100;

    public IReadOnlyList<string> ExtractChunks(Stream content, string contentType)
    {
        var text = contentType.Contains("pdf", StringComparison.OrdinalIgnoreCase)
            ? ExtractPdfText(content)
            : ExtractTextFileText(content);

        return ChunkText(text);
    }

    private static string ExtractPdfText(Stream stream)
    {
        // PdfPig needs random access; the blob download stream is forward-only and
        // not seekable, so buffer the bytes first and use the byte[] overload.
        using var ms = new MemoryStream();
        stream.CopyTo(ms);

        using var pdf = PdfDocument.Open(ms.ToArray());
        var sb = new System.Text.StringBuilder();
        foreach (Page page in pdf.GetPages())
            sb.AppendLine(page.Text);
        return sb.ToString();
    }

    private static string ExtractTextFileText(Stream stream)
    {
        using var reader = new StreamReader(stream, leaveOpen: true);
        return reader.ReadToEnd();
    }

    private static IReadOnlyList<string> ChunkText(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return Array.Empty<string>();

        var chunks = new List<string>();
        var i = 0;

        while (i < words.Length)
        {
            var end = Math.Min(i + ChunkSize, words.Length);
            chunks.Add(string.Join(' ', words[i..end]));
            i += ChunkSize - ChunkOverlap;
        }

        return chunks.AsReadOnly();
    }
}
