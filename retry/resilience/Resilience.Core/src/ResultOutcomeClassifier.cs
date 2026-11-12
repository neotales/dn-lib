using Neotales.Results;

namespace Neotales.Resilience
{

    /// <summary>
    /// Classifies a <c>Neotales.Results</c> result, so a rejected result is a failure a
    /// policy can act on rather than a value that happened to arrive.
    /// </summary>
    /// <remarks>
    /// This is the default value classifier, which is why a pipeline in this repository
    /// retries a rejected <c>Result</c> with no configuration at all. It is public so that a
    /// caller composing their own value type can be classified the same way.
    /// </remarks>
    public static class ResultOutcomeClassifier
    {
        /// <summary>
        /// Decides whether a value is a rejected result.
        /// </summary>
        /// <typeparam name="T">The type the operation produces.</typeparam>
        /// <param name="value">The value the operation produced.</param>
        /// <param name="context">The context the operation ran in.</param>
        /// <returns>
        /// A handled classification carrying the result's error, or
        /// <see cref="OutcomeClassification.Success"/> when the value is not an
        /// <see cref="IResult"/> or the result holds a value.
        /// </returns>
        /// <remarks>
        /// A value that is not a result at all is a success, and a result that holds a value
        /// is a success, so the only thing this classifies is a rejected one.
        /// </remarks>
        public static OutcomeClassification Classify<T>(T value, ResilienceContext context)
        {
            if (value is not IResult result || result.HasValue)
                return OutcomeClassification.Success;

            return OutcomeClassification.Handled(result.ErrorOrDefault());
        }
    }
}
