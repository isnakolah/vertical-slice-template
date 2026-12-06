namespace VerticalSlice.Kernel;

/// <summary>
/// What an <c>Idempotency-Key</c> can be answered with, as the IETF idempotency-key draft recommends: 400 for a key that
/// can't be used, 409 while the first request with the key is still running, and 422 for a key reused with another payload.
/// </summary>
public static class IdempotencyErrors
{
    /// <summary>The key is empty or longer than 255 characters.</summary>
    public sealed record KeyInvalid()
        : ValidationError("idempotency.key_invalid", "The Idempotency-Key is invalid", "Idempotency-Key")
    {
        public override string Detail => "Idempotency-Key must be 1 to 255 characters. Send a new UUID for each new request.";
    }

    /// <summary>A request with this key is still being processed. Retry after it finishes to get its response.</summary>
    public sealed record InProgress()
        : ConflictError("idempotency.in_progress", "The first request is still being processed")
    {
        public override string Detail => "A request with this Idempotency-Key hasn't finished yet. Wait a moment, then resend it with the same key to get its response.";
    }

    /// <summary>The key was already used for a different request. Send a new key for a new request.</summary>
    public sealed record KeyReused()
        : UnprocessableError("idempotency.key_reused", "The Idempotency-Key was already used")
    {
        public override string Detail => "This Idempotency-Key was used for a different request. Send a new key for a new request, or the original body to replay its response.";
    }
}
