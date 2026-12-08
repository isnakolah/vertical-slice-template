# User Journey Test Documentation

Routes are as of the `/api/v1` contract (see "API contract" in the root README). This document outlines comprehensive user journeys that can be tested in the VerticalSlice.Api integration test suite. Each journey represents a real-world user flow through the application's features.

## 🔐 Authentication & Authorization Journeys

### 1. User Registration and Login Journey ✅ *Already Implemented*
- **Path**: Create Solo User → Login → Access Protected Resources
- **Test File**: `UserCreationToLoginJourney.cs`
- **Scenarios**:
  - ✅ Complete successful registration and login
  - ✅ Login fails with incorrect password
  - ✅ Login fails with non-existent email
  - ✅ Multiple users registration and independent login
  - ✅ Duplicate email registration prevention
  - ✅ Invalid email format handling

### 2. Token Management Journey
- **Path**: Login → Access Resources → Refresh Token → Continue Access → Logout
- **Endpoints**: 
  - `POST /api/v1/auth/login`
  - `POST /api/v1/auth/refresh` (takes only the refresh token: no access token)
  - `POST /api/v1/auth/logout` (204)
- **Scenarios**:
  - User logs in and receives access + refresh tokens
  - User accesses protected resources with valid token
  - User refreshes an expired access token using the refresh token, which then stops working
  - A used, revoked, expired or made-up refresh token is a 401 `auth.invalid_refresh_token`
  - User continues accessing resources with new token
  - User logs out and tokens are invalidated
  - Attempt to use invalidated tokens fails

### 3. Social Login Journey
- **Path**: OAuth Provider Login → Account Creation/Link → Access Resources
- **Endpoints**: `POST /api/v1/auth/login/{provider}`
- **Scenarios**:
  - First-time social login creates new account
  - Returning social login user accesses existing account
  - Invalid provider handling
  - OAuth callback error handling

## 👤 User Profile Management Journeys

### 4. User Profile CRUD Journey
- **Path**: Create User → Read Profile → Update Profile → Access Updated Profile
- **Endpoints**:
  - `POST /api/v1/auth/register` (201)
  - `GET /api/v1/users/me`
  - `GET /api/v1/users/{id}`
  - `PUT /api/v1/users/{id}`, `PATCH /api/v1/users/{id}`
- **Scenarios**:
  - User creates account and views own profile
  - User updates profile information successfully
  - User views updated profile information
  - A user in none of the same organizations is a 404; a colleague's profile can be read but not changed (403)
  - Invalid profile update data handling

### 5. User Account Lifecycle Journey
- **Path**: Create → Activate → Use → Deactivate → Attempt Access
- **Endpoints**:
  - `POST /api/v1/auth/register` (201)
  - `POST /api/v1/users/{id}/activate`
  - `DELETE /api/v1/users/{id}` (204)
- **Scenarios**:
  - User account is created in pending state
  - An admin of their organization activates the account
  - User can access resources after activation
  - The user deletes their own account; nobody else can
  - A deleted or inactive user cannot sign in (401) or access resources

## 🏢 Organization Management Journeys

### 6. Solo User to Organization Journey
- **Path**: Create Solo Account → Create Organization → Invite Users → Manage Team
- **Endpoints**:
  - `POST /api/v1/auth/register` (201)
  - `POST /api/v1/organizations` (201)
  - `POST /api/v1/organizations/{organizationId}/members` (201)
- **Scenarios**:
  - Solo user creates personal organization
  - User invites team members to organization
  - Team members join organization
  - Organization owner manages user roles

### 7. Organization User Creation Journey
- **Path**: Create Organization → Add Users → Assign Roles → Collaborate
- **Endpoints**:
  - `POST /api/v1/organizations/{organizationId}/members` (201)
  - `GET /api/v1/organizations/{id}`
- **Scenarios**:
  - An organization admin adds members; a plain member gets a 403 and an outsider a 404
  - Users receive invitation and activate accounts
  - Users collaborate within organization context
  - Role-based access control validation

## 🔑 Permissions and Roles Journey

Creating and changing roles and permissions takes a system admin: anyone else gets a 403. See "Access" in the root README.

### 8. Permission Management Journey
- **Path**: Create Role → Create Permissions → Assign to User → Test Access
- **Endpoints**:
  - `POST /api/v1/roles` (201)
  - `POST /api/v1/permissions` (201)
  - `GET /api/v1/users/{userId}/permissions`
  - `POST /api/v1/permissions/{id}/activate`
  - `POST /api/v1/permissions/{id}/deactivate`
  - `PUT /api/v1/permissions/{id}`, `PATCH /api/v1/permissions/{id}`
- **Scenarios**:
  - System admin creates custom roles and permissions
  - Admin assigns permissions to users
  - Users access resources based on permissions
  - Admin modifies user permissions
  - Access is immediately updated after permission changes
  - Permission activation/deactivation workflow

### 9. Role-Based Access Control Journey ✅ *Covered by `Features/Access/AccessControlTests.cs`*
- **Path**: Create Users with Different Roles → Test Access Boundaries
- **Endpoints**:
  - `GET /api/v1/permissions/types`
  - Various protected endpoints
- **Scenarios**:
  - Create users with different role levels
  - Test access to role-specific resources
  - Verify permission boundaries are enforced
  - Cross-role access attempt failures

## 📊 User Management Admin Journeys

### 10. User Administration Journey
- **Path**: Admin Login → List Users → View Details → Manage Accounts
- **Endpoints**:
  - `GET /api/v1/users` (`q`, `active`, `sort`, `limit`, `cursor`)
  - `GET /api/v1/users/{id}`
  - `POST /api/v1/users/{id}/activate`
- **Scenarios**:
  - A system admin lists every user; anyone else lists the people in their organizations
  - Searching (`q`), filtering (`active`) and sorting the list
  - Viewing a user's details
  - An organization admin activates a member's account
  - Nobody can edit or delete someone else's account (403)

## 🔄 Error Handling and Edge Case Journeys

### 11. Session Management Journey
- **Path**: Multiple Login Sessions → Token Conflicts → Session Cleanup
- **Scenarios**:
  - User logs in from multiple devices
  - Token refresh conflicts handling
  - Session timeout scenarios
  - Forced logout from all sessions

### 12. Data Validation Journey
- **Path**: Attempt Various Invalid Operations → Verify Error Responses
- **Scenarios**:
  - Invalid email formats in registration
  - Weak passwords rejected
  - Required fields validation
  - Data length limit enforcement
  - SQL injection attempt prevention

### 13. Concurrent Operations Journey
- **Path**: Simultaneous User Operations → Conflict Resolution
- **Scenarios**:
  - Multiple users registering with same email simultaneously
  - Concurrent permission updates
  - Race condition handling in user creation

## 🔧 Integration Test Implementation Priority

### High Priority (Core Functionality)
1. ✅ User Registration and Login Journey (Implemented)
2. Token Management Journey
3. User Profile CRUD Journey
4. Permission Management Journey

### Medium Priority (Extended Features)
5. User Account Lifecycle Journey
6. Role-Based Access Control Journey
7. User Administration Journey
8. Solo User to Organization Journey

### Low Priority (Edge Cases & Advanced)
9. Social Login Journey
10. Organization User Creation Journey
11. Session Management Journey
12. Data Validation Journey
13. Concurrent Operations Journey

## 📝 Test Implementation Guidelines

### Test Structure
Each journey should follow this structure:
```csharp
[Fact(DisplayName = "Journey: Description")]
public async Task JourneyName_Scenario_ExpectedOutcome()
{
    // Arrange - Set up test data and preconditions
    // Act - Execute the journey steps
    // Assert - Verify each step and final outcome
}
```

### Common Test Patterns
- **Setup**: Use `FakeData` generators for consistent test data
- **Authentication**: Use `HttpClientHelpers` for login operations
- **Assertions**: Use AwesomeAssertions (the Apache-licensed fork of FluentAssertions) for readable test assertions
- **Cleanup**: Tests should be isolated and not depend on each other

### Test Data Management
- Generate unique emails/phone numbers to avoid conflicts
- Use consistent password patterns that meet validation rules
- Create reusable test user factories for different scenarios

## 🎯 Success Criteria

Each journey test should verify:
- ✅ **Happy Path**: All operations succeed with valid data
- ❌ **Error Cases**: Invalid operations fail with appropriate errors
- 🔒 **Security**: Authorization rules are enforced
- 📊 **Data Integrity**: Database state remains consistent
- ⚡ **Performance**: Operations complete within reasonable time

---

*This document serves as a roadmap for comprehensive integration testing of the VerticalSlice.Api user management system.*
