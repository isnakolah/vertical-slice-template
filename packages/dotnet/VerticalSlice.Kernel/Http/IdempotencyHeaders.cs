namespace VerticalSlice.Kernel;

/// <summary>
/// The headers of the IETF idempotency-key draft. Which requests honour them, and how keys are scoped and stored, is up
/// to each app's filter; the kernel's OpenAPI filter documents them wherever <see cref="IdempotencyErrors"/> can be sent.
/// </summary>
public static class IdempotencyHeaders
{
    /// <summary>Sent by the client: a unique value, such as a UUID, that makes the request safe to retry.</summary>
    public const string Key = "Idempotency-Key";

    /// <summary>Sent back as <c>true</c> when the response is a replay of the first one sent for the key.</summary>
    public const string Replayed = "Idempotent-Replayed";
}
