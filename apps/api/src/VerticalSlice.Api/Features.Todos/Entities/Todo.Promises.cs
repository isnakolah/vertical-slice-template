using VerticalSlice.Api.Features.Organizations.Entities;

namespace VerticalSlice.Api.Features.Todos.Entities;

// What a todo promises, whatever is done to it. Checked by property-based tests (EntityPromisesTests) and after every
// request about one (RequestPromisesTests); listed in its promise snapshot.
public sealed partial class Todo : IHasPromises<Todo>
{
    public static void Promises(Promises<Todo> promises)
    {
        promises.Always("its title has no space around it", todo => todo.Title == todo.Title.Trim());
        promises.Always("its notes are text with no space around it, or none", todo => todo.Notes is null || (todo.Notes.Length > 0 && todo.Notes == todo.Notes.Trim()));
        promises.Always("it has a completion time exactly when it's completed", todo => todo.IsCompleted == todo.CompletedOn is not null);

        promises.When("a todo is created", (OrganizationId organization, string title, string? notes) =>
        {
            Todo todo = Create(organization, title, notes);

            Promise("a new todo is open", !todo.IsCompleted);
            Promise("a new todo has no due date", todo.DueDate is null);
            Promise("a new todo belongs to the organization it was created in", todo.OrganizationId == organization);
        });

        promises.When("a todo is completed", (Todo todo, DateTime time) =>
        {
            Todo before = Snapshot(todo);
            todo.Complete(time);

            Promise("completing a todo again keeps the first completion time", before.IsCompleted ? todo.CompletedOn == before.CompletedOn : todo.CompletedOn == time);
            Promise("completing a todo changes only whether, and when, it's completed",
                todo.Title == before.Title && todo.Notes == before.Notes && todo.DueDate == before.DueDate && todo.OrganizationId == before.OrganizationId);
        });

        promises.When("a todo is reopened", (Todo todo) =>
        {
            Todo before = Snapshot(todo);
            todo.Reopen();

            Promise("a reopened todo is open", !todo.IsCompleted);
            Promise("reopening a todo leaves its due date", todo.DueDate == before.DueDate);
        });

        promises.When("a todo is edited", (Todo todo, string title, string? notes) =>
        {
            Todo before = Snapshot(todo);
            todo.Update(title, notes);

            Promise("editing a todo leaves whether, and when, it was completed", todo.IsCompleted == before.IsCompleted && todo.CompletedOn == before.CompletedOn);
            Promise("editing a todo leaves its due date", todo.DueDate == before.DueDate);
        });

        promises.When("a todo's due date is set", (Todo todo, DateOnly? dueDate) =>
        {
            Todo before = Snapshot(todo);
            todo.SetDueDate(dueDate);

            Promise("a todo is due on the date it was given, or never", todo.DueDate == dueDate);
            Promise("setting a todo's due date changes nothing else",
                todo.Title == before.Title && todo.Notes == before.Notes && todo.OrganizationId == before.OrganizationId
                && todo.IsCompleted == before.IsCompleted && todo.CompletedOn == before.CompletedOn);
        });

        promises.When("a todo is snoozed", (Todo todo, DateTime time) =>
        {
            DateOnly today = DateOnly.FromDateTime(time);
            Todo before = Snapshot(todo);
            todo.Snooze(today);

            Promise("snoozing a completed todo leaves its due date", !before.IsCompleted || todo.DueDate == before.DueDate);
            Promise("an open todo is due after today once it's snoozed", before.IsCompleted || todo.DueDate > today);
            Promise("snoozing a todo that's already due after today leaves its due date", !(before.DueDate > today) || todo.DueDate == before.DueDate);
            Promise("snoozing a todo changes nothing but its due date",
                todo.Title == before.Title && todo.Notes == before.Notes && todo.OrganizationId == before.OrganizationId
                && todo.IsCompleted == before.IsCompleted && todo.CompletedOn == before.CompletedOn);
        });
    }
}
