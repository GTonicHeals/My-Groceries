namespace MyGroceries.Features.Receipts.Services;

/// <summary>Server settings for receipts (<c>Receipts:*</c>).</summary>
public sealed class ReceiptOptions
{
    public const string SectionName = "Receipts";

    /// <summary>The most receipts one account may upload per server (UTC) day. Reading is the costliest thing the app does.</summary>
    public int DailyLimit { get; set; } = 20;

    /// <summary>How long one read may take before it is abandoned and the receipt fails.</summary>
    public TimeSpan ReadTimeout { get; set; } = TimeSpan.FromMinutes(3);
}

/// <summary>
/// The local Ollama the receipts are read by (<c>Ollama:*</c>). With no <see cref="Url"/>, receipt reading is
/// turned off and the rest of the app works as before.
/// </summary>
public sealed class OllamaOptions
{
    public const string SectionName = "Ollama";

    /// <summary>Ollama's address, e.g. <c>http://ollama:11434</c>.</summary>
    public string? Url { get; set; }

    /// <summary>The vision model that reads the photos. It must be pulled into Ollama first.</summary>
    public string Model { get; set; } = "qwen2.5vl:7b";

    /// <summary>
    /// The model's context length in tokens, sent as <c>num_ctx</c> with every read. Ollama's own default (4096) is
    /// filled by a full-size phone photo alone and cuts the answer off. Raise it for bigger photos or lines-heavy receipts.
    /// </summary>
    public int ContextLength { get; set; } = 16384;

    /// <summary>
    /// The most tokens the model may write in one answer, sent as <c>num_predict</c> with every read. A model that
    /// loops would otherwise write until the read timeout; this stops it early. A real receipt is far shorter.
    /// </summary>
    public int AnswerLength { get; set; } = 4096;

    /// <summary>Throws, naming the setting, when a configured Ollama has a context or answer length that is not positive.</summary>
    public void EnsureValid()
    {
        if (ContextLength <= 0)
            throw new InvalidOperationException($"Ollama:ContextLength must be a positive number of tokens, such as 16384 (now {ContextLength}).");
        if (AnswerLength <= 0)
            throw new InvalidOperationException($"Ollama:AnswerLength must be a positive number of tokens, such as 4096 (now {AnswerLength}).");
    }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Url);

    /// <summary>Ollama's address as a URI. Throws, naming the setting, when it is not an absolute http(s) address.</summary>
    public static Uri BaseUri(string url) =>
        Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"
            ? uri
            : throw new InvalidOperationException("Ollama:Url must be an absolute http:// or https:// address, such as http://ollama:11434.");
}
