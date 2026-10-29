namespace CRM.Web.Services;

/// <summary>
/// Represents a message in the conversational AI assistant chat stream.
/// </summary>
/// <param name="Role">Either 'user' or 'model' (assistant)</param>
/// <param name="Text">The content of the message</param>
/// <param name="IsUser">True if sent by the human user</param>
public record ChatMessage(string Role, string Text, bool IsUser);
