namespace EstateHub.BusinessLayer.Interfaces;

/// <summary>
/// Which business a caller is acting as.
///
/// Normally that is the one on their token. It is not there when the profile
/// was created after the token was issued — which is every owner who registers
/// and then fills the form in — so the account is the fallback, and the claim
/// is only a way of skipping the lookup.
///
/// A super admin has no business of their own, but has to be able to open the
/// Owner area and see something, so they work on the seeded demo business —
/// exactly what the Angular app does when a super admin visits those screens.
/// </summary>
public interface IBusinessResolver
{
    Task<Guid?> ForCallerAsync(
        Guid? businessOnToken, Guid? accountId, bool isSuperAdmin, CancellationToken ct);
}
