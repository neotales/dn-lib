using System.Text;

namespace Neotales.Ssh
{

    /// <summary>
    /// Reads the RFC 4253 section 4.2 identification string a peer sends before any
    /// binary packet, skipping the lines a server may print first.
    /// </summary>
    /// <remarks>
    /// SSH-1.99 is accepted as protocol 2.0, which is what every current peer means
    /// by it. A line is at most 255 bytes and the preamble before the identification
    /// is capped, because both are read one byte at a time from a stream a peer
    /// controls: an unbounded peer could otherwise keep a connection and a buffer
    /// alive indefinitely without ever sending an identification.
    /// </remarks>
    internal static class SshIdentification
    {
        private const int MaxLineBytes = 255;
        private const int MaxPreambleBytes = 8192;

        /// <summary>Reads the peer's identification string.</summary>
        /// <param name="stream">The stream positioned at the start of the peer's preamble.</param>
        /// <returns>The identification line, without its terminator.</returns>
        /// <exception cref="InvalidOperationException">The peer sent a line this cannot accept.</exception>
        internal static string Read(Stream stream)
        {
            ArgumentNullException.ThrowIfNull(stream);
            var reader = new LineReader();
            var one = new byte[1];
            while (true)
            {
                reader.EnsureRoom();
                var read = stream.Read(one, 0, 1);
                if (AcceptByte(reader, read, one[0]) is string identification)
                    return identification;
            }
        }

        /// <summary>Reads the peer's identification string.</summary>
        /// <param name="stream">The stream positioned at the start of the peer's preamble.</param>
        /// <param name="cancellationToken">Cancels the read.</param>
        /// <returns>The identification line, without its terminator.</returns>
        /// <exception cref="InvalidOperationException">The peer sent a line this cannot accept.</exception>
        internal static async Task<string> ReadAsync(
            Stream stream,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(stream);
            var reader = new LineReader();
            var one = new byte[1];
            while (true)
            {
                reader.EnsureRoom();
                var read = await stream.ReadAsync(one, cancellationToken)
                    .ConfigureAwait(false);
                if (AcceptByte(reader, read, one[0]) is string identification)
                    return identification;
            }
        }

        private static string? AcceptByte(LineReader reader, int read, byte value)
        {
            if (read == 0)
            {
                throw new InvalidOperationException(
                    "SSH client closed before version exchange.");
            }

            return reader.Accept(value);
        }

        private static bool HasSshPrefix(byte[] line, int length)
        {
            return length >= 6 && line.AsSpan(0, 4).SequenceEqual("SSH-"u8);
        }

        private static string ParseIdentification(byte[] line, int length)
        {
            var contentLength = length - 2;
            var protocolStart = 4;
            var protocolEnd = protocolStart;
            while (protocolEnd < contentLength && line[protocolEnd] != (byte)'-')
            {
                if (!IsTokenCharacter(line[protocolEnd]))
                {
                    throw new InvalidOperationException(
                        "SSH identification protocol contains a non-printable character.");
                }

                protocolEnd++;
            }

            if (protocolEnd >= contentLength)
            {
                throw new InvalidOperationException(
                    "SSH identification is missing a software version.");
            }

            var protocol = line.AsSpan(protocolStart, protocolEnd - protocolStart);
            if (!IsProtocol2(protocol))
            {
                throw new InvalidOperationException(
                    "SSH identification protocol is not 2.0.");
            }

            var softwareStart = protocolEnd + 1;
            var softwareEnd = softwareStart;
            while (softwareEnd < contentLength && line[softwareEnd] != (byte)' ')
            {
                if (!IsTokenCharacter(line[softwareEnd]))
                {
                    throw new InvalidOperationException(
                        "SSH identification software version contains a non-printable character.");
                }

                softwareEnd++;
            }

            if (softwareEnd == softwareStart)
            {
                throw new InvalidOperationException(
                    "SSH identification software version is empty.");
            }

            for (var index = softwareEnd; index < contentLength; index++)
            {
                if (IsCommentCharacter(line[index]))
                    continue;

                throw new InvalidOperationException(
                    "SSH identification comment contains a non-printable character.");
            }

            return Encoding.ASCII.GetString(line, 0, length);
        }

        private static bool IsProtocol2(ReadOnlySpan<byte> protocol)
        {
            return protocol.SequenceEqual("2.0"u8)
                || protocol.SequenceEqual("1.99"u8);
        }

        private static bool IsTokenCharacter(byte value)
        {
            return value is >= 0x21 and <= 0x7E;
        }

        private static bool IsCommentCharacter(byte value)
        {
            return value is >= 0x20 and <= 0x7E;
        }

        private sealed class LineReader
        {
            private readonly byte[] line = new byte[MaxLineBytes];
            private int length;
            private int preambleBytes;

            internal void EnsureRoom()
            {
                if (this.length == MaxLineBytes)
                {
                    throw new InvalidOperationException(
                        "SSH identification line exceeds 255 bytes.");
                }
            }

            internal string? Accept(byte value)
            {
                if (value == 0)
                {
                    throw new InvalidOperationException(
                        "SSH identification contains a NUL byte.");
                }

                this.line[this.length++] = value;
                if (value != (byte)'\n')
                    return null;

                if (this.length < 2 || this.line[this.length - 2] != (byte)'\r')
                {
                    throw new InvalidOperationException(
                        "SSH identification line must end with CRLF.");
                }

                if (HasSshPrefix(this.line, this.length))
                    return ParseIdentification(this.line, this.length);

                this.preambleBytes += this.length;
                if (this.preambleBytes > MaxPreambleBytes)
                {
                    throw new InvalidOperationException(
                        "SSH client version preamble exceeds the allowed limit.");
                }

                this.length = 0;
                return null;
            }
        }
    }
}
