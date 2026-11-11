
namespace Neotales.Crypto.X509.Tests
{

    public class CertificatePolicyTests
    {
        [Fact]
        public void Issued_Serial_Is_Positive_NonZero_And_At_Most_20_Octets()
        {
            using var certificate = new CertificateRequestBuilder()
                .WithSubject("CN=serial-policy")
                .WithDateRange(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(1))
                .WithRsa(2048)
                .BuildCertificate();
            var serial = certificate.SerialNumberBytes.Span;

            Assert.InRange(serial.Length, 1, 20);
            Assert.Equal(0, serial[0] & 0x80);
            Assert.Contains(serial.ToArray(), static value => value != 0);
        }

        [Fact]
        public void Builder_Rejects_Inverted_Validity_Window()
        {
            var notBefore = DateTimeOffset.UtcNow;
            var notAfter = notBefore.AddMinutes(-1);

            Assert.Throws<InvalidOperationException>(() => new CertificateRequestBuilder()
                .WithSubject("CN=invalid-window")
                .WithDateRange(notBefore, notAfter)
                .WithRsa(2048)
                .BuildCertificate());
        }

        [Fact]
        public void Path_Length_Without_Ca_Is_Rejected()
        {
            Assert.Throws<InvalidOperationException>(() => new CertificateRequestBuilder()
                .WithSubject("CN=leaf-path")
                .WithPathLengthConstraint(0, critical: true)
                .WithRsa(2048)
                .Build());
        }

        [Fact]
        public void Dispose_Releases_Owned_Rsa_And_Allows_Repeated_Calls()
        {
            var builder = new CertificateRequestBuilder()
                .WithSubject("CN=dispose-policy")
                .WithRsa(2048);
            builder.Dispose();
            builder.Dispose();

            using var certificate = new CertificateRequestBuilder()
                .WithSubject("CN=dispose-policy-new")
                .WithRsa(2048)
                .BuildCertificate();
            Assert.NotNull(certificate);
        }
    }

}
