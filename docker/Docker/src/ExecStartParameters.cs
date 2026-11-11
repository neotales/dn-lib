using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>Specifies how Docker starts an exec instance.</summary>
    public sealed class ExecStartParameters
    {
        /// <summary>Gets whether Docker detaches after starting.</summary>
        [JsonPropertyName("Detach")]
        public bool? Detach
        {
            get; init;
        }

        /// <summary>Gets whether Docker allocates a TTY.</summary>
        [JsonPropertyName("Tty")]
        public bool? Tty
        {
            get; init;
        }
    }
}
