namespace Neotales.KeePass.Otp.Tests
{

    public class OtpUriTests
    {
        [Fact]
        public void Totp_uri_round_trips_canonical_parameters()
        {
            const string value = "otpauth://totp/Example%3Aalice%40example.com?secret=JBSWY3DPEHPK3PXP&issuer=Example&algorithm=SHA256&digits=8&period=45";
            using var uri = OtpUri.Parse(value);

            var actual = uri.ToUriString();

            Assert.Equal("alice@example.com", uri.AccountName);
            Assert.Equal("Example", uri.Issuer);
            var parameters = Assert.IsType<TotpParameters>(uri.Parameters);
            Assert.Equal(45, parameters.Period);
            Assert.Equal(OtpAlgorithm.Sha256, parameters.Algorithm);
            Assert.Equal(OtpDigits.Eight, parameters.Digits);
            Assert.Equal(value, actual);
        }

        [Fact]
        public void Hotp_uri_supports_padded_and_lowercase_base32_secrets()
        {
            using var uri = OtpUri.Parse("otpauth://hotp/alice?secret=mzxw6ytboi======&counter=7");

            var parameters = Assert.IsType<HotpParameters>(uri.Parameters);

            Assert.Equal(7UL, parameters.Counter);
            Assert.Equal("MZXW6YTBOI", parameters.Secret.ToBase32());
        }

        [Fact]
        public void Uri_formatting_does_not_contain_the_secret()
        {
            const string secret = "JBSWY3DPEHPK3PXP";
            using var uri = OtpUri.Parse(
                "otpauth://totp/alice?secret=" + secret + "&issuer=Example");

            var formatted = uri.ToString();

            Assert.DoesNotContain(secret, formatted, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(secret, uri.ToUriString(), StringComparison.OrdinalIgnoreCase);
        }

        [Theory]
        [InlineData("https://totp/alice?secret=JBSWY3DP")]
        [InlineData("otpauth://totp/alice?secret=JBSWY3DP&secret=JBSWY3DP")]
        [InlineData("otpauth://totp/One%3Aalice?secret=JBSWY3DP&issuer=Two")]
        [InlineData("otpauth://hotp/alice?secret=JBSWY3DP")]
        [InlineData("otpauth://totp/alice?secret=JBSWY3DP&counter=2")]
        [InlineData("otpauth://totp/alice?secret=JBSWY3DP&period=0")]
        [InlineData("otpauth://totp/alice?secret=JBSWY3DP&algorithm=sha1")]
        [InlineData("otpauth://totp/alice?secret=MZXW6YTB!I")]
        [InlineData("otpauth://totp/alice?secret=MZXW6YR")]
        [InlineData("otpauth://totp/alice?secret=JBSWY3DP#fragment")]
        public void Uri_parser_rejects_malformed_inputs(string value)
        {
            Assert.Throws<FormatException>(() => OtpUri.Parse(value));
            Assert.False(OtpUri.TryParse(value, out _));
        }

        [Fact]
        public void Base32_parser_rejects_an_oversized_secret_before_decoding()
        {
            var oversized = new string('A', 1_678_000);

            Assert.Throws<ArgumentException>(() => OtpSecret.FromBase32(oversized));
        }

        [Theory]
        [InlineData("A")]
        [InlineData("MZXW6==")]
        [InlineData("MZXW6YTB!I")]
        public void Base32_parser_rejects_malformed_inputs(string value)
        {
            Assert.Throws<FormatException>(() => OtpSecret.FromBase32(value));
        }
    }
}
