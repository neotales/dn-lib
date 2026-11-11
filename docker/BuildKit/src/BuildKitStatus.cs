namespace Neotales.Docker.BuildKit
{

    /// <summary>One vertex, log, or status record from <c>Control.Status</c>.</summary>
    public sealed record BuildKitStatusUpdate
    {
        /// <summary>Gets the record kind: vertex, log, or status.</summary>
        public string Kind { get; init; } = string.Empty;

        /// <summary>Gets the vertex digest this record belongs to.</summary>
        public string? Vertex
        {
            get; init;
        }

        /// <summary>Gets the vertex or status name.</summary>
        public string? Name
        {
            get; init;
        }

        /// <summary>Gets log text.</summary>
        public string? Text
        {
            get; init;
        }

        /// <summary>Gets a vertex error.</summary>
        public string? Error
        {
            get; init;
        }

        /// <summary>Gets the current progress count.</summary>
        public long? Current
        {
            get; init;
        }

        /// <summary>Gets the total progress count.</summary>
        public long? Total
        {
            get; init;
        }
    }

    /// <summary>
    /// Reads the protobuf shape a BuildKit status message is made of.
    /// </summary>
    internal static class BuildKitStatus
    {
        /// <summary>
        /// Decodes a `StatusResponse` into the status updates it carries.
        /// </summary>
        /// <param name="message">The protobuf message to read.</param>
        /// <returns>The value the Engine returned.</returns>
        internal static IReadOnlyList<BuildKitStatusUpdate> Parse(ReadOnlySpan<byte> message)
        {
            var updates = new List<BuildKitStatusUpdate>();
            foreach (var vertex in Protobuf.ReadSubmessages(message, 1))
            {
                updates.Add(new BuildKitStatusUpdate
                {
                    Kind = "vertex",
                    Vertex = Protobuf.ReadStringField(vertex, 1),
                    Name = Protobuf.ReadStringField(vertex, 3),
                    Error = Protobuf.ReadStringField(vertex, 7),
                });
            }

            foreach (var status in Protobuf.ReadSubmessages(message, 2))
            {
                updates.Add(new BuildKitStatusUpdate
                {
                    Kind = "status",
                    Vertex = Protobuf.ReadStringField(status, 2),
                    Name = Protobuf.ReadStringField(status, 3),
                    Current = Protobuf.ReadVarintField(status, 4),
                    Total = Protobuf.ReadVarintField(status, 5),
                });
            }

            foreach (var log in Protobuf.ReadSubmessages(message, 3))
            {
                var text = Protobuf.ReadBytesField(log, 4);
                updates.Add(new BuildKitStatusUpdate
                {
                    Kind = "log",
                    Vertex = Protobuf.ReadStringField(log, 1),
                    Text = text.Length == 0
                        ? null
                        : System.Text.Encoding.UTF8.GetString(text),
                });
            }

            return updates;
        }
    }
}
