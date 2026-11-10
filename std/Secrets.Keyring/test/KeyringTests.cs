using System.Runtime.InteropServices;

using Neotales.Secrets.Linux;

namespace Neotales.Secrets.Tests
{

    public class KeyringTests
    {
        [Fact]
        public void IsOsSupported_ReturnsTrueOnSupportedPlatform()
        {
            Assert.True(Keyring.IsOsSupported);
        }

        [Fact]
        public void SetSecret_And_GetSecret_ReturnsCorrectValue()
        {
            RequireAvailableKeyring();

            var service = $"TestService_{Guid.NewGuid():N}";
            var account = "test@example.com";
            var secret = "PLACEHOLDER-not-a-real-secret";

            Keyring.SetSecret(service, account, secret);
            var retrieved = Keyring.GetSecret(service, account);

            Assert.Equal(secret, retrieved);

            Keyring.DeleteSecret(service, account);
        }

        [Fact]
        public void SetSecret_Bytes_And_GetSecretAsBytes_ReturnsCorrectValue()
        {
            RequireAvailableKeyring();

            var service = $"TestService_{Guid.NewGuid():N}";
            var account = "test@example.com";
            var secret = new byte[] { 1, 2, 3, 4, 5 };

            Keyring.SetSecret(service, account, secret);
            var retrieved = Keyring.GetSecretAsBytes(service, account);

            Assert.Equal(secret, retrieved);

            Keyring.DeleteSecret(service, account);
        }

        [Fact]
        public void GetSecret_ReturnsNull_WhenNotFound()
        {
            RequireAvailableKeyring();

            var service = $"NonExistent_{Guid.NewGuid():N}";
            var account = "nonexistent@example.com";

            var result = Keyring.GetSecret(service, account);

            Assert.Null(result);
        }

        [Fact]
        public void GetSecretAsSecureString_ReturnsSecureString()
        {
            RequireAvailableKeyring();

            var service = $"TestService_{Guid.NewGuid():N}";
            var account = "secure@example.com";
            var secret = "PLACEHOLDER-not-a-real-secret";

            Keyring.SetSecret(service, account, secret);
            using var secureString = Keyring.GetSecretAsSecureString(service, account);

            Assert.NotNull(secureString);
            Assert.True(secureString.Length > 0);

            Keyring.DeleteSecret(service, account);
        }

        [Fact]
        public void ListSecrets_ReturnsRecordsForService()
        {
            RequireAvailableKeyring();

            var service = $"ListTestService_{Guid.NewGuid():N}";
            var account1 = "user1@example.com";
            var account2 = "user2@example.com";
            var secret1 = "password1";
            var secret2 = "password2";

            Keyring.SetSecret(service, account1, secret1);
            Keyring.SetSecret(service, account2, secret2);

            var records = Keyring.ListSecrets(service);

            Assert.NotEmpty(records);
            Assert.Contains(records, r => r.Account == account1);
            Assert.Contains(records, r => r.Account == account2);

            Keyring.DeleteSecret(service, account1);
            Keyring.DeleteSecret(service, account2);
        }

        [Fact]
        public void ListSecrets_ReturnsEmptyList_WhenServiceNotFound()
        {
            RequireAvailableKeyring();

            var service = $"NonExistentService_{Guid.NewGuid():N}";

            var records = Keyring.ListSecrets(service);

            Assert.Empty(records);
        }

        [Fact]
        public void DeleteSecret_RemovesSecret()
        {
            RequireAvailableKeyring();

            var service = $"DeleteTestService_{Guid.NewGuid():N}";
            var account = "delete@example.com";
            var secret = "PLACEHOLDER-removed-by-the-test";

            Keyring.SetSecret(service, account, secret);
            Keyring.DeleteSecret(service, account);
            var result = Keyring.GetSecret(service, account);

            Assert.Null(result);
        }

        private static void RequireAvailableKeyring()
        {
            var isSupported = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ||
                              RuntimeInformation.IsOSPlatform(OSPlatform.Linux) ||
                              RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
            Assert.SkipWhen(!isSupported, "The OS keyring is not supported on this platform.");
            Assert.SkipWhen(
                RuntimeInformation.IsOSPlatform(OSPlatform.Windows) && !Environment.UserInteractive,
                "Windows keyring tests require an interactive logon session.");
            Assert.SkipWhen(
                RuntimeInformation.IsOSPlatform(OSPlatform.OSX) &&
                !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SSH_CONNECTION")),
                "macOS keyring tests require a graphical login session, not SSH.");
            Assert.SkipWhen(
                RuntimeInformation.IsOSPlatform(OSPlatform.Linux) &&
                string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS")),
                "Linux keyring tests require a DBus session with a Secret Service.");

            // A session bus is not enough. A Secret Service can answer while its
            // collection is locked, and then every write fails. Prove the store
            // works before running a test that needs it, so a locked collection
            // reads as "not available" instead of five failures.
            const string probeService = "Neotales.Secrets.Keyring.Probe";
            var probeAccount = Guid.NewGuid().ToString("N");
            try
            {
                Keyring.SetSecret(probeService, probeAccount, "probe");
            }
            catch (OsSecretException exception)
            {
                Assert.Skip($"The session keyring cannot store a secret: {exception.Message}");
                return;
            }

            Keyring.DeleteSecret(probeService, probeAccount);
        }
    }
}
