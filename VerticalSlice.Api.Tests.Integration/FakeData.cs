using Bogus;
using Bogus.DataSets;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;

namespace VerticalSlice.Api.Tests.Integration;

public static class FakeData
{
    public static object[] FakeOrganizationAddresses() =>
    [
        new { IsPrimary = true, Type = "Office", Street = "1 Main Street", City = "Springfield", State = "State", PostalCode = "00000", Country = "Country" }
    ];

    public static string UniquePhoneNumber => $"+2547{Random.Shared.Next(10_000_000, 99_999_999)}";

    /// <summary>A well-formed ID that no row has. A GUID wouldn't do: the route rejects it with a 400 before any lookup.</summary>
    public static string UnknownId => new Id(Random.Shared.Next(int.MaxValue / 2, int.MaxValue)).ToString();

    public static Faker<UserCreateRequestDTO> FakeUserCreateRequestDTO { get; } = 
        new Faker<UserCreateRequestDTO>()
            .CustomInstantiator(faker => new UserCreateRequestDTO
            {
                FirstName = faker.Name.FirstName(),
                LastName = faker.Name.LastName(),
                Email = faker.Internet.Email(),
                Password = Password(faker.Internet, 8, 16),
                PhoneNumber = $"+{faker.Random.Number(1, 9)}{faker.Random.Number(100000000, 999999999)}"
            });
        
    public static Faker<LoginWithEmailPasswordRequestDTO> FakeLoginWithEmailPasswordRequestDTO { get; } = new Faker<LoginWithEmailPasswordRequestDTO>()
        .CustomInstantiator(f => new LoginWithEmailPasswordRequestDTO
        {
            Email = f.Internet.Email(),
            Password = Password(f.Internet, 8, 16)
        });
    
    private static string Password(this Internet internet, int minLength, int maxLength) {
        var r = internet.Random;

        // Ensure we have all required character types for validation
        var lowercase = r.Char('a', 'z').ToString();
        var uppercase = r.Char('A', 'Z').ToString();
        var number    = r.Char('0', '9').ToString();
        var symbol    = r.ArrayElement(['!', '@', '#', '$', '%', '^', '&', '*', '(', ')', '-', '_', '+', '=']).ToString();
        
        // Generate additional characters to meet minimum length
        var remainingLength = Math.Max(0, minLength - 4);
        var additionalChars = "";
        
        for (var i = 0; i < remainingLength; i++)
        {
            var charType = r.Number(0, 3);
            additionalChars += charType switch
            {
                0 => r.Char('a', 'z'),
                1 => r.Char('A', 'Z'),
                2 => r.Char('0', '9'),
                _ => r.ArrayElement(['!', '@', '#', '$', '%', '^', '&', '*'])
            };
        }
        
        // Add random extra padding if maxLength > minLength
        var extraLength = r.Number(0, maxLength - minLength);
        for (var i = 0; i < extraLength; i++)
        {
            var charType = r.Number(0, 3);
            additionalChars += charType switch
            {
                0 => r.Char('a', 'z'),
                1 => r.Char('A', 'Z'), 
                2 => r.Char('0', '9'),
                _ => r.ArrayElement(['!', '@', '#', '$', '%', '^', '&', '*'])
            };
        }

        var allChars = (lowercase + uppercase + number + symbol + additionalChars).ToArray();
        var shuffledChars = r.Shuffle(allChars).ToArray();

        return new string(shuffledChars);
    }
}