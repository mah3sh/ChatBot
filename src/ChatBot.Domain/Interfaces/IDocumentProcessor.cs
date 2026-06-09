namespace ChatBot.Domain.Interfaces;

public interface IDocumentProcessor
{
    IReadOnlyList<string> ExtractChunks(Stream content, string contentType);
}
