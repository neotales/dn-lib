using System.Reflection;

using Microsoft.ClearScript;

namespace Neotales.ClearScript
{

    /// <summary>
    /// The names this package's host object members carry in script code.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every host object this assembly adds to the engine exposes its members to JavaScript in
    /// camelCase: the C# name with its first character lowercased and the rest unchanged. So
    /// <c>GetRandomValues</c> is <c>getRandomValues</c>, <c>NewLine</c> is <c>newLine</c>, and
    /// <c>EUid</c> is <c>eUid</c>. The .NET surface is not renamed, so C# keeps reading
    /// PascalCase while script code gets the camelCase name.
    /// </para>
    /// <para>
    /// The rule is applied once, through ClearScript's
    /// <see cref="Microsoft.ClearScript.CustomAttributeLoader"/>, rather than member by member
    /// or call site by call site. A member carries one script name and not two: the synthesized
    /// <see cref="ScriptMemberAttribute"/> replaces the .NET name, so the PascalCase spelling is
    /// not a second working name for the same member.
    /// </para>
    /// </remarks>
    internal static class ScriptMemberNames
    {
        /// <summary>Gets the loader that applies the rule to this assembly's types.</summary>
        internal static CustomAttributeLoader Loader { get; } = new CamelCaseLoader();

        /// <summary>Gets the script name for a .NET member name.</summary>
        /// <param name="name">The .NET member name.</param>
        /// <returns>The name script code uses, with every other character unchanged.</returns>
        internal static string Of(string name) =>
            name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name[1..];

        /// <summary>
        /// Supplies a camelCase <see cref="ScriptMemberAttribute"/> for every public member of
        /// this assembly, and leaves every other type and attribute untouched.
        /// </summary>
        private sealed class CamelCaseLoader : CustomAttributeLoader
        {
            /// <inheritdoc />
            public override T[] LoadCustomAttributes<T>(ICustomAttributeProvider resource, bool inherit)
            {
                var attributes = base.LoadCustomAttributes<T>(resource, inherit);
                if (typeof(T) != typeof(ScriptMemberAttribute)
                    || attributes.Length > 0
                    || resource is not MemberInfo member
                    || member.DeclaringType?.Assembly != typeof(ScriptMemberNames).Assembly)
                {
                    return attributes;
                }

                var renamed = new T[attributes.Length + 1];
                attributes.CopyTo(renamed, 0);
                renamed[^1] = (T)(Attribute)new ScriptMemberAttribute(Of(member.Name));
                return renamed;
            }
        }
    }
}
