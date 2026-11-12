using System.Diagnostics.Metrics;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using Neotales.Resilience;

namespace Neotales.Extensions.Resilience
{

    /// <summary>
    /// Reports what each pipeline's executions finished as: one log line and one counter
    /// reading.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The counter is <c>resilience.pipeline.completions</c> on the
    /// <c>Neotales.Resilience</c> meter, tagged with the pipeline name, the outcome, and
    /// whether the outcome was handled. A pipeline name is a bounded tag: the first hundred
    /// distinct names are reported under their own name and every name after that is
    /// reported as <c>other</c>, because an unbounded tag is a way for a caller to make a
    /// metrics backend expensive.
    /// </para>
    /// <para>
    /// An operation key is never exported. The key belongs to the caller, a caller who puts
    /// a URL in one has published a query string, and a URL is not a metric dimension. The
    /// operation is therefore reported as <c>other</c> in its own right, and the tag is
    /// there so a future version can add one without changing the instrument.
    /// </para>
    /// <para>
    /// One instance is shared by every configured pipeline, because the cardinality bound is
    /// only meaningful across all of them.
    /// </para>
    /// </remarks>
    public sealed partial class ResilienceTelemetry
    {
        private const int MaxPipelineTags = 100;
        private static readonly Meter pipelineMeter = new("Neotales.Resilience");
        private static readonly Counter<long> completions = pipelineMeter.CreateCounter<long>("resilience.pipeline.completions");
        private readonly Lock pipelineNames = new();
        private readonly HashSet<string> knownPipelineNames = new(StringComparer.Ordinal);
        private readonly ILogger logger;

        /// <summary>
        /// Initializes a new instance of the <see cref="ResilienceTelemetry"/> class.
        /// </summary>
        /// <param name="logger">
        /// The logger to write to, or <see langword="null"/> for a logger that discards. The
        /// category is <c>Neotales.Resilience</c>, and the host supplies it.
        /// </param>
        public ResilienceTelemetry(ILogger? logger = null)
        {
            this.logger = logger ?? NullLogger.Instance;
        }

        /// <summary>
        /// Records one completed execution.
        /// </summary>
        /// <param name="pipelineName">The name of the pipeline that ran.</param>
        /// <param name="resilienceEvent">How the execution finished.</param>
        /// <remarks>
        /// Called from inside the pipeline, on the caller's thread, so it is on the hot path
        /// of every execution. The work is one dictionary lookup under a lock and an
        /// interlocked counter add, and the log line is at information level with a
        /// structured template rather than an interpolated string, so a host that filters it
        /// out does not pay to format it.
        /// </remarks>
        public void Observe(string pipelineName, ResilienceEvent resilienceEvent)
        {
            var reason = resilienceEvent.OutcomeType.ToString();
            var metricPipelineName = this.GetMetricPipelineName(pipelineName);
            this.LogCompleted("pipeline", pipelineName, reason, "other", resilienceEvent.IsHandled);
            completions.Add(
                1,
                new KeyValuePair<string, object?>("resilience.pipeline", metricPipelineName),
                new KeyValuePair<string, object?>("resilience.operation", "other"),
                new KeyValuePair<string, object?>("resilience.outcome", reason),
                new KeyValuePair<string, object?>("resilience.policy", "pipeline"),
                new KeyValuePair<string, object?>("resilience.reason", reason),
                new KeyValuePair<string, object?>("resilience.handled", resilienceEvent.IsHandled));
        }

        /// <summary>
        /// Logs one completed execution.
        /// </summary>
        /// <param name="policy">The policy that ran, which is the pipeline in every case today.</param>
        /// <param name="pipeline">The name of the pipeline that ran.</param>
        /// <param name="reason">How the execution finished.</param>
        /// <param name="operation">The operation label, which is <c>other</c> for the same reason the tag is.</param>
        /// <param name="handled">Whether a policy acted on the outcome.</param>
        /// <remarks>
        /// Source generated rather than a call to <c>LoggerExtensions.LogInformation</c>, for two reasons
        /// that are one reason: the extension takes an object array, so the arguments are boxed and the
        /// array is allocated on every execution whether or not the host wants the line, and the check for
        /// whether the host wants it happens after that. This form checks first and allocates nothing when
        /// the answer is no. It is on the hot path of every execution of every configured pipeline.
        /// </remarks>
        [LoggerMessage(1, LogLevel.Information, "Resilience {Policy} completed for {Pipeline} with {Reason}; operation={Operation}; handled={Handled}")]
        private partial void LogCompleted(string policy, string pipeline, string reason, string operation, bool handled);

        private string GetMetricPipelineName(string pipelineName)
        {
            lock (this.pipelineNames)
            {
                if (this.knownPipelineNames.Contains(pipelineName))
                    return pipelineName;

                return this.knownPipelineNames.Count < MaxPipelineTags && this.knownPipelineNames.Add(pipelineName)
                    ? pipelineName
                    : "other";
            }
        }
    }
}
