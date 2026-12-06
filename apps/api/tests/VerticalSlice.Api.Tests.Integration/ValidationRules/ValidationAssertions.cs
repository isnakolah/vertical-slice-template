namespace VerticalSlice.Api.Tests.Integration.ValidationRules;

/// <summary>
/// Assertions on <see cref="ValidationErrors"/>, for testing a DTO's rules without HTTP:
/// <code>Validation.Check(dto).ShouldHaveError("title", "Title must not be empty.");</code>
/// Keys are what clients see: JSON paths such as <c>todo.title</c> or <c>tags[1]</c>.
/// </summary>
public static class ValidationAssertions
{
    extension(ValidationErrors errors)
    {
        public void ShouldBeValid() =>
            errors.ByField.Should().BeEmpty("the value should break no rules, but broke: {0}", errors);

        /// <param name="messages">Every message expected for the key, in order. Leave out to only check the key has errors.</param>
        public void ShouldHaveError(string key, params string[] messages)
        {
            errors.ByField.Should().ContainKey(key, "errors were: {0}", errors);

            if (messages.Length > 0)
                errors.ByField[key].Should().Equal(messages);
        }

        public void ShouldHaveNoErrorFor(string key) =>
            errors.ByField.Should().NotContainKey(key, "errors were: {0}", errors);
    }
}
