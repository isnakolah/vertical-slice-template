// What SaveChangesOrErrorAsync can return, named once so call sites can state the type: `SaveErrors? saveError = ...`.
global using SaveErrors = VerticalSlice.Kernel.Errors<
    VerticalSlice.Api.PersistenceErrors.Duplicate,
    VerticalSlice.Api.PersistenceErrors.ReferenceMissing,
    VerticalSlice.Api.PersistenceErrors.Changed,
    VerticalSlice.Api.PersistenceErrors.SaveFailed>;

namespace VerticalSlice.Api;

/// <summary>
/// The database's own refusals, returned by <c>SaveChangesOrErrorAsync</c>. A handler passes each one on, listing it
/// in its <c>Outcome&lt;...&gt;</c>, or swaps in one of its feature's errors where the client needs a specific code:
/// <code>
/// SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);
///
/// if (saveError != null)
///     return saveError switch
///     {
///         PersistenceErrors.Duplicate duplicate => new OrganizationErrors.DetailsTaken(duplicate.FieldErrors),
///         PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
///         PersistenceErrors.Changed changed => changed,
///         PersistenceErrors.SaveFailed saveFailed => saveFailed,
///     };
/// </code>
/// </summary>
public static class PersistenceErrors
{
    private const string Prefix = "persistence.";

    /// <summary>
    /// A unique index refused the save, such as a slug another request took between the handler's check and its
    /// insert. Names each column at fault, the way a handler's own clash check does.
    /// </summary>
    /// <param name="Properties">The entity properties the index covers; empty when the database didn't say.</param>
    public sealed record Duplicate(IReadOnlyList<string> Properties)
        : ConflictError(Prefix + "duplicate", "A value is already in use"), IHasFieldErrors
    {
        public override string Detail => Properties.Count == 0
            ? "A value in the request must be unique and is already in use. Change it and resend the request."
            : FieldErrors.Summary("already in use", "Change");

        /// <summary>One message for each property, such as <c>Contact email is already in use.</c>; none when the database didn't say which.</summary>
        public ValidationErrors FieldErrors
        {
            get
            {
                Rules rules = new Rules();

                foreach (string property in Properties)
                    rules.Add(property, $"{Words(property)} is already in use.");

                return rules.Errors;
            }
        }
    }

    /// <summary>A foreign key refused the save: the data refers to a row that doesn't exist, or was deleted in between.</summary>
    /// <param name="Properties">The entity properties the key covers; empty when the database didn't say.</param>
    public sealed record ReferenceMissing(IReadOnlyList<string> Properties)
        : ConflictError(Prefix + "reference_missing", "The request refers to something that doesn't exist")
    {
        public override string Detail => "Something the request refers to doesn't exist or was just deleted. Check the ids in it, then resend the request.";
    }

    /// <summary>
    /// A row the save changes was changed or deleted since it was read. On an <see cref="IVersioned"/> entity the
    /// version is a concurrency token, so another request's update in between causes this too. Without one only a
    /// deletion does, and a handler usually answers with its not-found error.
    /// </summary>
    public sealed record Changed()
        : ConflictError(Prefix + "changed", "The data was changed by someone else")
    {
        public override string Detail => "The data was changed or deleted while this request ran, so nothing was saved. Read it again and reapply your change.";
    }

    /// <summary>The database refused the save for any other reason, such as a lost connection.</summary>
    /// <param name="Cause">The exception, for logs. It's never sent to the client.</param>
    public sealed record SaveFailed(Exception Cause)
        : UnexpectedError(Prefix + "save_failed", "The request couldn't be saved", Cause)
    {
        public override string Detail => "The database refused the save. The cause says why.";
    }

    // ContactEmail -> "Contact email", to match the messages handlers write for their own clash checks.
    private static string Words(string property)
    {
        System.Text.StringBuilder words = new System.Text.StringBuilder(property.Length + 4);

        for (int i = 0; i < property.Length; i++)
        {
            char c = property[i];

            if (i > 0 && char.IsUpper(c))
                words.Append(' ').Append(char.ToLowerInvariant(c));
            else
                words.Append(c);
        }

        return words.ToString();
    }
}
