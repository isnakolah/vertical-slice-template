using System.Linq.Expressions;
using VerticalSlice.Api.Features.Organizations;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Todos;
using VerticalSlice.Api.Features.Todos.Entities;
using VerticalSlice.Api.Features.Todos.Queries;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Tests.Integration.PromiseChecking;

/// <summary>How each statement reads in a snapshot, and which can't be combined. RequestPromisesTests checks what they mean.</summary>
public sealed class PromiseWordsTests
{
    [Fact(DisplayName = "Promise words: a named condition reads as its name")]
    public void Named_conditions_read_as_words() =>
        Lines(it => it
            .IsAbout<OrganizationUser>()
            .Replaces<UserRole>(which: UserRole.HeldBy, with: request => request.RoleIds)
                .Keeps<UserRole>(which: UserRole.HeldElsewhereBy))
            .Should().Contain([
                "replaces every user role held by the membership with request.RoleIds, keeping those that stay",
                "keeps every user role held elsewhere by the membership",
            ]);

    [Fact(DisplayName = "Promise words: a condition without a name prints its code")]
    public void Unnamed_conditions_print_their_code() =>
        Lines(it => it
            .IsAbout<OrganizationUser>()
            .Deletes()
                .Keeps<UserRole>(which: member => held => held.ApplicationUserId != member.UserId))
            .Should().Contain("keeps every user role where held.ApplicationUserId != member.UserId");

    [Fact(DisplayName = "Promise words: a rule can look at the entity, the request, its caller and what's saved")]
    public void Refusals_see_everything() =>
        Lines(it => it
            .IsAbout<OrganizationUser>()
            .Refuses<OrganizationErrors.LastAdmin>(when: (member, saved) => member.IsAdmin)
            .Refuses<OrganizationErrors.MemberNotFound>(when: (member, request, caller) => member.UserId == caller.Id)
            .Refuses<OrganizationErrors.RoleNotFound>(when: (member, request, caller, saved) => request.RoleIds.Length > 9)
            .Deletes())
            .Should().ContainInOrder(
                "refuses with organization.last_admin when member.IsAdmin",
                "refuses with organization.member_not_found when member.UserId == caller.Id",
                "refuses with organization.role_not_found when request.RoleIds.Length > 9");

    [Fact(DisplayName = "Promise words: emails, what follows and sending it again read as sentences")]
    public void What_follows_reads_as_sentences() =>
        Lines(it => it
            .IsAbout<Todo>()
            .Does((todo, request, caller) => todo.Reopen())
                .Emails(todo => todo.Title)
                .Emails(todo => todo.Title, when: todo => !todo.IsCompleted)
                .Afterwards<TodoGetByIdQuery>().Succeeds()
                .Afterwards<TodoGetByIdQuery>().Gets<TodoErrors.NotFound>()
                .SentAgain().ChangesNothing())
            .Should().ContainInOrder(
                "emails todo.Title",
                "emails todo.Title when !todo.IsCompleted",
                "afterwards, TodoGetByIdQuery succeeds",
                "afterwards, TodoGetByIdQuery gets todo.not_found",
                "sent again, changes nothing");

    [Fact(DisplayName = "Promise words: a delete says what it gets again, and nothing else does")]
    public void Sent_again_fits_the_effect()
    {
        Lines(it => it.IsAbout<Todo>().Deletes().SentAgain().Gets<TodoErrors.NotFound>())
            .Should().Contain("deletes the todo; sent again, gets todo.not_found");

        Refused(it => it.IsAbout<Todo>().Deletes().SentAgain().ChangesNothing()).Should().Contain("can't succeed again");
        Refused(it => it.IsAbout<Todo>().Does((todo, request, caller) => todo.Reopen()).SentAgain().Gets<TodoErrors.NotFound>())
            .Should().Contain("SentAgain().ChangesNothing()");
    }

    [Fact(DisplayName = "Promise words: a statement that could never be checked fails at once")]
    public void Statements_that_mean_nothing_are_refused()
    {
        Refused(it => it.IsSentBy(Audience.Anyone).Answers().Afterwards<TodoGetByIdQuery>().Succeeds()).Should().Contain("Answers has none");
        Refused(it => it.Creates((request, caller) => Todo.Create(caller.OrganizationId, "a", null)).Emails(todo => todo.Title, when: todo => true))
            .Should().Contain("before it's created");
        Refused(it => it.IsAbout<OrganizationUser>().Replaces<UserRole>(which: UserRole.HeldBy, with: request => request.Names))
            .Should().Contain("UserRole needs exactly one member of type String");
    }

    private static string[] Lines(Action<RequestPromises<Request>> state)
    {
        RequestPromises<Request> promises = new();
        state(promises);
        return [.. promises.Describe()];
    }

    private static string Refused(Action<RequestPromises<Request>> state) =>
        FluentActions.Invoking(() => Lines(state)).Should().Throw<InvalidOperationException>().Which.Message;

    private sealed record Request(RoleId[] RoleIds, string[] Names);
}
