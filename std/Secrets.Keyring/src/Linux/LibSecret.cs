using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace Neotales.Secrets.Linux
{

    /// <summary>
    /// Provides a low-level API for interacting with the Linux secret service using libsecret.
    /// </summary>
    /// <remarks>
    /// <example>
    /// <code lang="csharp">
    /// LibSecret.SetSecret("MyService", "MyAccount", "MySecret");
    /// </code>
    /// </example>
    /// </remarks>
    [SuppressMessage("StyleCop.CSharp.NamingRules", "SA1300:Element should begin with upper-case letter")]
    [SuppressMessage("StyleCop.CSharp.OrderingRules", "SA1201:Elements should appear in the correct order")]
    [SuppressMessage("Minor Code Smell", "S2344:Enumeration type names should not have \"Flags\" or \"Enum\" suffixes")]
    [SuppressMessage("StyleCop.CSharp.NamingRules", "SA1307:Accessible fields should begin with upper-case letter")]
    public static class LibSecret
    {

        private const string LibSecretName = "libsecret-1.so.0";

        private const string SecretCollectionDefault = "default";

        private const string BinarySecretPrefix = "neotales:binary:v1:";

        private static IntPtr schemaPtr = IntPtr.Zero;

        /// <summary>
        /// Deletes a secret from the Linux secret service.
        /// </summary>
        /// <param name="service">The name of the service.</param>
        /// <param name="account">The account name.</param>
        /// <returns>True if the secret was deleted, otherwise false.</returns>
        /// <remarks>
        /// <example>
        /// <code lang="csharp">
        /// LibSecret.DeleteSecret("MyService", "MyAccount");
        /// </code>
        /// </example>
        /// </remarks>
        [SupportedOSPlatform("linux")]
        public static bool DeleteSecret(string service, string account)
        {
            var schema = GetSchemaPtr();
            var result = secret_password_clear_sync(schema, IntPtr.Zero, out IntPtr error, "service", service, "account", account, IntPtr.Zero);

            OsSecretException.ThrowIfError(error);

            return result;
        }

        /// <summary>
        /// Sets a secret in the Linux secret service.
        /// </summary>
        /// <param name="service">The name of the service.</param>
        /// <param name="account">The account name.</param>
        /// <param name="secret">The secret value string.</param>
        /// <returns>True if the secret was set, otherwise false.</returns>
        /// <remarks>
        /// <example>
        /// <code lang="csharp">
        /// LibSecret.SetSecret("MyService", "MyAccount", "MySecret");
        /// </code>
        /// </example>
        /// </remarks>
        [SupportedOSPlatform("linux")]
        public static bool SetSecret(string service, string account, string secret)
        {
            var schema = GetSchemaPtr();
            var result = secret_password_store_sync(
                schema,
                SecretCollectionDefault,
                $"{service}/{account}",
                secret,
                IntPtr.Zero,
                out IntPtr error,
                "service",
                service,
                "account",
                account,
                IntPtr.Zero);

            OsSecretException.ThrowIfError(error);

            return result;
        }

        /// <summary>
        /// Sets a secret in the Linux secret service as a byte array.
        /// </summary>
        /// <param name="service">The name of the service.</param>
        /// <param name="account">The account name.</param>
        /// <param name="secret">The secret value as a byte array.</param>
        /// <returns>True if the secret was set, otherwise false.</returns>
        /// <remarks>
        /// <example>
        /// <code lang="csharp">
        /// LibSecret.SetSecret("MyService", "MyAccount", new byte[] { 1, 2, 3 });
        /// </code>
        /// </example>
        /// </remarks>
        [SupportedOSPlatform("linux")]
        public static bool SetSecret(string service, string account, byte[] secret)
        {
            var encodedSecret = BinarySecretPrefix + Convert.ToBase64String(secret);
            return SetSecret(service, account, encodedSecret);
        }

        /// <summary>
        /// Gets a secret from the Linux secret service as a string.
        /// </summary>
        /// <param name="service">The name of the service.</param>
        /// <param name="account">The account name.</param>
        /// <returns>The secret value as a string, or null if not found.</returns>
        /// <remarks>
        /// <example>
        /// <code lang="csharp">
        /// var secret = LibSecret.GetSecret("MyService", "MyAccount");
        /// </code>
        /// </example>
        /// </remarks>
        [SupportedOSPlatform("linux")]
        public static string? GetSecret(string service, string account)
        {
            var schema = GetSchemaPtr();
            var result = secret_password_lookup_sync(schema, IntPtr.Zero, out IntPtr error, "service", service, "account", account, IntPtr.Zero);

            OsSecretException.ThrowIfError(error);

            var secret = Marshal.PtrToStringAnsi(result);
            return secret;
        }

        /// <summary>
        /// Gets a secret from the Linux secret service as a byte array.
        /// </summary>
        /// <param name="service">The name of the service.</param>
        /// <param name="account">The account name.</param>
        /// <returns>The secret value as a byte array.</returns>
        /// <remarks>
        /// <example>
        /// <code lang="csharp">
        /// var secretBytes = LibSecret.GetSecretAsBytes("MyService", "MyAccount");
        /// </code>
        /// </example>
        /// </remarks>
        [SupportedOSPlatform("linux")]
        public static byte[] GetSecretAsBytes(string service, string account)
        {
            var secret = GetSecret(service, account);
            if (secret is null)
                return [];

            if (secret.StartsWith(BinarySecretPrefix, StringComparison.Ordinal))
                return Convert.FromBase64String(secret[BinarySecretPrefix.Length..]);

            return Encoding.UTF8.GetBytes(secret);
        }

        /// <summary>
        /// Lists all secrets for a given service from the Linux secret service.
        /// </summary>
        /// <param name="service">The name of the service.</param>
        /// <returns>A list of <see cref="LibSecretRecord"/> instances.</returns>
        /// <remarks>
        /// <example>
        /// <code lang="csharp">
        /// var secrets = LibSecret.ListSecrets("MyService");
        /// </code>
        /// </example>
        /// </remarks>
        [SupportedOSPlatform("linux")]
        public static List<LibSecretRecord> ListSecrets(string service)
        {
            var ht = new GHashtable();
            var svcPtr = Marshal.StringToHGlobalAnsi("service");
            ht.Set(svcPtr, service);

            var schema = GetSchemaPtr();
            var flags = (byte)(SecretSearchFlags.All | SecretSearchFlags.Unlock | SecretSearchFlags.LoadSecrets);
            var listPtr = secret_service_search_sync(IntPtr.Zero, schema, ht.Handle, flags, IntPtr.Zero, out IntPtr error);

            OsSecretException.ThrowIfError(error);
            ht.Free();

            var list = new GList(listPtr);
            var records = new List<LibSecretRecord>();
            var attributesNamePtr = Marshal.StringToHGlobalAnsi("account");
            for (var i = 0; i < list.Count; i++)
            {
                var itemPtr = list[i];
                var secretPtr = secret_item_get_secret(itemPtr);
                var secretValuePtr = secret_value_get_text(secretPtr);
                var attributesPtr = secret_item_get_attributes(itemPtr);
                var attributes = new GHashtable(attributesPtr);
                var accountPtr = attributes.Get(attributesNamePtr);
                var account = Marshal.PtrToStringAnsi(accountPtr);
                var secret = Marshal.PtrToStringAnsi(secretValuePtr);
                records.Add(new LibSecretRecord(account, secret));
            }

            return records;
        }

#pragma warning disable CS0649

        /// <summary>
        /// Searches the secret service for the items matching a schema and an
        /// attribute set. The returned list is a GList the caller frees.
        /// </summary>
        /// <param name="service">The service to search, or <see cref="IntPtr.Zero"/> for the default.</param>
        /// <param name="schema">The schema the attributes are named by.</param>
        /// <param name="attributes">A GHashTable of attribute name and value pairs.</param>
        /// <param name="flags">A <see cref="SecretSearchFlags"/> value.</param>
        /// <param name="cancellable">A GCancellable, or <see cref="IntPtr.Zero"/>.</param>
        /// <param name="error">Receives a GError, which the caller frees.</param>
        /// <returns>A GList of SecretItem, or <see cref="IntPtr.Zero"/> on failure.</returns>
        [DllImport(LibSecretName, CharSet = CharSet.Ansi, BestFitMapping = false, ThrowOnUnmappableChar = true, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr secret_service_search_sync(
            IntPtr service,
            IntPtr schema,
            IntPtr attributes,
            uint flags,
            IntPtr cancellable,
            out IntPtr error);

        /// <summary>
        /// Reads the attributes of an item.
        /// </summary>
        /// <param name="item">The item to read.</param>
        /// <returns>A GHashTable the caller must free with g_hash_table_unref.</returns>
        [DllImport(LibSecretName, CharSet = CharSet.Ansi, BestFitMapping = false, ThrowOnUnmappableChar = true, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr secret_item_get_attributes(IntPtr item);

        /// <summary>
        /// Reads the text of a secret value. The returned string is owned by the
        /// value and is not freed by the caller.
        /// </summary>
        /// <param name="value">The value to read.</param>
        /// <returns>The secret text.</returns>
        [DllImport(LibSecretName, CharSet = CharSet.Ansi, BestFitMapping = false, ThrowOnUnmappableChar = true, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr secret_value_get_text(IntPtr value);

        /// <summary>
        /// Reads the secret value of an item, which may be locked or may need the
        /// service to be unlocked to be read.
        /// </summary>
        /// <param name="item">The item to read.</param>
        /// <returns>A SecretValue, or <see cref="IntPtr.Zero"/> on failure.</returns>
        [DllImport(LibSecretName, CharSet = CharSet.Ansi, BestFitMapping = false, ThrowOnUnmappableChar = true, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr secret_item_get_secret(IntPtr item);

        // LPUTF8Str is libsecret's encoding; CA2101 does not recognize this marshaling.
#pragma warning disable CA2101
        /// <summary>
        /// Deletes the item matching a schema and an attribute set.
        /// </summary>
        /// <param name="schema">The schema the attributes are named by.</param>
        /// <param name="cancellable">A GCancellable, or <see cref="IntPtr.Zero"/>.</param>
        /// <param name="error">Receives a GError, which the caller frees.</param>
        /// <param name="attribute1">The first attribute name.</param>
        /// <param name="value1">The first attribute value.</param>
        /// <param name="attribute2">The second attribute name.</param>
        /// <param name="value2">The second attribute value.</param>
        /// <param name="end">The null terminator that ends the attribute list.</param>
        /// <returns><see langword="true"/> on success.</returns>
        [DllImport(LibSecretName, CallingConvention = CallingConvention.Cdecl)]
        internal static extern bool secret_password_clear_sync(
            IntPtr schema,
            IntPtr cancellable,
            out IntPtr error,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string attribute1,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string value1,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string attribute2,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string value2,
            IntPtr end);

        /// <summary>
        /// Reads the secret matching a schema and an attribute set.
        /// </summary>
        /// <param name="schema">The schema the attributes are named by.</param>
        /// <param name="cancellable">A GCancellable, or <see cref="IntPtr.Zero"/>.</param>
        /// <param name="error">Receives a GError, which the caller frees.</param>
        /// <param name="attribute1">The first attribute name.</param>
        /// <param name="value1">The first attribute value.</param>
        /// <param name="attribute2">The second attribute name.</param>
        /// <param name="value2">The second attribute value.</param>
        /// <param name="end">The null terminator that ends the attribute list.</param>
        /// <returns>A newly allocated string the caller frees with g_free, or <see cref="IntPtr.Zero"/>.</returns>
        [DllImport(LibSecretName, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr secret_password_lookup_sync(
            IntPtr schema,
            IntPtr cancellable,
            out IntPtr error,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string attribute1,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string value1,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string attribute2,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string value2,
            IntPtr end);

        /// <summary>
        /// Creates a schema. The variadic attribute list is written out with
        /// exactly the two attributes this package stores under, so the
        /// terminator is passed as the fixed last argument rather than as part
        /// of the variadic list.
        /// </summary>
        /// <param name="name">The dotted schema name, which the service uses to decide whether it owns the item.</param>
        /// <param name="flags">A <see cref="SecretSchemaFlags"/> value.</param>
        /// <param name="attribute1">The first attribute name.</param>
        /// <param name="type1">The first attribute's <see cref="SecretSchemaAttributeType"/>.</param>
        /// <param name="attribute2">The second attribute name.</param>
        /// <param name="type2">The second attribute's <see cref="SecretSchemaAttributeType"/>.</param>
        /// <param name="end">The null terminator that ends the attribute list.</param>
        /// <returns>A new SecretSchema.</returns>
        [DllImport(LibSecretName, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr secret_schema_new([MarshalAs(UnmanagedType.LPUTF8Str)] string name, int flags, [MarshalAs(UnmanagedType.LPUTF8Str)] string attribute1, int type1, [MarshalAs(UnmanagedType.LPUTF8Str)] string attribute2, int type2, IntPtr end);

        /// <summary>
        /// Stores a secret under a collection, a name and an attribute set.
        /// </summary>
        /// <param name="schema">The schema the attributes are named by.</param>
        /// <param name="collection">The collection label, or <see langword="null"/> for the default collection.</param>
        /// <param name="name">A human readable label for the item.</param>
        /// <param name="secret">The secret text.</param>
        /// <param name="cancellable">A GCancellable, or <see cref="IntPtr.Zero"/>.</param>
        /// <param name="error">Receives a GError, which the caller frees.</param>
        /// <param name="attribute1">The first attribute name.</param>
        /// <param name="value1">The first attribute value.</param>
        /// <param name="attribute2">The second attribute name.</param>
        /// <param name="value2">The second attribute value.</param>
        /// <param name="end">The null terminator that ends the attribute list.</param>
        /// <returns><see langword="true"/> on success.</returns>
        [DllImport(LibSecretName, CallingConvention = CallingConvention.Cdecl)]
        internal static extern bool secret_password_store_sync(
            IntPtr schema,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string collection,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string name,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string secret,
            IntPtr cancellable,
            out IntPtr error,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string attribute1,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string value1,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string attribute2,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string value2,
            IntPtr end);
#pragma warning restore CA2101

        /// <summary>
        /// Returns the process wide schema, building it on first use. A schema is
        /// a process wide constant in libsecret, and building one per call would
        /// leak it.
        /// </summary>
        /// <returns>The schema the service and account attributes are stored under.</returns>
        private static IntPtr GetSchemaPtr()
        {
            if (schemaPtr != IntPtr.Zero)
                return schemaPtr;

            schemaPtr = secret_schema_new("org.freedesktop.Secret.Generic", 0, "service", 0, "account", 0, IntPtr.Zero);
            return schemaPtr;
        }

        /// <summary>
        /// The flags a schema is created with.
        /// </summary>
        [Flags]
        internal enum SecretSchemaFlags
        {
            /// <summary>
            /// No flags: the service is matched on the schema name.
            /// </summary>
            None = 0,

            /// <summary>
            /// The service is not matched on the schema name, so the schema can
            /// be shared by services with different names.
            /// </summary>
            DoNotMatchName = 1 << 0,
        }

        /// <summary>
        /// The type of a schema attribute value.
        /// </summary>
        internal enum SecretSchemaAttributeType
        {
            /// <summary>
            /// A null terminated string.
            /// </summary>
            String = 0,

            /// <summary>
            /// A signed 32 bit integer.
            /// </summary>
            Integer = 1,

            /// <summary>
            /// A boolean.
            /// </summary>
            Boolean = 2,
        }

        /// <summary>
        /// The flags a service search is made with.
        /// </summary>
        [Flags]
        internal enum SecretSearchFlags : byte
        {
            /// <summary>
            /// No flags.
            /// </summary>
            None = 0,

            /// <summary>
            /// Every matching item, not only the first.
            /// </summary>
            All = 1 << 1,

            /// <summary>
            /// Unlock the items the search returns, so their values can be read.
            /// </summary>
            Unlock = 1 << 2,

            /// <summary>
            /// Load the value of every returned item, not only its attributes.
            /// </summary>
            LoadSecrets = 1 << 3,
        }

        /// <summary>
        /// One attribute of a schema, as libsecret lays it out: a fixed size name
        /// followed by the type enum.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        internal struct SecretSchemaAttribute
        {
            /// <summary>
            /// The attribute name, in a fifty byte fixed buffer.
            /// </summary>
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 50)]
            public string name;

            /// <summary>
            /// The type of the value stored under this attribute.
            /// </summary>
            public SecretSchemaAttributeType type;
        }

        /// <summary>
        /// A libsecret schema, as it is laid out in memory: a fixed size name,
        /// the flags, and exactly two attributes.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        internal struct SecretSchema
        {
            /// <summary>
            /// The dotted schema name, in a fifty byte fixed buffer.
            /// </summary>
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 50)]
            public string name;

            /// <summary>
            /// The flags the schema was created with.
            /// </summary>
            public SecretSchemaFlags flags;

            /// <summary>
            /// The two attributes the schema stores values under.
            /// </summary>
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 2)]
            public SecretSchemaAttribute[] attributes;
        }
    }
}
