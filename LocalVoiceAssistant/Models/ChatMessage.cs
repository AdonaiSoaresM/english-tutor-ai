namespace LocalVoiceAssistant.Models;

/// <summary>
/// Represents a single message in the conversation history.
/// </summary>
public class ChatMessage
{
    /// <summary>Who sent the message: "User" or "Assistant".</summary>
    public string Role { get; set; } = string.Empty;

    /// <summary>The text content of the message.</summary>
    public string Content { get; set; } = string.Empty;

    /// <summary>Timestamp of when the message was created.</summary>
    public DateTime Timestamp { get; set; } = DateTime.Now;
}
