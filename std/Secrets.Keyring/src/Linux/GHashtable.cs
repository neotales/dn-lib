using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace Neotales.Secrets.Linux
{

    /// <summary>
    /// A wrapper around the GLib GHashTable.
    /// </summary>
    /// <remarks>
    /// <example>
    /// <code lang="csharp">
    /// using var ht = new GHashtable();
    /// </code>
    /// </example>
    /// </remarks>
    [SuppressMessage("StyleCop.CSharp.NamingRules", "SA1300:Element should begin with upper-case letter")]
    internal sealed class GHashtable
    {
        private readonly IntPtr handle;

        private bool disposed;

        /// <summary>
        /// Initializes a new instance of the <see cref="GHashtable"/> class.
        /// </summary>
        /// <remarks>
        /// <example>
        /// <code lang="csharp">
        /// var ht = new GHashtable();
        /// </code>
        /// </example>
        /// </remarks>
        public GHashtable()
        {
            this.handle = g_hash_table_new(IntPtr.Zero, IntPtr.Zero);
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="GHashtable"/> class with an existing handle.
        /// </summary>
        /// <param name="handle">The handle to the native GHashTable.</param>
        /// <remarks>
        /// <example>
        /// <code lang="csharp">
        /// var ht = new GHashtable(ptr);
        /// </code>
        /// </example>
        /// </remarks>
        public GHashtable(IntPtr handle)
        {
            this.handle = handle;
        }

        /// <summary>
        /// Gets the handle to the native GHashTable.
        /// </summary>
        /// <remarks>
        /// <example>
        /// <code lang="csharp">
        /// var handle = ht.Handle;
        /// </code>
        /// </example>
        /// </remarks>
        public IntPtr Handle => this.handle;

        /// <summary>
        /// Gets the number of elements in the hashtable.
        /// </summary>
        /// <remarks>
        /// <example>
        /// <code lang="csharp">
        /// var count = ht.Count;
        /// </code>
        /// </example>
        /// </remarks>
        public int Count
        {
            get
            {
                if (this.handle == IntPtr.Zero)
                    return 0;

                return g_hash_table_size(this.handle);
            }
        }

        /// <summary>
        /// Implicitly converts a pointer to a <see cref="GHashtable"/>.
        /// </summary>
        /// <param name="handle">The native handle.</param>
        /// <returns>A new <see cref="GHashtable"/> instance.</returns>
        /// <remarks>
        /// <example>
        /// <code lang="csharp">
        /// GHashtable ht = ptr;
        /// </code>
        /// </example>
        /// </remarks>
        public static implicit operator GHashtable(IntPtr handle)
        {
            return new GHashtable(handle);
        }

        /// <summary>
        /// Implicitly converts a <see cref="GHashtable"/> to a pointer.
        /// </summary>
        /// <param name="hashtable">The hashtable instance.</param>
        /// <returns>The native handle.</returns>
        /// <remarks>
        /// <example>
        /// <code lang="csharp">
        /// IntPtr ptr = ht;
        /// </code>
        /// </example>
        /// </remarks>
        public static implicit operator IntPtr(GHashtable hashtable)
        {
            return hashtable.handle;
        }

        /// <summary>
        /// Gets a value from the hashtable as a string.
        /// </summary>
        /// <param name="key">The key to look up.</param>
        /// <returns>The string value, or null if not found.</returns>
        /// <remarks>
        /// <example>
        /// <code lang="csharp">
        /// var value = ht.GetAsString(keyPtr);
        /// </code>
        /// </example>
        /// </remarks>
        public string? GetAsString(IntPtr key)
        {
            if (this.handle == IntPtr.Zero)
                return null;

            IntPtr resultPtr = g_hash_table_lookup(this.handle, key);
            return Marshal.PtrToStringAnsi(resultPtr);
        }

        /// <summary>
        /// Gets a value from the hashtable as a pointer.
        /// </summary>
        /// <param name="key">The key to look up.</param>
        /// <returns>The pointer value.</returns>
        /// <remarks>
        /// <example>
        /// <code lang="csharp">
        /// var valuePtr = ht.Get(keyPtr);
        /// </code>
        /// </example>
        /// </remarks>
        public IntPtr Get(IntPtr key)
        {
            if (this.handle == IntPtr.Zero)
                return IntPtr.Zero;

            return g_hash_table_lookup(this.handle, key);
        }

        /// <summary>
        /// Sets a value in the hashtable.
        /// </summary>
        /// <param name="key">The key to set.</param>
        /// <param name="value">The string value to set.</param>
        /// <remarks>
        /// <example>
        /// <code lang="csharp">
        /// ht.Set(keyPtr, "MyValue");
        /// </code>
        /// </example>
        /// </remarks>
        public void Set(IntPtr key, string value)
        {
            if (this.handle == IntPtr.Zero)
                return;

            IntPtr valuePtr = Marshal.StringToHGlobalAnsi(value);

            g_hash_table_replace(this.handle, key, valuePtr);
        }

        /// <summary>
        /// Frees the native hashtable.
        /// </summary>
        /// <remarks>
        /// <example>
        /// <code lang="csharp">
        /// ht.Free();
        /// </code>
        /// </example>
        /// </remarks>
        public void Free()
        {
            if (this.disposed)
                return;

            if (this.handle != IntPtr.Zero)
                g_hash_table_destroy(this.handle);

            this.disposed = true;
        }

        /// <summary>
        /// Counts the entries in a hash table.
        /// </summary>
        /// <param name="hashTable">The table to count.</param>
        /// <returns>The number of entries.</returns>
        [DllImport(Libraries.Glib, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int g_hash_table_size(IntPtr hashTable);

        /// <summary>
        /// Inserts a key and value, replacing whatever the key held.
        /// </summary>
        /// <param name="hashTable">The table to change.</param>
        /// <param name="key">The key, which the table takes ownership of.</param>
        /// <param name="value">The value, which the table takes ownership of.</param>
        [DllImport(Libraries.Glib, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void g_hash_table_replace(IntPtr hashTable, IntPtr key, IntPtr value);

        /// <summary>
        /// Creates an empty hash table with a hash function and an equality
        /// function. Both are GLib's, because the keys here are GLib's own
        /// interned strings.
        /// </summary>
        /// <param name="hashFunc">The hash function.</param>
        /// <param name="equalFunc">The equality function.</param>
        /// <returns>A new table, or <see cref="IntPtr.Zero"/> on failure.</returns>
        [DllImport(Libraries.Glib, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr g_hash_table_new(IntPtr hashFunc, IntPtr equalFunc);

        /// <summary>
        /// Frees a hash table. The keys and values are freed with it, because
        /// the table took ownership of them.
        /// </summary>
        /// <param name="hashTable">The table to free.</param>
        [DllImport(Libraries.Glib, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void g_hash_table_destroy(IntPtr hashTable);

        /// <summary>
        /// Looks a key up.
        /// </summary>
        /// <param name="hashTable">The table to search.</param>
        /// <param name="key">The key to look for.</param>
        /// <returns>The value, or <see cref="IntPtr.Zero"/> when the key is absent.</returns>
        [DllImport(Libraries.Glib, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr g_hash_table_lookup(IntPtr hashTable, IntPtr key);
    }
}
