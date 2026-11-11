using System.Buffers.Binary;
using System.Collections.ObjectModel;

namespace Neotales.Ssh
{

    /// <summary>
    /// Represents one RFC 4254 terminal-mode opcode and value pair.
    /// </summary>
    public readonly record struct SshTerminalMode
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="SshTerminalMode"/> struct.
        /// </summary>
        /// <param name="opcode">The one-byte terminal-mode opcode.</param>
        /// <param name="value">The terminal-mode value.</param>
        public SshTerminalMode(byte opcode, long value)
        {
            if (opcode is 0 or >= 160)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(opcode),
                    opcode,
                    "SSH terminal mode opcodes must be between 1 and 159.");
            }

            if (value is < 0 or > uint.MaxValue)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(value),
                    value,
                    "SSH terminal mode values must fit in a uint32.");
            }

            this.Opcode = opcode;
            this.Value = checked((uint)value);
        }

        /// <summary>
        /// Gets the one-byte terminal-mode opcode.
        /// </summary>
        public byte Opcode
        {
            get;
        }

        /// <summary>
        /// Gets the terminal-mode value.
        /// </summary>
        public uint Value
        {
            get;
        }
    }

    /// <summary>
    /// Defines terminal dimensions and modes for an SSH PTY request.
    /// </summary>
    public sealed class SshTerminalOptions
    {
        /// <summary>
        /// The largest terminal mode block this accepts: the 159 opcodes RFC 4254
        /// defines, five bytes each, and the terminating opcode.
        /// </summary>
        internal const int MaxTerminalModesEncodedBytes = (159 * 5) + 1;
        private const int MaximumTerminalModeCount = 159;
        private const int TerminalModePairBytes = 5;
        private const byte TerminalModeEnd = 0;

        /// <summary>
        /// Initializes a new instance of the <see cref="SshTerminalOptions"/> class.
        /// </summary>
        /// <param name="terminalType">The terminal type sent to the remote system.</param>
        /// <param name="columns">The terminal width in columns.</param>
        /// <param name="rows">The terminal height in rows.</param>
        /// <param name="widthPixels">The terminal width in pixels when known.</param>
        /// <param name="heightPixels">The terminal height in pixels when known.</param>
        /// <param name="modes">The terminal modes to send, in caller-supplied order.</param>
        public SshTerminalOptions(
            string terminalType = "xterm-256color",
            int columns = 80,
            int rows = 24,
            int widthPixels = 0,
            int heightPixels = 0,
            IEnumerable<SshTerminalMode>? modes = null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(terminalType);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(columns);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rows);
            ArgumentOutOfRangeException.ThrowIfNegative(widthPixels);
            ArgumentOutOfRangeException.ThrowIfNegative(heightPixels);

            this.TerminalType = terminalType;
            this.Columns = columns;
            this.Rows = rows;
            this.WidthPixels = widthPixels;
            this.HeightPixels = heightPixels;
            this.Modes = CopyAndValidateModes(modes);
        }

        /// <summary>
        /// Gets the terminal type sent in the PTY request.
        /// </summary>
        public string TerminalType
        {
            get;
        }

        /// <summary>
        /// Gets the terminal width in columns.
        /// </summary>
        public int Columns
        {
            get;
        }

        /// <summary>
        /// Gets the terminal height in rows.
        /// </summary>
        public int Rows
        {
            get;
        }

        /// <summary>
        /// Gets the terminal width in pixels when known.
        /// </summary>
        public int WidthPixels
        {
            get;
        }

        /// <summary>
        /// Gets the terminal height in pixels when known.
        /// </summary>
        public int HeightPixels
        {
            get;
        }

        /// <summary>
        /// Gets the validated terminal modes in their caller-supplied order.
        /// </summary>
        public IReadOnlyList<SshTerminalMode> Modes
        {
            get;
        }

        /// <summary>Reads a length-prefixed terminal mode block from a request body.</summary>
        /// <param name="reader">A reader positioned at the block's length prefix.</param>
        /// <returns>The decoded modes, in the order the peer sent them.</returns>
        /// <exception cref="FormatException">The block is truncated, over-long, or malformed.</exception>
        internal static IReadOnlyList<SshTerminalMode> DecodeTerminalModes(
            SshBinaryReader reader)
        {
            ArgumentNullException.ThrowIfNull(reader);
            if (reader.Remaining.Length < sizeof(uint))
                throw new FormatException("SSH terminal mode length is truncated.");

            var length = BinaryPrimitives.ReadUInt32BigEndian(
                reader.Remaining[..sizeof(uint)]);
            if (length > MaxTerminalModesEncodedBytes)
            {
                throw new FormatException(
                    $"SSH terminal modes exceed the {MaxTerminalModesEncodedBytes}-byte limit.");
            }

            if (length > reader.Remaining.Length - sizeof(uint))
            {
                throw new FormatException(
                    "SSH terminal mode length exceeds the available request data.");
            }

            return DecodeTerminalModes(reader.ReadStringBytes());
        }

        /// <summary>Decodes an already-unwrapped terminal mode block.</summary>
        /// <param name="encodedModes">The block, ending in the terminating opcode.</param>
        /// <returns>The decoded modes, in the order the peer sent them.</returns>
        /// <exception cref="FormatException">The block is over-long, has an undefined opcode, a duplicate opcode, or data after the terminator.</exception>
        internal static IReadOnlyList<SshTerminalMode> DecodeTerminalModes(
            ReadOnlySpan<byte> encodedModes)
        {
            if (encodedModes.Length > MaxTerminalModesEncodedBytes)
            {
                throw new FormatException(
                    $"SSH terminal modes exceed the {MaxTerminalModesEncodedBytes}-byte limit.");
            }

            var modes = new List<SshTerminalMode>();
            var opcodes = new HashSet<byte>();
            var offset = 0;
            while (offset < encodedModes.Length)
            {
                var opcode = encodedModes[offset];
                if (opcode == TerminalModeEnd)
                {
                    if (offset != encodedModes.Length - 1)
                    {
                        throw new FormatException(
                            "SSH terminal modes contain data after TTY_OP_END.");
                    }

                    return modes.AsReadOnly();
                }

                if (opcode >= 160)
                {
                    throw new FormatException(
                        $"SSH terminal mode opcode {opcode} is not defined by RFC 4254.");
                }

                if (encodedModes.Length - offset < TerminalModePairBytes)
                {
                    throw new FormatException(
                        "SSH terminal modes contain a truncated opcode/value pair.");
                }

                if (!opcodes.Add(opcode))
                    throw new FormatException($"SSH terminal mode opcode {opcode} is duplicated.");

                var value = BinaryPrimitives.ReadUInt32BigEndian(
                    encodedModes.Slice(offset + 1, sizeof(uint)));
                modes.Add(new SshTerminalMode(opcode, value));
                offset += TerminalModePairBytes;
            }

            throw new FormatException("SSH terminal modes are missing TTY_OP_END.");
        }

        /// <summary>Encodes this instance's modes as a terminal mode block.</summary>
        /// <returns>The block, ending in the terminating opcode.</returns>
        internal byte[] EncodeTerminalModes()
        {
            var result = new byte[checked(
                (this.Modes.Count * TerminalModePairBytes) + 1)];
            for (var index = 0; index < this.Modes.Count; index++)
            {
                var mode = this.Modes[index];
                var offset = checked(index * TerminalModePairBytes);
                result[offset] = mode.Opcode;
                BinaryPrimitives.WriteUInt32BigEndian(
                    result.AsSpan(offset + 1, sizeof(uint)),
                    mode.Value);
            }

            result[^1] = TerminalModeEnd;
            return result;
        }

        /// <summary>
        /// Copies the caller's modes and checks them, so a later change to the
        /// collection the caller passed in cannot change what is sent.
        /// </summary>
        /// <param name="modes">The modes to copy, or <see langword="null"/> for none.</param>
        /// <returns>
        /// The validated modes in the caller's order, wrapped so a caller cannot
        /// get at the mutable list behind them.
        /// </returns>
        /// <exception cref="ArgumentException">
        /// An opcode is outside 1 to 159, an opcode appears twice, or there are
        /// more than <see cref="MaximumTerminalModeCount"/> of them.
        /// </exception>
        private static ReadOnlyCollection<SshTerminalMode> CopyAndValidateModes(
            IEnumerable<SshTerminalMode>? modes)
        {
            if (modes is null)
                return [];

            var copy = new List<SshTerminalMode>();
            var opcodes = new HashSet<byte>();
            foreach (var mode in modes)
            {
                if (mode.Opcode is 0 or >= 160)
                {
                    throw new ArgumentException(
                        "SSH terminal mode opcodes must be between 1 and 159.",
                        nameof(modes));
                }

                if (!opcodes.Add(mode.Opcode))
                {
                    throw new ArgumentException(
                        "SSH terminal mode opcodes must be unique.",
                        nameof(modes));
                }

                copy.Add(mode);
                if (copy.Count > MaximumTerminalModeCount)
                {
                    throw new ArgumentException(
                        $"SSH terminal modes cannot contain more than {MaximumTerminalModeCount} entries.",
                        nameof(modes));
                }
            }

            return copy.AsReadOnly();
        }
    }
}
