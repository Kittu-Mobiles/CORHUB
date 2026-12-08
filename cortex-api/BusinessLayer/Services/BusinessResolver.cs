using EstateHub.BusinessLayer.Interfaces;
using EstateHub.DataAccess.Context;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

/// <inheritdoc cref="IBusinessResolver"/>
public class BusinessResolver(EstateHubContext db) : IBusinessResolver
{
    public async Task<Guid?> ForCallerAsync(
        Guid? businessOnToken, Guid? accountId, bool isSuperAdmin, CancellationToken ct)
    {
        if (businessOnToken is not null)
        {
            return businessOnToken;
        }

        // The token predates the profile. An owner who registered and then
        // filled the form in carries a token with no business on it until they
        // sign in again, and nothing they save should depend on that.
        if (accountId is not null)
        {
            var owned = await db.Businesses
                .Where(b => b.OwnerId == accountId)
                .Select(b => (Guid?)b.Id)
                .FirstOrDefaultAsync(ct);

            if (owned is not null)
            {
                return owned;
            }
        }

        if (!isSuperAdmin)
        {
            return null;
        }

        // The oldest business is the seeded demo one.
        return await db.Businesses
            .OrderBy(b => b.CreatedAt)
            .Select(b => (Guid?)b.Id)
            .FirstOrDefaultAsync(ct);
    }
}
