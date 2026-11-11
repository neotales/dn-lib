namespace Neotales.Docker.BuildKit
{

    /// <summary>
    /// Initializes the secret service over one session's secret list.
    /// </summary>
    internal sealed class BuildKitSecretSync
    {
        private readonly Dictionary<string, byte[]> secrets;
        private bool completed;

        /// <summary>
        /// Initializes a new instance of the <see cref="BuildKitSecretSync"/> class.
        /// <para>
        /// the secret service over one session's secret list.
        /// </para>
        /// </summary>
        /// <param name="secrets">The secrets this session serves.</param>
        internal BuildKitSecretSync(IReadOnlyList<BuildKitSecret> secrets)
        {
            this.secrets = secrets.ToDictionary(
                secret => secret.Id,
                secret => secret.Value.ToArray(),
                StringComparer.Ordinal);
        }

        /// <summary>
        /// Gets a value indicating whether every declared byte has arrived.
        /// </summary>
        internal bool Completed
        {
            get
            {
                return this.completed;
            }
        }

        /// <summary>
        /// Answers one secrets request and returns the packets to write back.
        /// </summary>
        /// <param name="message">The protobuf message to read.</param>
        /// <param name="status">The status string the daemon refuses a directory with.</param>
        /// <returns>The value the Engine returned.</returns>
        internal List<byte[]> Accept(byte[] message, out string status)
        {
            var replies = new List<byte[]>();
            if (this.completed)
            {
                status = "0";
                return replies;
            }

            try
            {
                var request = GrpcFrames.DecodeMessage(message);
                var id = Protobuf.ReadStringField(request, 1);
                if (id is null || !this.secrets.TryGetValue(id, out var value))
                {
                    status = "5";
                    this.completed = true;
                    return replies;
                }

                var response = Protobuf.BytesField(1, value);
                replies.Add(GrpcFrames.EncodeMessage(response));
                status = "0";
                this.completed = true;
            }
            catch (BuildKitException)
            {
                status = "13";
                this.completed = true;
            }

            return replies;
        }
    }
}
