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
                requestUri: Routes.Users.Register,
                value: user);

        public async Task<string> CreateOrganization()
        {
            HttpResponseMessage response = await client.PostAsJsonAsync(
                Routes.Organizations.Create,
                new { Name = "Test Organization", Slug = $"test-org-{Guid.NewGuid():N}", Status = "Active", Addresses = FakeData.FakeOrganizationAddresses() });

            response.StatusCode.Should().Be(HttpStatusCode.Created);

            JsonElement organization = await response.Content.ReadFromJsonAsync<JsonElement>();

            return organization.GetProperty("id").GetString()!;
        }
    }

    extension(HttpContent content)
    {
        // Endpoints wrap what they return in an ApiResponse.
        public async Task<T?> ReadDataAsync<T>()
        {
            ApiResponse<T>? response = await content.ReadFromJsonAsync<ApiResponse<T>>(ApiJsonOptions);

            return response is null ? default : response.Data;
        }
    }

    extension(HttpResponseMessage response)
    {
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
                    requestUri: Routes.Users.LoginWithEmail,
                    value: loginDTO
                );

            response.StatusCode.Should().Be(HttpStatusCode.OK);

            string jsonString = await response.Content.ReadAsStringAsync();
            JsonDocument jsonDoc = JsonDocument.Parse(jsonString);
            
            if (jsonDoc.RootElement.TryGetProperty("data", out JsonElement dataElement) ||
                jsonDoc.RootElement.TryGetProperty("Data", out dataElement))
            {
                LoginResponseDTO? authResponse = dataElement.Deserialize<LoginResponseDTO>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (authResponse is not null)
                    return authResponse;
            }
            
            throw new InvalidOperationException($"Could not extract auth response from response: {jsonString}");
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
                Routes.Users.CreatePermission,
                permissionCreateRequest
            );

            response.StatusCode.Should().BeOneOf(HttpStatusCode.Created, HttpStatusCode.OK, HttpStatusCode.Forbidden);

            string jsonString = await response.Content.ReadAsStringAsync();
            JsonDocument jsonDoc = JsonDocument.Parse(jsonString);
            
            if (jsonDoc.RootElement.TryGetProperty("data", out JsonElement dataElement) ||
                jsonDoc.RootElement.TryGetProperty("Data", out dataElement))
            {
                if (dataElement.TryGetProperty("id", out JsonElement idElement) ||
                    dataElement.TryGetProperty("Id", out idElement))
                {
                    string? id = idElement.GetString();
                    if (!string.IsNullOrEmpty(id))
                        return id;
                }
            }
            
            throw new InvalidOperationException($"Could not extract permission ID from response: {jsonString}");
        }
    }
}
