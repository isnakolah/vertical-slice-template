namespace VerticalSlice.Api;

public partial class Routes
{
    public static class Todos
    {
        public const string Create   = "/api/todos";
        public const string List     = "/api/todos";
        public const string GetById  = "/api/todos/{id}";
        public const string Update   = "/api/todos/{id}";
        public const string Complete = "/api/todos/{id}/complete";
        public const string Delete   = "/api/todos/{id}";
    }
}
