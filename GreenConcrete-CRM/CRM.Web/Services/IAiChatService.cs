namespace CRM.Web.Services;

public interface IAiChatService
{
    /// <summary>
    /// Asynchronously requests a completion or conversational reply from Khadra AI Assistant.
    /// Supports cloud LLM APIs (Google Gemini / OpenAI) with intelligent domain fallback.
    /// </summary>
    Task<string> AskAsync(IEnumerable<ChatMessage> history, string? contextInfo = null);
}
