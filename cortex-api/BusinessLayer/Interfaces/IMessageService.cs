using EstateHub.Utility.Dtos;

namespace EstateHub.BusinessLayer.Interfaces;

/// <summary>
/// Messages a customer writes to a business from a listing.
///
/// Every listing shows a phone number, and sometimes nobody picks up. This is
/// the way round that: the customer writes from the page they are already on,
/// and it reaches the owner as a notification they can answer whenever they
/// get to it.
///
/// Distinct from a lead, which is a requirement broadcast to every matching
/// business. This is one person, one business, one thing they are looking at.
/// </summary>
public interface IMessageService
{
    /// <summary>
    /// Sends a message from a customer. `senderId` is set when they were
    /// signed in and null when they were not — anyone may write, because a
    /// customer who cannot get through should not also have to register.
    /// </summary>
    Task<Result<MessageThreadDto>> SendAsync(
        SendMessageRequest req, Guid? senderId, CancellationToken ct);

    /// <summary>The owner's inbox, newest conversation first.</summary>
    Task<IReadOnlyList<MessageThreadDto>> InboxAsync(
        Guid businessId, bool unreadOnly, CancellationToken ct);

    Task<MessageThreadDto?> ThreadAsync(Guid threadId, Guid? businessId, bool isSuperAdmin, CancellationToken ct);

    /// <summary>What the bell in the header shows.</summary>
    Task<UnreadCountDto> UnreadAsync(Guid businessId, CancellationToken ct);

    /// <summary>The owner answers. This also marks the customer's messages read.</summary>
    Task<Result<MessageThreadDto>> ReplyAsync(
        Guid threadId, string body, Guid? businessId, bool isSuperAdmin, CancellationToken ct);

    /// <summary>Marks everything the customer sent in this thread as read.</summary>
    Task<Result<bool>> MarkReadAsync(
        Guid threadId, Guid? businessId, bool isSuperAdmin, CancellationToken ct);

    /* ------------------------------ the customer --------------------------- */

    /// <summary>
    /// The other side of the same conversations: what a signed-in customer has
    /// written and what came back. Someone who wrote without signing in has no
    /// inbox — their thread is reachable only by the business.
    /// </summary>
    Task<IReadOnlyList<MessageThreadDto>> CustomerThreadsAsync(
        Guid customerId, bool unreadOnly, CancellationToken ct);

    /// <summary>What the bell shows a customer: replies they have not read.</summary>
    Task<UnreadCountDto> CustomerUnreadAsync(Guid customerId, CancellationToken ct);

    Task<MessageThreadDto?> CustomerThreadAsync(Guid threadId, Guid customerId, CancellationToken ct);

    /// <summary>The customer writes again. This also marks the replies read.</summary>
    Task<Result<MessageThreadDto>> CustomerReplyAsync(
        Guid threadId, string body, Guid customerId, CancellationToken ct);

    /// <summary>Clears the customer's notification without writing back.</summary>
    Task<Result<bool>> CustomerMarkReadAsync(Guid threadId, Guid customerId, CancellationToken ct);
}
