# User Journey Test Documentation

This document outlines comprehensive user journeys that can be tested in the VerticalSlice.Api integration test suite. Each journey represents a real-world user flow through the application's features.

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
  - `POST /api/users/auth/login/email`
  - `POST /api/users/auth/refresh`
  - `POST /api/users/auth/logout`
- **Scenarios**:
  - User logs in and receives access + refresh tokens
  - User accesses protected resources with valid token
  - User refreshes expired access token using refresh token
  - User continues accessing resources with new token
  - User logs out and tokens are invalidated
  - Attempt to use invalidated tokens fails

### 3. Social Login Journey
- **Path**: OAuth Provider Login → Account Creation/Link → Access Resources
- **Endpoints**: `POST /api/users/login/provider/{provider}`
- **Scenarios**:
  - First-time social login creates new account
  - Returning social login user accesses existing account
  - Invalid provider handling
  - OAuth callback error handling

## 👤 User Profile Management Journeys

### 4. User Profile CRUD Journey
- **Path**: Create User → Read Profile → Update Profile → Access Updated Profile
- **Endpoints**:
  - `POST /api/users/solo`
  - `GET /api/users/me`
  - `GET /api/users/{id}`
  - `PUT /api/users/{id}`
- **Scenarios**:
  - User creates account and views own profile
  - User updates profile information successfully
  - User views updated profile information
  - User attempts to view another user's profile (authorization check)
  - Invalid profile update data handling

### 5. User Account Lifecycle Journey
- **Path**: Create → Activate → Use → Deactivate → Attempt Access
- **Endpoints**:
  - `POST /api/users/solo`
  - `POST /api/users/{id}/activate`
  - `DELETE /api/users/{id}`
- **Scenarios**:
  - User account is created in pending state
  - Admin activates user account
  - User can access resources after activation
  - Admin deactivates/deletes user account
  - Deactivated user cannot access resources

## 🏢 Organization Management Journeys

### 6. Solo User to Organization Journey
- **Path**: Create Solo Account → Create Organization → Invite Users → Manage Team
- **Endpoints**:
  - `POST /api/users/solo`
  - `POST /api/organizations` (inferred)
  - `POST /api/organizations/users` (inferred)
- **Scenarios**:
  - Solo user creates personal organization
  - User invites team members to organization
  - Team members join organization
  - Organization owner manages user roles

### 7. Organization User Creation Journey
- **Path**: Create Organization → Add Users → Assign Roles → Collaborate
- **Endpoints**:
  - `POST /api/organizations/users`
  - `GET /api/organizations/{id}`
- **Scenarios**:
  - Admin creates organization user accounts
  - Users receive invitation and activate accounts
  - Users collaborate within organization context
  - Role-based access control validation

## 🔑 Permissions and Roles Journey

### 8. Permission Management Journey
- **Path**: Create Role → Create Permissions → Assign to User → Test Access
- **Endpoints**:
  - `POST /api/users/role`
  - `POST /api/users/permissions`
  - `GET /api/users/{userId}/permissions`
  - `POST /api/users/permissions/{id}/activate`
  - `POST /api/users/permissions/{id}/deactivate`
  - `PUT /api/users/permissions/{id}`
- **Scenarios**:
  - Admin creates custom roles and permissions
  - Admin assigns permissions to users
  - Users access resources based on permissions
  - Admin modifies user permissions
  - Access is immediately updated after permission changes
  - Permission activation/deactivation workflow

### 9. Role-Based Access Control Journey
- **Path**: Create Users with Different Roles → Test Access Boundaries
- **Endpoints**:
  - `GET /api/users/permission-types`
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
  - `GET /api/users`
  - `GET /api/users/{id}`
  - `PUT /api/users/{id}`
  - `DELETE /api/users/{id}`
- **Scenarios**:
  - Admin views all users in system
  - Admin searches/filters user list
  - Admin views individual user details
  - Admin updates user information
  - Admin activates/deactivates user accounts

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
- **Assertions**: Use FluentAssertions for readable test assertions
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
