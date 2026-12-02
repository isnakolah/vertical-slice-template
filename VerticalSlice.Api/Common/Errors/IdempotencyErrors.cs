namespace VerticalSlice.Api;

/// <summary>
/// What an <c>Idempotency-Key</c> can be answered with, as the IETF idempotency-key draft recommends: 400 for a key that
/// can't be used, 409 while the first request with the key is still running, and 422 for a key reused with another payload.
/// </summary>
public static class IdempotencyErrors
{
    /// <summary>The key is empty or longer than 255 characters.</summary>
    public sealed record KeyInvalid()
        : ValidationError("idempotency.key_invalid", "Idempotency-Key must be 1 to 255 characters; a UUID is recommended.", "Idempotency-Key");

    /// <summary>A request with this key is still being processed. Retry after it finishes to get its response.</summary>
    public sealed record InProgress()
        : ConflictError("idempotency.in_progress", "A request with this Idempotency-Key is still being processed. Retry shortly.");

    /// <summary>The key was already used for a different request. Send a new key for a new request.</summary>
    public sealed record KeyReused()
        : UnprocessableError("idempotency.key_reused", "This Idempotency-Key was used for a different request. Use a new key.");
}
