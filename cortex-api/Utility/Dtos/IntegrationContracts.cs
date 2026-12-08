namespace EstateHub.Utility.Dtos;

/* =============================== integrations ============================== */

/// <summary>
/// One outside service CorHub talks to (Razorpay, SMTP email, Twilio SMS,
/// calling), as the Super Admin's Integrations screen shows it.
/// Secret values are never sent back: only whether one is set and its last
/// few characters.
/// </summary>
public record IntegrationDto(
    string Id,
    string Name,
    string Purpose,
    /// <summary>The Super Admin's on/off switch. Off keeps the keys but stops using them.</summary>
    bool Enabled,
    /// <summary>On, and every key it needs is there.</summary>
    bool Ready,
    /// <summary>"ready", "off" or "incomplete".</summary>
    string Status,
    /// <summary>Whether the Test button can check these keys.</summary>
    bool CanTest,
    /// <summary>Extra lines for the card: a webhook address, what is not built yet.</summary>
    IReadOnlyList<string> Notes,
    IReadOnlyList<IntegrationFieldDto> Fields,
    DateTimeOffset? UpdatedAt);

public record IntegrationFieldDto(
    string Key,
    string Label,
    /// <summary>"text", "secret", "number", "toggle" or "select".</summary>
    string Kind,
    /// <summary>The value, for anything that is not a secret. Null for secrets.</summary>
    string? Value,
    bool HasValue,
    /// <summary>For a secret: "••••3f9a". Null when not set.</summary>
    string? Masked,
    /// <summary>
    /// Where the value comes from: "saved" (this screen), "file" (the server's
    /// appsettings.json), "none", or "unreadable" (saved with another key).
    /// </summary>
    string Source,
    string? Placeholder,
    string? Help,
    IReadOnlyList<string>? Options);

/// <summary>
/// Values are by field key. A secret left out or empty keeps what is saved;
/// put its key in <see cref="Clear"/> to remove it.
/// </summary>
public record SaveIntegrationRequest(
    string Id,
    bool Enabled,
    Dictionary<string, string?>? Values,
    List<string>? Clear);

/// <summary>For email, <see cref="To"/> is where the test message goes (default: the Super Admin).</summary>
public record TestIntegrationRequest(string Id, string? To);

public record IntegrationTestDto(bool Ok, string Message);
