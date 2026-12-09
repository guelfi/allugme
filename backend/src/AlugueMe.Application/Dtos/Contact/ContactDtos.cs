namespace AlugueMe.Application.Dtos.Contact;

/// <summary>Mensagem enviada pelo formulário público de contato do site.</summary>
/// <param name="Website">Honeypot anti-bot — deve vir vazio; usuários reais não o veem.</param>
public record ContactMessageRequest(
    string Name,
    string Email,
    string Subject,
    string Message,
    string? Website);
