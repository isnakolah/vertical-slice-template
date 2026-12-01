using VerticalSlice.Api.Generator;

namespace VerticalSlice.Api.Tests.Integration.Generator;

/// <summary>ELG016: DTO is written in capitals wherever it's a word of a name.</summary>
public class NamingRulesTests
{
    [Theory]
    [InlineData("UserGetDto", "UserGetDTO")]
    [InlineData("IReadDto", "IReadDTO")]
    [InlineData("ToUserGetDto", "ToUserGetDTO")]
    [InlineData("ProjectToOrganizationGetDto", "ProjectToOrganizationGetDTO")]
    [InlineData("userDto", "userDTO")]
    [InlineData("DtoMappings", "DTOMappings")]
    [InlineData("ReadDtos", "ReadDTOs")]
    [InlineData("Dto", "DTO")]
    [InlineData("UserDto_Old", "UserDTO_Old")]
    [InlineData("FromDtoToDto", "FromDTOToDTO")]
    public void Dto_as_a_word_is_misspelled(string name, string corrected)
    {
        NamingRules.Misspells(name).Should().BeTrue();
        NamingRules.Corrected(name).Should().Be(corrected);
    }

    [Theory]
    [InlineData("UserGetDTO")]
    [InlineData("dto")]
    [InlineData("dtos")]
    [InlineData("ReadDTOs")]
    [InlineData("Dtor")]
    [InlineData("Dtostring")]
    public void Other_names_are_fine(string name) => NamingRules.Misspells(name).Should().BeFalse();
}
