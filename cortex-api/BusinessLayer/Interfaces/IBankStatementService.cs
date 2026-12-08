using EstateHub.Utility.Dtos;

namespace EstateHub.BusinessLayer.Interfaces;

/// <summary>
/// Checking plan payments against the Super Admin's own bank statement.
///
/// The Super Admin downloads the statement from internet banking and uploads
/// it. Every waiting plan payment is then looked up by its transaction id:
/// found with the full amount → Received; found with less → Not received and
/// the plan switched off; an old transaction, or missing once the statement
/// is well past the payment date → Not received. Money of a plan's price that
/// nobody claimed is listed so it can be sorted out by hand.
/// </summary>
public interface IBankStatementService
{
    /// <summary>Reads the file, keeps its new money-received lines, then matches.</summary>
    Task<Result<BankUploadResultDto>> UploadAsync(
        byte[] file, string fileName, Guid adminId, CancellationToken ct);

    /// <summary>Checks every waiting payment against the lines already uploaded.</summary>
    Task<BankMatchResultDto> MatchAsync(CancellationToken ct);

    Task<BankSummaryDto> SummaryAsync(CancellationToken ct);

    /// <summary>Money of a plan's price that no payment has claimed, newest first.</summary>
    Task<IReadOnlyList<BankLineDto>> UnclaimedAsync(CancellationToken ct);

    /// <summary>Hides a line that is not a plan payment (or shows it again).</summary>
    Task<Result<bool>> IgnoreAsync(Guid lineId, bool ignored, CancellationToken ct);
}
