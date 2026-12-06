using Microsoft.Extensions.Logging;

namespace VerticalSlice.Api.Tests.Integration.Errors;

/// <summary>
/// What every error says to people. <c>title</c> names the kind of failure and never changes; <c>detail</c> says what
/// happened this time and what to do about it (RFC 9457).
/// </summary>
public class ErrorTextTests
{
    // The kernel's errors (RequestErrors, ServerErrors...) and the app's (TodoErrors...).
    private static readonly Type[] AllErrors = typeof(Error).Assembly.GetTypes()
        .Concat(typeof(Program).Assembly.GetTypes())
        .Where(type => type.IsAssignableTo(typeof(Error)) && !type.IsAbstract)
        .ToArray();

    public static TheoryData<Type> ErrorTypes => new TheoryData<Type>(AllErrors);

    [Theory(DisplayName = "Errors: every error writes its own detail, not a copy of its title")]
    [MemberData(nameof(ErrorTypes))]
    public void EveryError_HasItsOwnDetail(Type error)
    {
        error.GetProperty(nameof(Error.Detail))!.DeclaringType.Should().Be(error);
    }

    [Fact(DisplayName = "Errors: every code is unique: two errors never send the same one")]
    public void EveryCode_IsUnique()
    {
        // Every 500 is sent as server.error, on purpose.
        AllErrors
            .Where(type => !type.IsAssignableTo(typeof(UnexpectedError)))
            .Select(OutcomeHttpExtensions.CodeOf)
            .Should().OnlyHaveUniqueItems();
    }

    [Fact(DisplayName = "Errors: a validation problem's detail counts the fields and says to correct them")]
    public void Invalid_CountsItsFields()
    {
        RequestErrors.Invalid one = new RequestErrors.Invalid(ValidationErrors.For("title", "Title must not be empty."));
        RequestErrors.Invalid two = new RequestErrors.Invalid(new ValidationErrors(new Dictionary<string, string[]> { ["title"] = ["a"], ["notes"] = ["b"] }));

        one.Message.Should().Be(two.Message).And.Be("The request is invalid");
        one.Detail.Should().Be("1 field is invalid. Correct it and resend the request.");
        two.Detail.Should().Be("2 fields are invalid. Correct them and resend the request.");
    }

    [Fact(DisplayName = "Errors: the failure behind a 500 is logged with its own code and cause; the client gets server.error")]
    public async Task UnexpectedError_IsLogged()
    {
        RecordingLogger<string> logger = new RecordingLogger<string>();
        ServerErrorLoggingStep<string, Outcome<string, PersistenceErrors.SaveFailed>> step = new(logger);
        TimeoutException cause = new TimeoutException("The database didn't answer.");

        await step.HandleAsync("request", _ => Task.FromResult<Outcome<string, PersistenceErrors.SaveFailed>>(new PersistenceErrors.SaveFailed(cause)), CancellationToken.None);

        RecordingLogger<string>.Entry entry = logger.Entries.Should().ContainSingle().Subject;
        entry.Level.Should().Be(LogLevel.Error);
        entry.Exception.Should().BeSameAs(cause);
        entry.Message.Should().Contain("persistence.save_failed");
    }

    [Fact(DisplayName = "Errors: a success or an error the client can fix isn't logged as a server error")]
    public async Task OtherOutcomes_AreNotLogged()
    {
        RecordingLogger<string> logger = new RecordingLogger<string>();
        ServerErrorLoggingStep<string, Outcome<string, RequestErrors.Forbidden>> step = new(logger);

        await step.HandleAsync("request", _ => Task.FromResult<Outcome<string, RequestErrors.Forbidden>>("done"), CancellationToken.None);
        await step.HandleAsync("request", _ => Task.FromResult<Outcome<string, RequestErrors.Forbidden>>(new RequestErrors.Forbidden()), CancellationToken.None);

        logger.Entries.Should().BeEmpty();
    }
}
