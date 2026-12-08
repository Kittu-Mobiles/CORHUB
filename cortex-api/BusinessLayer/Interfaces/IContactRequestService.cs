using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;

namespace EstateHub.BusinessLayer.Interfaces;

/// <summary>
/// Permission to contact an owner.
///
/// An owner's number is not published. A signed-in user asks for it, the owner
/// accepts or refuses, and both sides are told. A grant covers the business
/// rather than the one listing that prompted it, so somebody let through once
/// does not have to ask again for the next room.
///
/// Phone and WhatsApp are tracked as separate channels because that is how the
/// owner is asked to think about them. They are not separate secrets: a wa.me
/// link carries the number in the URL, so granting WhatsApp discloses the same
/// digits the phone channel protects.
/// </summary>
public interface IContactRequestService
{
    /// <summary>
    /// Raises a request, or reopens one the owner refused earlier. Asking again
    /// while a request is already pending or accepted changes nothing.
    /// </summary>
    Task<Result<ContactRequestDto>> RequestAsync(
        RequestContactRequest req, Guid requesterId, CancellationToken ct);

    /// <summary>The owner's queue: who is asking to reach them.</summary>
    Task<IReadOnlyList<ContactRequestDto>> InboxAsync(Guid businessId, CancellationToken ct);

    /// <summary>The user's side: what they asked for, and what came back.</summary>
    Task<IReadOnlyList<ContactRequestDto>> MineAsync(Guid requesterId, CancellationToken ct);

    /// <summary>Accepts or refuses. A refusal must say why — the user reads it.</summary>
    Task<Result<ContactRequestDto>> DecideAsync(
        DecideContactRequest req, Guid businessId, CancellationToken ct);

    /// <summary>Clears the owner's badge once they have opened the queue.</summary>
    Task MarkSeenByOwnerAsync(Guid businessId, CancellationToken ct);

    /// <summary>Clears the user's badge once they have read the answers.</summary>
    Task MarkSeenByRequesterAsync(Guid requesterId, CancellationToken ct);

    /// <summary>What is waiting on the owner.</summary>
    Task<ContactRequestCountsDto> OwnerCountsAsync(Guid businessId, CancellationToken ct);

    /// <summary>How many answers the user has not read yet.</summary>
    Task<ContactRequestCountsDto> RequesterCountsAsync(Guid requesterId, CancellationToken ct);

    /// <summary>
    /// One business's contact panel for this caller: the numbers they are
    /// allowed to see, and where each request stands if they are not.
    /// </summary>
    Task<ContactAccessDto> AccessAsync(
        Guid businessId, Guid? accountId, bool privileged, CancellationToken ct);

    /// <summary>
    /// Every business this caller may see a given channel for. Read once per
    /// request and used to blank the number out of listings they have not been
    /// let through to — the hiding has to happen on the server, because a
    /// number the API sends is a number the reader already has.
    /// </summary>
    Task<IReadOnlySet<Guid>> GrantedBusinessesAsync(
        Guid? accountId, ContactChannel channel, CancellationToken ct);
}
