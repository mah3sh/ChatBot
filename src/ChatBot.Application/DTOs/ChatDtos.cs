using System.ComponentModel.DataAnnotations;

namespace ChatBot.Application.DTOs;

public record ChatRequest(
    [Required, MinLength(1), MaxLength(2000)] string Question,
    Guid? ConversationId);

public record ChatResponse(
    Guid ConversationId,
    Guid MessageId,
    string Answer,
    IReadOnlyList<string> Sources);

public record ConversationDto(
    Guid Id,
    string Title,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    IReadOnlyList<MessageDto> Messages);

public record MessageDto(
    Guid Id,
    string Role,
    string Content,
    DateTime CreatedAt);
