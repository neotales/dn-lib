namespace Neotales.Resilience
{

    /// <summary>
    /// The token bucket's shape: how much a full bucket holds, and how fast it refills.
    /// </summary>
    /// <remarks>
    /// The defaults are a bucket of ten refilling at one per second, which allows a burst of
    /// ten and then one a second. Both numbers are the contract: a caller who needs a steady
    /// rate rather than a burst sets the capacity to the rate they want to sustain.
    /// </remarks>
    public sealed class TokenBucketRateLimiterOptions
    {
        /// <summary>
        /// Gets the number of tokens a full bucket holds, which is also the largest burst.
        /// </summary>
        /// <remarks>The default is 10. It must be at least 1.</remarks>
        public int Capacity { get; init; } = 10;

        /// <summary>
        /// Gets the number of tokens added per second while the bucket is being drained.
        /// </summary>
        /// <remarks>The default is 1. It must be greater than zero.</remarks>
        public double TokensPerSecond { get; init; } = 1;

        /// <summary>
        /// Gets the clock the refill is measured against.
        /// </summary>
        /// <remarks>
        /// The default is <see cref="DateTimeOffset.UtcNow"/>. Inject a clock to test
        /// refilling without waiting for it.
        /// </remarks>
        public Func<DateTimeOffset> UtcNow { get; init; } = static () => DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// Limits how often operations start, allowing a burst up to the bucket's capacity.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The limiter takes a token before the operation runs and rejects the call when there
    /// is none, so the rate is bounded on starts rather than on completions: a call that
    /// takes a minute still consumes one token, and a dependency that has become slow does
    /// not get to run more of them.
    /// </para>
    /// <para>
    /// The refill is computed from elapsed time rather than from a timer, so there is no
    /// background work and a limiter that is not used costs nothing. The arithmetic is
    /// floating point because the refill rate is, and the token count is clamped to the
    /// capacity so an idle limiter does not accumulate an unbounded burst.
    /// </para>
    /// <para>
    /// One limiter is shared state for one dependency, exactly as a bulkhead is.
    /// </para>
    /// </remarks>
    public sealed class TokenBucketRateLimiter
    {
        private readonly Lock gate = new();
        private readonly ResiliencePipeline pipeline;
        private readonly TokenBucketRateLimiterOptions options;
        private DateTimeOffset lastRefill;
        private double tokens;

        /// <summary>
        /// Initializes a new instance of the <see cref="TokenBucketRateLimiter"/> class with
        /// a full bucket.
        /// </summary>
        /// <param name="pipeline">
        /// The pipeline each call runs through, or <see langword="null"/> for
        /// <see cref="ResiliencePipeline.Default"/>.
        /// </param>
        /// <param name="options">
        /// The capacity, the refill rate and the clock, or <see langword="null"/> for a
        /// bucket of ten refilling at one per second.
        /// </param>
        /// <exception cref="ArgumentOutOfRangeException">
        /// <see cref="TokenBucketRateLimiterOptions.Capacity"/> is less than 1, or
        /// <see cref="TokenBucketRateLimiterOptions.TokensPerSecond"/> is not positive.
        /// </exception>
        public TokenBucketRateLimiter(ResiliencePipeline? pipeline = null, TokenBucketRateLimiterOptions? options = null)
        {
            this.pipeline = pipeline ?? ResiliencePipeline.Default;
            this.options = options ?? new TokenBucketRateLimiterOptions();
            ArgumentOutOfRangeException.ThrowIfLessThan(this.options.Capacity, 1);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(this.options.TokensPerSecond);
            this.tokens = this.options.Capacity;
            this.lastRefill = this.options.UtcNow();
        }

        /// <summary>
        /// Runs an operation if a token is available.
        /// </summary>
        /// <typeparam name="T">The type the operation produces.</typeparam>
        /// <param name="operation">The operation to run. It receives the context it is running with.</param>
        /// <param name="context">The context to run with, or <see langword="null"/> for a fresh one.</param>
        /// <param name="outcomeClassifier">
        /// Decides whether the produced value is a failure, or
        /// <see langword="null"/> for <see cref="ResultOutcomeClassifier"/>.
        /// </param>
        /// <returns>
        /// The outcome of the operation, or a rejected outcome when the bucket is empty. A
        /// rejection means the operation was not attempted.
        /// </returns>
        public Outcome<T> Execute<T>(
            Func<ResilienceContext, T> operation,
            ResilienceContext? context = null,
            OutcomeClassifier<T>? outcomeClassifier = null)
        {
            if (!this.TryAcquire())
                return Outcome<T>.Rejected("Rate limit exceeded.");

            return this.pipeline.Execute(operation, context, outcomeClassifier);
        }

        /// <summary>
        /// Runs an operation if a token is available.
        /// </summary>
        /// <typeparam name="T">The type the operation produces.</typeparam>
        /// <param name="operation">The operation to run. It receives the context it is running with.</param>
        /// <param name="context">The context to run with, or <see langword="null"/> for a fresh one.</param>
        /// <param name="outcomeClassifier">
        /// Decides whether the produced value is a failure, or
        /// <see langword="null"/> for <see cref="ResultOutcomeClassifier"/>.
        /// </param>
        /// <returns>
        /// The outcome of the operation, or a rejected outcome when the bucket is empty. A
        /// rejection means the operation was not attempted.
        /// </returns>
        public async ValueTask<Outcome<T>> ExecuteAsync<T>(
            Func<ResilienceContext, ValueTask<T>> operation,
            ResilienceContext? context = null,
            OutcomeClassifier<T>? outcomeClassifier = null)
        {
            if (!this.TryAcquire())
                return Outcome<T>.Rejected("Rate limit exceeded.");

            return await this.pipeline.ExecuteAsync(operation, context, outcomeClassifier).ConfigureAwait(false);
        }

        private bool TryAcquire()
        {
            lock (this.gate)
            {
                var now = this.options.UtcNow();
                this.tokens = Math.Min(this.options.Capacity, this.tokens + ((now - this.lastRefill).TotalSeconds * this.options.TokensPerSecond));
                this.lastRefill = now;
                if (this.tokens < 1)
                    return false;

                this.tokens--;
                return true;
            }
        }
    }
}
