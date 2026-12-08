namespace EstateHub.Utility.Dtos;

/// <summary>
/// What a business-layer call gives back: the value, or the reason it could
/// not be done.
///
/// Services return this rather than throwing or returning ActionResult. A
/// service knows the rule that was broken; only the controller knows what HTTP
/// status that deserves, and only the screen knows how to word it. Keeping the
/// three apart is the point of having the layers at all.
/// </summary>
public sealed class Result<T>
{
    public bool Ok { get; private init; }
    public T? Value { get; private init; }
    public string? Error { get; private init; }
    public ResultCode Code { get; private init; } = ResultCode.Ok;

    public static Result<T> Success(T value) => new() { Ok = true, Value = value };

    /// <summary>The caller asked for something that does not make sense.</summary>
    public static Result<T> Invalid(string error) =>
        new() { Ok = false, Error = error, Code = ResultCode.Invalid };

    /// <summary>No such row.</summary>
    public static Result<T> NotFound(string error = "That no longer exists.") =>
        new() { Ok = false, Error = error, Code = ResultCode.NotFound };

    /// <summary>The row exists but does not belong to this caller.</summary>
    public static Result<T> Forbidden(string error = "That is not yours to change.") =>
        new() { Ok = false, Error = error, Code = ResultCode.Forbidden };
}

public enum ResultCode
{
    Ok,
    Invalid,
    NotFound,
    Forbidden
}
