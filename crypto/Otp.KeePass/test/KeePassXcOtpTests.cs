using System.Diagnostics;
using System.Security.Cryptography;

namespace Neotales.KeePass.Otp.Tests
{

    public class KeePassXcOtpTests
    {
        [Fact]
        public void Read_discovers_only_a_protected_modern_KeePassXc_field()
        {
            var entry = new KeePassEntry { Title = "Example" };
            entry.Set("TOTP Seed", "JBSWY3DPEHPK3PXP");
            entry.Set("TOTP Settings", "30;6");
            entry.Set(
                KeePassXcOtp.FieldName,
                ProtectedValue.FromText(
                    "otpauth://totp/Example%3Aalice?secret=JBSWY3DPEHPK3PXP&period=30&digits=6&issuer=Example",
                    isProtected: true));

            using var otp = KeePassXcOtp.Read(entry);

            Assert.NotNull(otp);
            var actual = otp!;
            Assert.Equal("alice", actual.AccountName);
            Assert.Equal("Example", actual.Issuer);
            Assert.IsType<TotpParameters>(actual.Parameters);
        }

        [Fact]
        public void Read_rejects_plaintext_and_non_totp_otp_fields()
        {
            var plaintext = new KeePassEntry();
            plaintext.Set(KeePassXcOtp.FieldName, "otpauth://totp/alice?secret=JBSWY3DPEHPK3PXP");
            var hotp = new KeePassEntry();
            hotp.Set(
                KeePassXcOtp.FieldName,
                ProtectedValue.FromText("otpauth://hotp/alice?secret=JBSWY3DPEHPK3PXP&counter=0", isProtected: true));

            Assert.Throws<FormatException>(() => KeePassXcOtp.Read(plaintext));
            Assert.Throws<FormatException>(() => KeePassXcOtp.Read(hotp));
        }

        [Fact]
        public void Write_protects_the_seed_and_preserves_unrelated_fields()
        {
            var entry = new KeePassEntry();
            entry.Set("Before", "before");
            entry.Set("TOTP Seed", "legacy seed");
            entry.Set("After", "after");
            using var otp = OtpUri.Parse(
                "otpauth://totp/Example%3Aalice?secret=JBSWY3DPEHPK3PXP&period=30&digits=6&issuer=Example");

            KeePassXcOtp.Write(entry, otp);

            var field = Assert.Single(entry.Fields, field => field.Key == KeePassXcOtp.FieldName);
            Assert.True(field.Value.IsProtected);
            Assert.StartsWith("otpauth://", field.Value.RevealText(), StringComparison.Ordinal);
            Assert.Equal(["Before", "TOTP Seed", "After", "otp"], entry.Fields.Select(field => field.Key));
            Assert.Equal("legacy seed", entry.Get("TOTP Seed"));
        }

        [Fact]
        public void Write_rejects_hotp()
        {
            var entry = new KeePassEntry();
            using var otp = OtpUri.Parse("otpauth://hotp/alice?secret=JBSWY3DPEHPK3PXP&counter=0");

            Assert.Throws<ArgumentException>(() => KeePassXcOtp.Write(entry, otp));
            Assert.False(KeePassXcOtp.IsPresent(entry));
        }

        [Fact]
        [Trait(KeePassXcOtpTestTraits.Kind, KeePassXcOtpTestTraits.Interop)]
        public async Task KeePassXc_cli_generates_a_code_from_the_adapter_field()
        {
            Assert.SkipWhen(!KeePassXcCliIsAvailable(), "keepassxc-cli is not available on PATH.");

            var directory = Path.Combine(Path.GetTempPath(), "neotales-keepass-" + Guid.NewGuid());
            var databasePath = Path.Combine(directory, "otp.kdbx");
            var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            Directory.CreateDirectory(directory);

            try
            {
                var database = new KeePassDatabase();
                var entry = database.AddEntry("Example");
                using var otp = OtpUri.Parse(
                    "otpauth://totp/Example%3Aalice?secret=JBSWY3DPEHPK3PXP&period=30&digits=6&issuer=Example");
                KeePassXcOtp.Write(entry, otp);

                await using (var destination = File.Create(databasePath))
                {
                    await KdbxFile.SaveAsync(
                        database,
                        destination,
                        password.AsMemory(),
                        transformRounds: 10,
                        TestContext.Current.CancellationToken);
                }

                var output = await RunKeePassXcAsync(databasePath, password, TestContext.Current.CancellationToken);

                Assert.Matches("^[0-9]{6}\\r?\\n$", output);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        private static bool KeePassXcCliIsAvailable()
        {
            try
            {
                using var process = Process.Start(new ProcessStartInfo("keepassxc-cli", "--version")
                {
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                });
                return process is not null && process.WaitForExit(5_000) && process.ExitCode == 0;
            }
            catch
            {
                return false;
            }
        }

        private static async Task<string> RunKeePassXcAsync(string databasePath, string password, CancellationToken cancellationToken)
        {
            var startInfo = new ProcessStartInfo("keepassxc-cli")
            {
                RedirectStandardInput = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
            };
            startInfo.ArgumentList.Add("show");
            startInfo.ArgumentList.Add("--quiet");
            startInfo.ArgumentList.Add("--totp");
            startInfo.ArgumentList.Add(databasePath);
            startInfo.ArgumentList.Add("Example");

            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Failed to start keepassxc-cli.");
            var standardError = process.StandardError.ReadToEndAsync(cancellationToken);
            var standardOutput = process.StandardOutput.ReadToEndAsync(cancellationToken);
            await process.StandardInput.WriteLineAsync(password);
            process.StandardInput.Close();
            await process.WaitForExitAsync(cancellationToken);
            await standardError;
            Assert.Equal(0, process.ExitCode);
            return await standardOutput;
        }
    }
}
