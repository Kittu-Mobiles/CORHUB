namespace EstateHub.DataAccess.Entities;

/// <summary>
/// One step in a business's approval: submitted by the owner, approved,
/// rejected, suspended or reactivated by the Super Admin — with who did it,
/// when, and what they said. Rows are only ever added, so this is the record
/// of how a business came to be allowed on CorHub.
/// </summary>
public class BusinessApprovalEvent
{
    public long Id { get; set; }
    public Guid BusinessId { get; set; }

    /// <summary>What the business became: "pending", "approved", "rejected" or "suspended".</summary>
    public string Status { get; set; } = "";
    public string? Note { get; set; }

    public Guid? ActorId { get; set; }
    /// <summary>The name as it was, kept so the log still reads right if the account changes.</summary>
    public string ActorName { get; set; } = "";
    /// <summary>"owner" or "superadmin".</summary>
    public string ActorRole { get; set; } = "";

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
