using EstateHub.Utility.Dtos;

namespace EstateHub.BusinessLayer.Interfaces;

/// <summary>
/// Paying the Super Admin straight into their UPI ID or bank account, with no
/// gateway in between.
///
/// A transaction id typed into a box is checked for shape (not an obvious
/// made-up pattern, never used anywhere on CorHub before) and then waits. It
/// proves nothing about the amount, so the plan goes on only when the Super
/// Admin's bank statement shows the full price against that id
/// (IBankStatementService), or the Super Admin approves it by hand.
/// </summary>
public interface IDirectPaymentService
{
    Task<PayeeDetailsDto> PayeeAsync(CancellationToken ct);

    Task<Result<PayeeDetailsDto>> SavePayeeAsync(
        SavePayeeDetailsRequest req, Guid adminId, CancellationToken ct);

    /// <summary>The payee details plus this account's latest claim.</summary>
    Task<DirectPayInfoDto> InfoAsync(Guid accountId, CancellationToken ct);

    /// <summary>
    /// "I have paid." Checked for shape and repeats, then saved as waiting for
    /// the bank statement. Switches nothing on by itself.
    /// </summary>
    Task<Result<DirectClaimDto>> SubmitAsync(
        Guid accountId, SubmitDirectClaimRequest req, CancellationToken ct);

    /// <summary>
    /// "I have paid", with the payment receipt (a screenshot) and the text read
    /// from it on the payer's device. The receipt must show this transaction
    /// id, at least the plan's price, CorHub as the payee and a recent date,
    /// and must not have been used before; then the plan goes on straight
    /// away, and the bank statement confirms it later.
    /// </summary>
    Task<Result<DirectClaimDto>> SubmitReceiptAsync(
        Guid accountId, SubmitDirectClaimRequest req, string? receiptText,
        byte[] image, string fileName, string contentType, CancellationToken ct);

    /// <summary>
    /// The Super Admin's queue. `status` narrows it: submitted (waiting to be
    /// checked by hand), unchecked (switched on automatically, not yet found in
    /// the bank), paid (confirmed), rejected.
    /// </summary>
    Task<IReadOnlyList<DirectClaimDto>> ClaimsAsync(string? status, CancellationToken ct);

    /// <summary>
    /// The money is there. Puts a waiting payment's plan on, or marks an
    /// automatically switched-on one as received.
    /// </summary>
    Task<Result<DirectClaimDto>> ApproveAsync(Guid paymentId, CancellationToken ct);

    /// <summary>
    /// The money is not there. The reason is shown to the customer; a plan
    /// that was switched on automatically is taken back off.
    /// </summary>
    Task<Result<DirectClaimDto>> RejectAsync(Guid paymentId, string? reason, CancellationToken ct);
}
