namespace Neotales.Resilience
{

    /// <summary>
    /// Limits how many operations run at once, and how many wait for a permit.
    /// </summary>
    /// <remarks>
    /// The defaults are ten concurrent and no queue, which rejects the eleventh caller
    /// rather than making it wait. That is a deliberate choice over a queue of unbounded
    /// length: a queue that grows without limit turns a slow dependency into an
    /// out-of-memory condition, and a caller who wants waiting to be allowed says so.
    /// </remarks>
    public sealed class BulkheadOptions
    {
        /// <summary>
        /// Gets the number of operations that may run at once.
        /// </summary>
        /// <remarks>The default is 10. It must be at least 1.</remarks>
        public int MaxConcurrency { get; init; } = 10;

        /// <summary>
        /// Gets the number of callers that may wait for a permit before calls are rejected.
        /// </summary>
        /// <remarks>
        /// The default is 0, so a caller arriving when no permit is free is rejected
        /// immediately. It must not be negative.
        /// </remarks>
        public int MaxQueue
        {
            get; init;
        }
    }

    /// <summary>
    /// Runs operations up to a fixed concurrency, rejecting the rest instead of queueing
    /// them without limit.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A bulkhead bounds the work a slow dependency can hold: the permits are taken before
    /// the pipeline is called and released when it returns, so the number of operations in
    /// flight against the dependency is the number of permits and not the number of callers.
    /// </para>
    /// <para>
    /// The two entry points differ deliberately. The synchronous one rejects as soon as no
    /// permit is free, because a synchronous caller cannot wait for one without blocking a
    /// thread. The asynchronous one allows up to
    /// <see cref="BulkheadOptions.MaxQueue"/> callers to wait on the semaphore, and rejects
    /// beyond that. A caller who needs the queue sized says so; neither path blocks a
    /// thread on a permit.
    /// </para>
    /// <para>
    /// The permit is taken before the pipeline is called and released in a
    /// <see langword="finally"/>, so an operation that throws still gives its permit back.
    /// The semaphore lives for the lifetime of this object, which is why a bulkhead belongs
    /// to a dependency and is resolved once rather than constructed per call.
    /// </para>
    /// </remarks>
    public sealed class Bulkhead
    {
        private readonly SemaphoreSlim permits;
        private readonly BulkheadOptions options;
        private readonly ResiliencePipeline pipeline;
        private int queued;

        /// <summary>
        /// Initializes a new instance of the <see cref="Bulkhead"/> class.
        /// </summary>
        /// <param name="pipeline">
        /// The pipeline each call runs through, or <see langword="null"/> for
        /// <see cref="ResiliencePipeline.Default"/>.
        /// </param>
        /// <param name="options">
        /// The concurrency and queue bounds, or <see langword="null"/> for ten concurrent
        /// operations and no queue.
        /// </param>
        /// <exception cref="ArgumentOutOfRangeException">
        /// <see cref="BulkheadOptions.MaxConcurrency"/> is less than 1, or
        /// <see cref="BulkheadOptions.MaxQueue"/> is negative.
        /// </exception>
        public Bulkhead(ResiliencePipeline? pipeline = null, BulkheadOptions? options = null)
        {
            this.pipeline = pipeline ?? ResiliencePipeline.Default;
            this.options = options ?? new BulkheadOptions();
            ArgumentOutOfRangeException.ThrowIfLessThan(this.options.MaxConcurrency, 1);
            ArgumentOutOfRangeException.ThrowIfNegative(this.options.MaxQueue);
            this.permits = new SemaphoreSlim(this.options.MaxConcurrency);
        }

        /// <summary>
        /// Runs an operation if a permit is free.
        /// </summary>
        /// <typeparam name="T">The type the operation produces.</typeparam>
        /// <param name="operation">The operation to run. It receives the context it is running with.</param>
        /// <param name="context">The context to run with, or <see langword="null"/> for a fresh one.</param>
        /// <param name="outcomeClassifier">
        /// Decides whether the produced value is a failure, or
        /// <see langword="null"/> for <see cref="ResultOutcomeClassifier"/>.
        /// </param>
        /// <returns>
        /// The outcome of the operation, or a rejected outcome when no permit is free. A
        /// rejection here does not wait, whatever
        /// <see cref="BulkheadOptions.MaxQueue"/> is set to.
        /// </returns>
        public Outcome<T> Execute<T>(
            Func<ResilienceContext, T> operation,
            ResilienceContext? context = null,
            OutcomeClassifier<T>? outcomeClassifier = null)
        {
            if (!this.permits.Wait(0))
                return Outcome<T>.Rejected("Bulkhead queue is full.");

            try
            {
                return this.pipeline.Execute(operation, context, outcomeClassifier);
            }
            finally
            {
                this.permits.Release();
            }
        }

        /// <summary>
        /// Runs an operation, waiting for a permit when the queue allows it.
        /// </summary>
        /// <typeparam name="T">The type the operation produces.</typeparam>
        /// <param name="operation">The operation to run. It receives the context it is running with.</param>
        /// <param name="context">The context to run with, or <see langword="null"/> for a fresh one.</param>
        /// <param name="outcomeClassifier">
        /// Decides whether the produced value is a failure, or
        /// <see langword="null"/> for <see cref="ResultOutcomeClassifier"/>.
        /// </param>
        /// <returns>
        /// The outcome of the operation, a cancelled outcome when the caller's token fires
        /// while waiting for a permit, or a rejected outcome when the queue is full. A
        /// rejection means the operation was not attempted.
        /// </returns>
        public async ValueTask<Outcome<T>> ExecuteAsync<T>(
            Func<ResilienceContext, ValueTask<T>> operation,
            ResilienceContext? context = null,
            OutcomeClassifier<T>? outcomeClassifier = null)
        {
            var executionContext = context ?? new ResilienceContext();
            if (!this.permits.Wait(0))
            {
                if (Interlocked.Increment(ref this.queued) > this.options.MaxQueue)
                {
                    Interlocked.Decrement(ref this.queued);
                    return Outcome<T>.Rejected("Bulkhead queue is full.");
                }

                try
                {
                    await this.permits.WaitAsync(executionContext.CancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return Outcome<T>.Cancelled();
                }
                finally
                {
                    Interlocked.Decrement(ref this.queued);
                }
            }

            try
            {
                return await this.pipeline.ExecuteAsync(operation, executionContext, outcomeClassifier).ConfigureAwait(false);
            }
            finally
            {
                this.permits.Release();
            }
        }
    }
}
