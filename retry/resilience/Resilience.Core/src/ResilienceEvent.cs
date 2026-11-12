namespace Neotales.Resilience
{

    /// <summary>
    /// What one completed execution looked like, as the pipeline's observer sees it.
    /// </summary>
    /// <param name="OperationKey">
    /// The key from the <see cref="ResilienceContext"/> the execution ran with, or
    /// <see langword="null"/> when the caller gave none.
    /// </param>
    /// <param name="OutcomeType">How the execution finished.</param>
    /// <param name="IsHandled">Whether a policy acted on the outcome.</param>
    /// <remarks>
    /// <para>
    /// The event carries the classification and nothing else: no value, no exception and
    /// no request. An observer runs inside the pipeline on the caller's thread, so an
    /// observer that blocks delays the operation, and an exception it throws is swallowed
    /// rather than allowed to replace the outcome.
    /// </para>
    /// <para>
    /// An operation key reaches this type, and it is deliberately not promoted to a metric
    /// dimension by anything in this repository: an operation key is chosen by the caller
    /// and a caller who puts a query string in one has published it.
    /// </para>
    /// </remarks>
    public readonly record struct ResilienceEvent(string? OperationKey, OutcomeType OutcomeType, bool IsHandled);
}
