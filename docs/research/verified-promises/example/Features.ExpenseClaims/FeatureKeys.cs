namespace VerticalSlice.Api;

// Each value is a row in the Feature table, holding the flag's overrides and kill switch. Never change a value once
// shipped: the old row is archived and the stored state is lost. Renaming a constant is safe.
public static partial class FeatureKeys
{
    public static class ExpenseClaims
    {
        public const string GetById = "Features.ExpenseClaims.ExpenseClaimGetById";
        public const string Create  = "Features.ExpenseClaims.ExpenseClaimCreate";
        public const string Update  = "Features.ExpenseClaims.ExpenseClaimUpdate";
        public const string Submit  = "Features.ExpenseClaims.ExpenseClaimSubmit";
        public const string Approve = "Features.ExpenseClaims.ExpenseClaimApprove";
        public const string Reject  = "Features.ExpenseClaims.ExpenseClaimReject";
        public const string Pay     = "Features.ExpenseClaims.ExpenseClaimPay";
    }
}
