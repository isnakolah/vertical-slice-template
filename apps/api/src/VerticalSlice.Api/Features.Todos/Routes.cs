namespace VerticalSlice.Api;

public partial class Routes
{
    public static class Todos
    {
        public const string Collection = "api/v1/todos";
        public const string Item       = "api/v1/todos/{id}";
        public const string Complete   = "api/v1/todos/{id}/complete";
        public const string Reopen     = "/api/v1/todos/{id}/reopen";
        public const string DueDate    = "/api/v1/todos/{id}/due-date";
        public const string Snooze     = "/api/v1/todos/{id}/snooze";
    }
}
