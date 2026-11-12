namespace Neotales.Resilience
{

    /// <summary>
    /// What one execution of an operation ran with.
    /// </summary>
    /// <remarks>
    /// The context is built once per call and passed to the operation, to the classifiers
    /// and to the observer. It carries an operation key for correlation, the token that
    /// cancels the work, and a tag set the classifiers may read. It carries nothing about
    /// the policy, so an operation does not have to know which policies are around it.
    /// </remarks>
    public sealed class ResilienceContext
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ResilienceContext"/> class.
        /// </summary>
        /// <param name="operationKey">
        /// A key identifying the operation for the caller's own logs and for correlation.
        /// It is not exported as a metric dimension, because a key that reaches a metric is a
        /// key somebody can put a URL in.
        /// </param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <param name="tags">
        /// Values a classifier may read. An empty set is used when none is given, so a
        /// classifier never has to null check it.
        /// </param>
        public ResilienceContext(
            string? operationKey = null,
            CancellationToken cancellationToken = default,
            IReadOnlyDictionary<string, string>? tags = null)
        {
            this.OperationKey = operationKey;
            this.CancellationToken = cancellationToken;
            this.Tags = tags ?? new Dictionary<string, string>();
        }

        /// <summary>
        /// Gets the key identifying the operation, when the caller gave one.
        /// </summary>
        public string? OperationKey
        {
            get;
        }

        /// <summary>
        /// Gets the token that cancels the operation.
        /// </summary>
        /// <remarks>
        /// A policy that puts a timeout in front of the operation passes a derived token
        /// here rather than the caller's, so an operation observes the shorter of the two.
        /// </remarks>
        public CancellationToken CancellationToken
        {
            get;
        }

        /// <summary>
        /// Gets the values a classifier may read, never <see langword="null"/>.
        /// </summary>
        public IReadOnlyDictionary<string, string> Tags
        {
            get;
        }
    }
}
