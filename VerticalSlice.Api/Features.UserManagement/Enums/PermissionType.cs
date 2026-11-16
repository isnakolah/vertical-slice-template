namespace VerticalSlice.Api.Features.UserManagement.Enums;

// IMPORTANT: Do NOT rename any enum members.
// This enum is stored in the database as a string representation, meaning that the enum's member names are persisted directly.
// Renaming a member will break database integrity and can cause issues with API deserialization.
// If a rename is absolutely necessary, you must:
// 1. Update the existing database records via a proper migration or data update script.
// 2. Update any API contracts and documentation that reference these enum values.
// 3. Ensure backward compatibility for existing data.
// Consult the project documentation and database migration guidelines before making changes.
public enum PermissionType
{
    RoleBased,
    FeatureLock,
    ABTest,
    Paywall
}
