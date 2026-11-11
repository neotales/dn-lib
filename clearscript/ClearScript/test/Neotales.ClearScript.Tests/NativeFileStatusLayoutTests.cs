using System.Reflection;
using System.Runtime.InteropServices;

namespace Neotales.ClearScript.Tests
{


    /// <summary>
    /// The <c>stat(2)</c> interop, asserted rather than trusted.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="NativeFileStatus"/> is the record .NET's own <c>libSystem.Native</c> writes
    /// through <c>SystemNative_Stat</c>, <c>SystemNative_LStat</c> and
    /// <c>SystemNative_FStat</c>. A wrong layout does not fail cleanly: a struct that is too
    /// small lets the native write land inside the managed buffer, and a struct that is too
    /// large corrupts the stack and kills the process later in an unrelated frame. The case
    /// that matters most is a field too small, which is silent — it returns zero inodes, so
    /// hard link identity quietly stops working and nothing throws.
    /// </para>
    /// <para>
    /// So every test here that actually calls the native shim first runs
    /// <see cref="RequireCorrectLayout"/>. A wrong layout then fails an assertion before
    /// anything is written into a buffer of the wrong size, rather than depending on which
    /// test the scheduler happens to run first.
    /// </para>
    /// </remarks>
    public sealed class NativeFileStatusLayoutTests
    {
        /// <summary>The size of the record the native shim writes, in bytes.</summary>
        private const int ExpectedSize = 120;

        /// <summary>
        /// Fails the calling test unless the record is the size the native shim writes and
        /// <c>Ino</c> is where the ABI puts it. Called before any interop call, because a
        /// wrong layout does not report itself as a wrong layout.
        /// </summary>
        /// <exception cref="Xunit.Sdk.XunitException">The layout is not the ABI layout.</exception>
        internal static void RequireCorrectLayout()
        {
            Assert.Equal(ExpectedSize, Marshal.SizeOf<NativeFileStatus>());
            Assert.Equal(104, Marshal.OffsetOf<NativeFileStatus>(nameof(NativeFileStatus.Ino)).ToInt32());
        }

        [Fact]
        public void The_record_is_the_size_the_native_shim_writes()
        {
            Assert.Equal(ExpectedSize, Marshal.SizeOf<NativeFileStatus>());
        }

        [Fact]
        public void The_record_is_laid_out_sequentially()
        {
            // Nothing in the struct reorders, packs or overlays a field, which is the only way
            // a sequential managed struct can agree with the sequential C struct the native
            // shim writes. The offsets below are what "sequential" has to mean in practice.
            var layout = typeof(NativeFileStatus).StructLayoutAttribute;

            Assert.NotNull(layout);
            Assert.Equal(LayoutKind.Sequential, layout!.Value);
            Assert.Equal(ExpectedSize, Marshal.SizeOf<NativeFileStatus>());
        }

        [Theory]
        // Offset, size, and the field the native ABI puts there. The gap at 96 is the one
        // that is easiest to omit, and omitting it shifts Ino from 104 to 96, which reads
        // every inode as zero.
        [InlineData("Flags", 0, 4)]
        [InlineData("Mode", 4, 4)]
        [InlineData("Uid", 8, 4)]
        [InlineData("Gid", 12, 4)]
        [InlineData("Size", 16, 8)]
        [InlineData("ATime", 24, 8)]
        [InlineData("ATimeNsec", 32, 8)]
        [InlineData("MTime", 40, 8)]
        [InlineData("MTimeNsec", 48, 8)]
        [InlineData("CTime", 56, 8)]
        [InlineData("CTimeNsec", 64, 8)]
        [InlineData("BirthTime", 72, 8)]
        [InlineData("BirthTimeNsec", 80, 8)]
        [InlineData("Dev", 88, 8)]
        [InlineData("Reserved", 96, 8)]
        [InlineData("Ino", 104, 8)]
        [InlineData("UserFlags", 112, 4)]
        [InlineData("Reserved2", 116, 4)]
        public void Each_field_sits_where_the_native_abi_puts_it(string name, int offset, int size)
        {
            var field = typeof(NativeFileStatus).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);

            Assert.NotNull(field);
            Assert.Equal(offset, Marshal.OffsetOf<NativeFileStatus>(name).ToInt32());
            Assert.Equal(size, Marshal.SizeOf(field!.FieldType));
        }

        [Fact]
        public void Every_field_of_the_record_is_covered_by_the_offset_table()
        {
            // A new field that nobody added to the table above would move everything after it,
            // so the table and the struct have to agree in both directions.
            var declared = typeof(NativeFileStatus)
                .GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
                .Select(f => f.Name)
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToArray();

            Assert.Equal(18, declared.Length);
            Assert.Equal(declared, expectedFields.OrderBy(n => n, StringComparer.Ordinal));
        }

        [Fact]
        public void A_real_inode_is_read_and_is_not_zero()
        {
            // The end to end consequence of the layout: a call that succeeds and reports a
            // non-zero inode. A wrong layout makes this return zero without failing, which is
            // the defect the rest of this class exists to prevent.
            if (!NativeFileStatusReader.IsSupported)
            {
                Assert.Skip("stat(2) is not called on this platform; the Unix fields stay -1 by design.");
            }

            RequireCorrectLayout();

            var path = Path.GetFullPath(typeof(NativeFileStatusLayoutTests).Assembly.Location);
            var code = NativeFileStatusReader.TryStat(path, out var status);

            Assert.Equal(0, code);
            Assert.True(File.Exists(path));
            Assert.NotEqual(0, status.Ino);
            Assert.Equal((long)status.Size, new FileInfo(path).Length);
        }

        [Fact]
        public void The_inode_of_two_hard_links_is_the_same()
        {
            // Inode identity is the whole reason the layout is asserted: it is what
            // distinguishes two names for one file.
            if (!NativeFileStatusReader.IsSupported)
            {
                Assert.Skip("stat(2) is not called on this platform, so there is no inode to compare.");
            }

            RequireCorrectLayout();

            var directory = Directory.CreateTempSubdirectory("neotales-inode-");
            try
            {
                var first = Path.Combine(directory.FullName, "first");
                var second = Path.Combine(directory.FullName, "second");
                File.WriteAllText(first, "shared content");
                Assert.Equal(0, NativeFileStatusReader.TryStat(first, out var a));
                Assert.Equal(0, PInvoke.Link(first, second));
                Assert.Equal(0, NativeFileStatusReader.TryStat(second, out var b));

                Assert.NotEqual(0, a.Ino);
                Assert.Equal(a.Ino, b.Ino);
            }
            finally
            {
                directory.Delete(recursive: true);
            }
        }

        [Fact]
        public void The_window_that_asks_for_lstat_sees_the_link_itself()
        {
            if (!NativeFileStatusReader.IsSupported)
            {
                Assert.Skip("stat(2) is not called on this platform, so there is no link mode to check.");
            }

            RequireCorrectLayout();

            var directory = Directory.CreateTempSubdirectory("neotales-lstat-");
            try
            {
                var target = Path.Combine(directory.FullName, "target");
                var link = Path.Combine(directory.FullName, "link");
                File.WriteAllText(target, "content");
                Directory.CreateSymbolicLink(link, target);

                Assert.Equal(0, NativeFileStatusReader.TryLStat(link, out var linkStatus));
                Assert.Equal(0, NativeFileStatusReader.TryStat(link, out var targetStatus));

                Assert.NotEqual(targetStatus.Ino, linkStatus.Ino);
            }
            finally
            {
                directory.Delete(recursive: true);
            }
        }

        [Fact]
        public void A_missing_path_fails_rather_than_returning_a_zeroed_record()
        {
            // The runtime's own shim normalises a failure to a single non-zero result rather
            // than handing the errno back, so the assertion is that the call fails and that
            // the record is left alone. What a caller sees is the FsResult, and the test
            // below covers that: the ENOENT a missing path produces comes from the managed
            // fallback, not from a native errno comparison.
            if (!NativeFileStatusReader.IsSupported)
            {
                Assert.Skip("stat(2) is not called on this platform.");
            }

            RequireCorrectLayout();

            var missing = Path.Combine(Path.GetTempPath(), $"neotales-absent-{Guid.NewGuid():N}");

            var code = NativeFileStatusReader.TryStat(missing, out var status);

            Assert.NotEqual(0, code);
            Assert.Equal(0, status.Ino);
            Assert.Equal(0, status.Size);
        }

        [Fact]
        public void A_missing_path_is_reported_to_the_caller_as_enoent()
        {
            if (!NativeFileStatusReader.IsSupported)
            {
                Assert.Skip("stat(2) is not called on this platform.");
            }

            RequireCorrectLayout();

            var directory = Directory.CreateTempSubdirectory("neotales-absent-");
            try
            {
                var fileSystem = new NeotalesFileSystem(directory.FullName);
                var missing = Path.Combine(directory.FullName, "absent.txt");

                var result = fileSystem.Stat(missing, followLinks: true);

                Assert.False(result.Ok);
                Assert.Equal("ENOENT", result.Code);
                Assert.Equal("stat", result.Syscall);
            }
            finally
            {
                directory.Delete(recursive: true);
            }
        }

        private static readonly string[] expectedFields =
        [
            "Flags", "Mode", "Uid", "Gid", "Size", "ATime", "ATimeNsec", "MTime", "MTimeNsec",
            "CTime", "CTimeNsec", "BirthTime", "BirthTimeNsec", "Dev", "Reserved", "Ino",
            "UserFlags", "Reserved2",
        ];
    }
}
