namespace VerticalSlice.Api;

public partial class Routes
{
    public static class ExpenseClaims
    {
        public const string Collection = "api/v1/expense-claims";
        public const string Item       = "api/v1/expense-claims/{id}";
        public const string Submit     = "api/v1/expense-claims/{id}/submit";
        public const string Approve    = "api/v1/expense-claims/{id}/approve";
        public const string Reject     = "api/v1/expense-claims/{id}/reject";
        public const string Pay        = "api/v1/expense-claims/{id}/pay";
    }
}
