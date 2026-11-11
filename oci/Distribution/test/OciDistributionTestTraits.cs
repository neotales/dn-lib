using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;

namespace Neotales.Oci.Distribution.Tests
{

    /// <summary>Query names used to classify OCI Distribution tests with xunit traits.</summary>
    public static class OciDistributionTestTraits
    {
        /// <summary>The trait name the group workflow filters on.</summary>
        public const string Kind = "Kind";

        /// <summary>A test that needs no network, no daemon and no fixture.</summary>
        public const string Unit = "Unit";

        /// <summary>A test that needs a reachable registry.</summary>
        public const string Integration = "Integration";

        /// <summary>A test that drives the whole flow through a real registry.</summary>
        public const string E2E = "E2E";

        /// <summary>A test that is allowed to take minutes rather than milliseconds.</summary>
        public const string LongRunning = "LongRunning";
    }
}
