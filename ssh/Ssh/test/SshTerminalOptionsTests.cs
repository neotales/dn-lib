namespace Neotales.Ssh.Tests
{

    public static class SshTerminalOptionsTests
    {
        [Fact]
        public static void SessionOptions_PreservesTerminalSettings()
        {
            var terminal = new SshTerminalOptions("screen", 132, 43, 1056, 688);
            var session = new SshSessionOptions(terminal: terminal);

            Assert.Same(terminal, session.Terminal);
            Assert.Equal("screen", terminal.TerminalType);
            Assert.Equal(132, terminal.Columns);
            Assert.Equal(43, terminal.Rows);
        }

        [Theory]
        [InlineData(0, 24)]
        [InlineData(80, 0)]
        public static void Constructor_RejectsZeroCellDimensions(int columns, int rows)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new SshTerminalOptions(columns: columns, rows: rows));
        }
    }
}
