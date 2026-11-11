namespace Neotales.Ssh
{

    /// <summary>
    /// Represents one server-supplied keyboard-interactive authentication prompt.
    /// </summary>
    public sealed class SshKeyboardInteractivePrompt
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="SshKeyboardInteractivePrompt"/> class.
        /// </summary>
        /// <param name="text">The prompt text the server sent.</param>
        /// <param name="echo">
        /// <see langword="true"/> when the response may be displayed while it is
        /// typed, which is how a one-time password prompt is distinguished from
        /// a password prompt.
        /// </param>
        public SshKeyboardInteractivePrompt(string text, bool echo)
        {
            this.Text = text;
            this.Echo = echo;
        }

        /// <summary>
        /// Gets the prompt text.
        /// </summary>
        public string Text
        {
            get;
        }

        /// <summary>
        /// Gets a value indicating whether the response may be displayed while entered.
        /// </summary>
        public bool Echo
        {
            get;
        }
    }
}
