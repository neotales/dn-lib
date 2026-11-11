namespace Neotales.Ssh
{

    /// <summary>Defines safe limits for SSH agent protocol messages.</summary>
    public static class SshAgentProtocol
    {
        /// <summary>Largest SSH agent frame accepted by this implementation.</summary>
        public const int MaxFrameBytes = 16 * 1024 * 1024;

        /// <summary>Largest SSH agent identity count accepted by this implementation.</summary>
        public const int MaxIdentityCount = 4096;

        /// <summary>Default maximum number of bytes in one SSH agent frame.</summary>
        public const int DefaultMaxFrameBytes = 1024 * 1024;

        /// <summary>Default maximum number of identities accepted from an SSH agent.</summary>
        public const int DefaultMaxIdentityCount = 1024;

        /// <summary>Largest UTF-8 comment accepted by this implementation.</summary>
        public const int MaxCommentBytes = 64 * 1024;

        /// <summary>Default maximum UTF-8 comment size accepted from an SSH agent.</summary>
        public const int DefaultMaxCommentBytes = 16 * 1024;

        /// <summary>Largest public-key blob accepted by this implementation.</summary>
        public const int MaxKeyBlobBytes = 256 * 1024;

        /// <summary>Default maximum public-key blob size accepted from an SSH agent.</summary>
        public const int DefaultMaxKeyBlobBytes = 256 * 1024;

        /// <summary>Largest UTF-8 extension name accepted by this implementation.</summary>
        public const int MaxExtensionNameBytes = 1024;

        /// <summary>Default maximum UTF-8 extension name size.</summary>
        public const int DefaultMaxExtensionNameBytes = 256;

        /// <summary>Largest extension payload accepted by this implementation.</summary>
        public const int MaxExtensionContentsBytes = 256 * 1024;

        /// <summary>Default maximum extension payload size.</summary>
        public const int DefaultMaxExtensionContentsBytes = 64 * 1024;

        /// <summary>Largest agent extension count returned by the query extension.</summary>
        public const int MaxExtensionCount = 256;

        /// <summary>Largest session identifier accepted by a session binding.</summary>
        public const int MaxSessionIdBytes = 128;

        /// <summary>Largest number of session bindings retained on one connection.</summary>
        public const int MaxSessionBindings = 16;

        /// <summary>The agent's answer to a request it refused, as SSH_AGENT_FAILURE.</summary>
        internal const byte Failure = 5;

        /// <summary>The agent's answer to a request it carried out, as SSH_AGENT_SUCCESS.</summary>
        internal const byte Success = 6;

        /// <summary>The message number of a request for the agent's identity list.</summary>
        internal const byte RequestIdentities = 11;

        /// <summary>The message number of an answer carrying the agent's identity list.</summary>
        internal const byte IdentitiesAnswer = 12;

        /// <summary>The message number of a request to sign data with a held key.</summary>
        internal const byte SignRequest = 13;

        /// <summary>The message number of an answer carrying a signature.</summary>
        internal const byte SignResponse = 14;

        /// <summary>The message number of a request to add an identity.</summary>
        internal const byte AddIdentity = 17;

        /// <summary>The message number of a request to remove one identity.</summary>
        internal const byte RemoveIdentity = 18;

        /// <summary>The message number of a request to remove every identity.</summary>
        internal const byte RemoveAllIdentities = 19;

        /// <summary>The message number of a request to lock the agent's secrets.</summary>
        internal const byte Lock = 22;

        /// <summary>The message number of a request to unlock the agent's secrets.</summary>
        internal const byte Unlock = 23;

        /// <summary>The message number of a request to add a lifetime-constrained identity.</summary>
        internal const byte AddIdentityConstrained = 25;

        /// <summary>The message number of an agent extension request.</summary>
        internal const byte Extension = 27;

        /// <summary>The answer to an extension request the agent does not implement.</summary>
        internal const byte ExtensionFailure = 28;

        /// <summary>The answer to an extension request the agent implements.</summary>
        internal const byte ExtensionResponse = 29;

        /// <summary>The constraint kind asking for a use-time confirmation.</summary>
        internal const byte ConstrainLifetime = 1;

        /// <summary>The constraint kind confirming a use-time confirmation.</summary>
        internal const byte ConstrainConfirm = 2;

        /// <summary>The constraint kind naming an extension that must also be present.</summary>
        internal const byte ConstrainExtension = 255;

        /// <summary>The signature flags naming RSA with SHA-256.</summary>
        internal const uint RsaSha256 = 2;

        /// <summary>The signature flags naming RSA with SHA-512.</summary>
        internal const uint RsaSha512 = 4;

        /// <summary>The name of the session binding extension this implementation answers.</summary>
        internal const string SessionBindExtension = "session-bind@openssh.com";
    }
}
