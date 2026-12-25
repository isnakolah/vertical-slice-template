namespace VerticalSlice.Api;

// Each value is a row in the Feature table, holding the flag's overrides and kill switch. Never change a value once
// shipped: the old row is archived and the stored state is lost. Renaming a constant is safe.
public static partial class FeatureKeys
{
    public static class Todos
    {
        public const string GetList  = "Features.Todos.TodoGetList";
        public const string GetById  = "Features.Todos.TodoGetById";
        public const string Create   = "Features.Todos.TodoCreate";
        public const string Update   = "Features.Todos.TodoUpdate";
        public const string Patch    = "Features.Todos.TodoPatch";
        public const string Complete = "Features.Todos.TodoComplete";
        public const string Reopen   = "Features.Todos.TodoReopen";
        public const string Delete   = "Features.Todos.TodoDelete";
        public const string SetDueDate = "Features.Todos.TodoSetDueDate";
        public const string Snooze   = "Features.Todos.TodoSnooze";
    }
}
