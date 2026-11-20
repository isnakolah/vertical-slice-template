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

    public static async Task<string> CreateSoloUser(this HttpClient client, string email, string password)
    {
        // Generate fake data but create a new DTO with our email/password
        var fakeData = FakeData.FakeUserCreateRequestDto.Generate();
        
        var userDto = new UserCreateRequestDto
        {
            FirstName = fakeData.FirstName,
            LastName = fakeData.LastName,
            Email = email,                 // Use provided email
            Password = password,           // Use provided password
            PhoneNumber = fakeData.PhoneNumber
        };
        
        // Step 1: Create the user
        var createResponse = await client.PostCreateUser(userDto);
        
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

    public static Task<HttpResponseMessage> PostCreateUser(this HttpClient client, UserCreateRequestDto user) =>
        client.PostAsJsonAsync(
            requestUri: Routes.Users.Register,
            value: user);

    public static async Task<string> CreateOrganization(this HttpClient client)
    {
        var response = await client.PostAsJsonAsync(
            Routes.Organizations.Create,
            new { Name = "Test Organization", Slug = $"test-org-{Guid.NewGuid():N}", Status = "Active", Addresses = FakeData.FakeOrganizationAddresses() });

        response.StatusCode.Should().Be(HttpStatusCode.Created);

        var organization = await response.Content.ReadFromJsonAsync<JsonElement>();

        return organization.GetProperty("id").GetString()!;
    }

    // Endpoints wrap what they return in an ApiResponse.
    public static async Task<T?> ReadDataAsync<T>(this HttpContent content)
    {
        var response = await content.ReadFromJsonAsync<ApiResponse<T>>(ApiJsonOptions);

        return response is null ? default : response.Data;
    }

    /// <summary>
    /// A 400 or 409 that names the fields at fault: ProblemDetails whose <c>errors</c> are keyed by JSON path, as the
    /// client sent them ("email", "newUser.phoneNumber", "addresses[0].city"), each with its messages.
    /// </summary>
    public static async Task<HttpValidationProblemDetails> ReadValidationProblemAsync(this HttpResponseMessage response)
    {
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");

        return (await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>(ApiJsonOptions))!;
    }

    public static async Task<string> LoginAsync(this HttpClient client, string email, string password)
    {
        var authResponse = await client.LoginWithDetailsAsync(email, password);
        return authResponse.AccessToken;
    }
    
    public static async Task<LoginResponseDto> LoginWithDetailsAsync(this HttpClient client, string email, string password)
    {
        var loginDto = new LoginWithEmailPasswordRequestDto
        {
            Email = email,
            Password = password
        };
        
        var response = await client
            .PostAsJsonAsync(
                requestUri: Routes.Users.LoginWithEmail,
                value: loginDto
            );

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var jsonString = await response.Content.ReadAsStringAsync();
        var jsonDoc = JsonDocument.Parse(jsonString);
        
        if (jsonDoc.RootElement.TryGetProperty("data", out var dataElement) ||
            jsonDoc.RootElement.TryGetProperty("Data", out dataElement))
        {
            var authResponse = dataElement.Deserialize<LoginResponseDto>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (authResponse is not null)
                return authResponse;
        }
        
        throw new InvalidOperationException($"Could not extract auth response from response: {jsonString}");
    }
    
    public static async Task<string> CreatePermission(this HttpClient client)
    {
        // Generate a unique name to avoid conflicts
        var uniqueName = $"TestPermission_{Guid.NewGuid():N}";
        
        var permissionCreateRequest = new PermissionCreateRequestDto
        {
            Name = uniqueName,
            Description = "Test permission for testing purposes",
            RoleId = null,
            PermissionTypes = new[] { "RoleBased", "FeatureLock" }
        };
        
        var response = await client.PostAsJsonAsync(
            Routes.Users.CreatePermission,
            permissionCreateRequest
        );

        response.StatusCode.Should().BeOneOf(HttpStatusCode.Created, HttpStatusCode.OK, HttpStatusCode.Forbidden);
        
        var jsonString = await response.Content.ReadAsStringAsync();
        var jsonDoc = JsonDocument.Parse(jsonString);
        
        if (jsonDoc.RootElement.TryGetProperty("data", out var dataElement) ||
            jsonDoc.RootElement.TryGetProperty("Data", out dataElement))
        {
            if (dataElement.TryGetProperty("id", out var idElement) ||
                dataElement.TryGetProperty("Id", out idElement))
            {
                var id = idElement.GetString();
                if (!string.IsNullOrEmpty(id))
                    return id;
            }
        }
        
        throw new InvalidOperationException($"Could not extract permission ID from response: {jsonString}");
    }
}
