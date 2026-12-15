namespace VerticalSlice.Kernel;

/// <summary>
/// Rules made of several requirements the user fixes at once, so each one that fails is reported, as a
/// checklist: "Password must contain a number.", "Password must contain a special character.".
/// </summary>
public static class Policies
{
    /// <summary>The minimum length of a password. The message in <c>Password</c> repeats it.</summary>
    public const int PasswordMinLength = 8;

    /// <summary>The maximum length of a password. The message in <c>Password</c> repeats it.</summary>
    public const int PasswordMaxLength = 100;

    extension(Field<string?> field)
    {
        /// <summary>Required, 8 to 100 characters, with an upper and lower case letter, a number and a special character.</summary>
        public Field<string?> Password()
        {
            ReadOnlySpan<char> value = field.Value.AsSpan();

            // One pass over the text, however many requirements there are.
            bool upper = false, lower = false, digit = false, special = false;

            foreach (char c in value)
            {
                if (char.IsUpper(c)) upper = true;
                else if (char.IsLower(c)) lower = true;
                else if (char.IsDigit(c)) digit = true;
                else if (!char.IsLetterOrDigit(c)) special = true;
            }

            return field.NotEmpty().CheckAll(
                // A literal, not an interpolation of the constants: that would build the string on every call.
                (value.Length is >= PasswordMinLength and <= PasswordMaxLength, "must be 8 to 100 characters"),
                (upper, "must contain an upper case letter"),
                (lower, "must contain a lower case letter"),
                (digit, "must contain a number"),
                (special, "must contain a special character"));
        }
    }
}
