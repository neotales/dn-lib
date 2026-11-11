namespace Neotales.KeePass.Otp.Tests
{

    public class OtpGenerationTests
    {
        [Theory]
        [InlineData(0UL, "755224")]
        [InlineData(1UL, "287082")]
        [InlineData(2UL, "359152")]
        [InlineData(3UL, "969429")]
        [InlineData(4UL, "338314")]
        [InlineData(5UL, "254676")]
        [InlineData(6UL, "287922")]
        [InlineData(7UL, "162583")]
        [InlineData(8UL, "399871")]
        [InlineData(9UL, "520489")]
        public void Hotp_matches_rfc_4226_vectors(ulong counter, string expected)
        {
            using var secret = new OtpSecret("12345678901234567890"u8);

            var actual = Hotp.Generate(secret, counter);

            Assert.Equal(expected, actual);
        }

        [Theory]
        [InlineData(OtpAlgorithm.Sha1, "12345678901234567890", "94287082")]
        [InlineData(OtpAlgorithm.Sha256, "12345678901234567890123456789012", "46119246")]
        [InlineData(OtpAlgorithm.Sha512, "1234567890123456789012345678901234567890123456789012345678901234", "90693936")]
        public void Totp_matches_rfc_6238_vectors(OtpAlgorithm algorithm, string key, string expected)
        {
            using var secret = new OtpSecret(System.Text.Encoding.ASCII.GetBytes(key));
            var timestamp = DateTimeOffset.FromUnixTimeSeconds(59);

            var actual = Totp.Generate(secret, timestamp, 30, algorithm, OtpDigits.Eight);

            Assert.Equal(expected, actual);
        }

        [Fact]
        public void Hotp_verification_accepts_a_configured_look_ahead_window()
        {
            using var secret = new OtpSecret("12345678901234567890"u8);
            var code = Hotp.Generate(secret, 12);

            var accepted = Hotp.Verify(code, secret, 10, 2, OtpAlgorithm.Sha1, OtpDigits.Six, out var matchedCounter);
            var rejected = Hotp.Verify(code, secret, 10, 1, OtpAlgorithm.Sha1, OtpDigits.Six, out _);

            Assert.True(accepted);
            Assert.Equal(12UL, matchedCounter);
            Assert.False(rejected);
        }

        [Fact]
        public void Totp_verification_supports_independent_past_and_future_windows()
        {
            using var secret = new OtpSecret("12345678901234567890"u8);
            var timestamp = DateTimeOffset.FromUnixTimeSeconds(1_000);
            var previousCode = Totp.Generate(secret, timestamp.AddSeconds(-30));
            var nextCode = Totp.Generate(secret, timestamp.AddSeconds(30));

            var previousAccepted = Totp.Verify(
                previousCode,
                secret,
                timestamp,
                1,
                0,
                30,
                OtpAlgorithm.Sha1,
                OtpDigits.Six,
                out var previousWindow);
            var nextAccepted = Totp.Verify(
                nextCode,
                secret,
                timestamp,
                0,
                1,
                30,
                OtpAlgorithm.Sha1,
                OtpDigits.Six,
                out var nextWindow);

            Assert.True(previousAccepted);
            Assert.Equal(32, previousWindow);
            Assert.True(nextAccepted);
            Assert.Equal(34, nextWindow);
        }

        [Fact]
        public void Secret_is_masked_and_rejects_use_after_disposal()
        {
            var secret = OtpSecret.FromBase32("MZXW6YTBOI");

            Assert.DoesNotContain("foobar", secret.ToString(), StringComparison.OrdinalIgnoreCase);
            secret.Dispose();

            Assert.Throws<ObjectDisposedException>(secret.ToBase32);
        }
    }
}
