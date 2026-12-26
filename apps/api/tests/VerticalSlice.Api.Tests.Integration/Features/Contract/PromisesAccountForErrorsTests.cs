using VerticalSlice.Api.Tests.Integration.PromiseChecking;

namespace VerticalSlice.Api.Tests.Integration.Features.Contract;

/// <summary>
/// Every error a handler can return is accounted for by its request's promises: named in a statement, returned by the
/// entity method its <c>Does</c> calls, or one any request can return. A rule no statement covers fails here, so it
/// can't be left to a comment.
/// </summary>
public sealed class PromisesAccountForErrorsTests
{
    private const string Unique = "generated names, slugs, emails and phone numbers are always new, so none is ever taken";
    private const string NoSuchReference = "the generated request never names a role, feature or organization that doesn't exist";
    private const string CallerIsThere = "every generated caller still has an account, and an organization";
    private const string CannotSignIn = "the generated password or provider code is always a guess, so nobody gets as far as their account";

    // Errors no statement covers yet, each with why no generated case can reach it. Stating one means a generator that
    // does; until then this lists what the promises don't check. See docs/issues/promises-unstated-errors.md.
    private static readonly Dictionary<(string Request, string Code), string> Unstated = new()
    {
        [("OrganizationCreateCommand", "organization.details_taken")] = Unique,
        [("OrganizationUserCreateCommand", "organization.member_details_taken")] = Unique,
        [("PermissionCreateCommand", "auth.permission_name_taken")] = Unique,
        [("RoleCreateCommand", "auth.role_name_taken")] = Unique,
        [("SoloUserCreateCommand", "user.details_taken")] = Unique,
        [("SoloUserUpdateCommand", "user.details_taken")] = Unique,
        [("UserPatchCommand", "user.details_taken")] = Unique,

        [("OrganizationUserCreateCommand", "organization.role_not_found")] = NoSuchReference,
        [("PermissionCreateCommand", "auth.role_not_found")] = NoSuchReference,
        [("RoleCreateCommand", "auth.organization_not_found")] = NoSuchReference,
        [("ToggleOrganizationFeatureCommand", "feature.not_found")] = NoSuchReference,
        [("ToggleUserFeatureCommand", "feature.not_found")] = NoSuchReference,

        [("GetCurrentOrganizationFeaturesQuery", "organization.not_found")] = CallerIsThere,
        [("GetCurrentUserFeaturesQuery", "current_user.not_found")] = CallerIsThere,
        [("OrganizationCreateCommand", "current_user.not_found")] = CallerIsThere,
        [("UserGetCurrentQuery", "user.not_found")] = CallerIsThere,

        [("LoginWithEmailCommand", "auth.account_inactive")] = CannotSignIn,
        [("LoginWithProviderCommand", "auth.account_inactive")] = CannotSignIn,
        [("LoginWithProviderCommand", "auth.provider_profile_incomplete")] = CannotSignIn,
    };

    private static readonly string[] AnyRequestCanReturn = [nameof(RequestErrors), nameof(PersistenceErrors), nameof(ServerErrors), nameof(PagingErrors)];

    public static TheoryData<string> Requests => [.. RequestPromisesTests.RequestTypes.Select(type => type.Name)];

    [Theory(DisplayName = "Promises: every error a handler can return is accounted for by a statement")]
    [MemberData(nameof(Requests))]
    public void Every_error_is_accounted_for(string request)
    {
        Type type = RequestPromisesTests.RequestTypes.Single(candidate => candidate.Name == request);
        IReadOnlySet<Type> stated = RequestPromiseChecker.StatedErrors(type);

        string[] unaccounted =
        [
            .. HandlerErrors(type)
                .Where(error => !stated.Contains(error) && !IsGeneral(error))
                .Select(OutcomeHttpExtensions.CodeOf)
                .Where(code => !Unstated.ContainsKey((request, code)))
                .Order(StringComparer.Ordinal),
        ];

        unaccounted.Should().BeEmpty(
            $"{request}'s handler can return {string.Join(", ", unaccounted)}, and no statement says when. State each one: " +
            ".Refuses<TError>(when: (it, request, caller) => ...) for a rule, .OthersGet or .SentAgain().Gets for a missing entity, " +
            ".RefusesUnknownInput<TError>() for a secret it doesn't know, or .OtherwiseGets<TError>() after ReadsOnlyIf");
    }

    [Fact(DisplayName = "Promises: an error listed as not stated yet is one a handler returns and no statement covers")]
    public void Unstated_errors_are_still_unstated()
    {
        HashSet<(string, string)> open = [.. RequestPromisesTests.RequestTypes.SelectMany(type =>
            HandlerErrors(type)
                .Where(error => !RequestPromiseChecker.StatedErrors(type).Contains(error) && !IsGeneral(error))
                .Select(error => (type.Name, OutcomeHttpExtensions.CodeOf(error))))];

        Unstated.Keys.Except(open).Should().BeEmpty("each of these is stated now, or no longer returned: remove it from Unstated");
    }

    // Server failures and rate limits aren't promises: one is a failure, not a rule, and the other needs hundreds of
    // requests to reach, so it has its own test.
    private static bool IsGeneral(Type error) =>
        AnyRequestCanReturn.Contains(error.DeclaringType?.Name)
        || OutcomeHttpExtensions.StatusCodeOf(error) is >= 500 or 429;

    // Every error in the Outcome<T, ...> the request's handler returns.
    private static IEnumerable<Type> HandlerErrors(Type request)
    {
        Type outcome = request.Assembly.GetTypes()
            .SelectMany(type => type.GetInterfaces())
            .First(contract => contract.IsGenericType
                               && contract.GetGenericTypeDefinition() == typeof(IRequestHandler<,>)
                               && contract.GetGenericArguments()[0] == request)
            .GetGenericArguments()[1];

        return outcome.GetGenericArguments().Where(type => typeof(Error).IsAssignableFrom(type));
    }
}
