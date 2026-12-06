using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;

namespace VerticalSlice.Api.Tests.Integration;

internal static class HttpClientHelpers
{
    // Matches how the API writes JSON: Program.cs sends enums as their names.
    private static readonly JsonSerializerOptions ApiJsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    extension(HttpClient client)
    {
        public async Task<string> CreateSoloUser(string email, string password)
        {
            // Generate fake data but create a new DTO with our email/password
            UserCreateRequestDTO fakeData = FakeData.FakeUserCreateRequestDTO.Generate();

            UserCreateRequestDTO userDTO = new UserCreateRequestDTO
            {
                FirstName = fakeData.FirstName,
                LastName = fakeData.LastName,
                Email = email,                 // Use provided email
                Password = password,           // Use provided password
                PhoneNumber = fakeData.PhoneNumber
            };

            // Step 1: Create the user
            HttpResponseMessage createResponse = await client.PostCreateUser(userDTO);
            
            createResponse.StatusCode.Should().Be(HttpStatusCode.Created);
            
            // Step 2: Login the user to get the token
            try
            {
                return await client.LoginAsync(email, password);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Login failed in CreateSoloUser: {ex.Message}");
                throw;
            }
        }

        public Task<HttpResponseMessage> PostCreateUser(UserCreateRequestDTO user) =>
            client.PostAsJsonAsync(
                requestUri: Routes.Auth.Register,
                value: user);

        public async Task<string> CreateOrganization()
        {
            HttpResponseMessage response = await client.PostAsJsonAsync(
                Routes.Organizations.Collection,
                new { Name = "Test Organization", Slug = $"test-org-{Guid.NewGuid():N}", Status = "Active", Addresses = FakeData.FakeOrganizationAddresses() });

            response.StatusCode.Should().Be(HttpStatusCode.Created);

            JsonElement organization = await response.Content.ReadFromJsonAsync<JsonElement>();

            return organization.GetProperty("id").GetString()!;
        }
    }

    extension(HttpContent content)
    {
        /// <summary>A success body: the resource itself, with no envelope around it.</summary>
        public Task<T?> ReadResourceAsync<T>() => content.ReadFromJsonAsync<T>(ApiJsonOptions);

        /// <summary>A page of a collection: <c>{ data, nextCursor }</c>, with nextCursor left out on the last page.</summary>
        public async Task<Page<T>> ReadPageAsync<T>() => (await content.ReadFromJsonAsync<Page<T>>(ApiJsonOptions))!;
    }

    extension(HttpResponseMessage response)
    {
        /// <summary>The resource's version as sent in <c>ETag</c>, for <c>If-Match</c> or <c>If-None-Match</c>.</summary>
        public string ETag => response.Headers.ETag?.Tag ?? throw new InvalidOperationException("The response has no ETag.");

        /// <summary>
        /// A 400 or 409 that names the fields at fault: ProblemDetails whose <c>errors</c> are keyed by JSON path, as the
        /// client sent them ("email", "newUser.phoneNumber", "addresses[0].city"), each with its messages.
        /// </summary>
        public async Task<HttpValidationProblemDetails> ReadValidationProblemAsync()
        {
            response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");

            return (await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>(ApiJsonOptions))!;
        }
    }

    extension(HttpClient client)
    {
        public async Task<string> LoginAsync(string email, string password)
        {
            LoginResponseDTO authResponse = await client.LoginWithDetailsAsync(email, password);
            return authResponse.AccessToken;
        }
        
        public async Task<LoginResponseDTO> LoginWithDetailsAsync(string email, string password)
        {
            LoginWithEmailPasswordRequestDTO loginDTO = new LoginWithEmailPasswordRequestDTO
            {
                Email = email,
                Password = password
            };

            HttpResponseMessage response = await client
                .PostAsJsonAsync(
                    requestUri: Routes.Auth.Login,
                    value: loginDTO
                );

            response.StatusCode.Should().Be(HttpStatusCode.OK);

            return (await response.Content.ReadResourceAsync<LoginResponseDTO>())!;
        }
        
        public async Task<string> CreatePermission()
        {
            // Generate a unique name to avoid conflicts
            string uniqueName = $"TestPermission_{Guid.NewGuid():N}";

            PermissionCreateRequestDTO permissionCreateRequest = new PermissionCreateRequestDTO
            {
                Name = uniqueName,
                Description = "Test permission for testing purposes",
                RoleId = null,
                PermissionTypes = new[] { "RoleBased", "FeatureLock" }
            };

            HttpResponseMessage response = await client.PostAsJsonAsync(
                Routes.Permissions.Collection,
                permissionCreateRequest
            );

            response.StatusCode.Should().Be(HttpStatusCode.Created);

            JsonElement permission = await response.Content.ReadFromJsonAsync<JsonElement>();

            return permission.GetProperty("id").GetString()!;
        }
    }
}
