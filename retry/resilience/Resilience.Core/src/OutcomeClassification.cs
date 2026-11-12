namespace Neotales.Resilience
{

    /// <summary>
    /// What a classifier decided about a value, before it became an
    /// <see cref="Outcome{T}"/>.
    /// </summary>
    /// <param name="IsHandled">Whether a policy should act on the value as a failure.</param>
    /// <param name="Failure">
    /// The reason, when the classifier has one. It is an <see cref="object"/> because the
    /// reason belongs to the value being classified.
    /// </param>
    /// <remarks>
    /// A classifier is the whole of what this package knows about failure. It is a function
    /// from a value to this type, so a policy never has to know whether a failure arrived as
    /// an exception, as a rejected result or as a bad status code.
    /// </remarks>
    public readonly record struct OutcomeClassification(bool IsHandled, object? Failure = null)
    {
        /// <summary>
        /// Gets the classification for a value that is not a failure.
        /// </summary>
        public static OutcomeClassification Success { get; } = new(false);

        /// <summary>
        /// Creates the classification for a value that is a failure a policy should act on.
        /// </summary>
        /// <param name="failure">The reason, or <see langword="null"/> when there is not one to give.</param>
        /// <returns>A handled classification carrying <paramref name="failure"/>.</returns>
        public static OutcomeClassification Handled(object? failure = null) => new(true, failure);
    }

    /// <summary>
    /// Decides whether a value the operation produced counts as a failure.
    /// </summary>
    /// <typeparam name="T">The type the operation produces.</typeparam>
    /// <param name="value">The value the operation produced.</param>
    /// <param name="context">The context the operation ran in, for tags and an operation key.</param>
    /// <returns>
    /// A handled classification to treat the value as a failure, or
    /// <see cref="OutcomeClassification.Success"/> to return it as a value.
    /// </returns>
    /// <remarks>
    /// This is a value classifier, not an exception classifier. A value that represents a
    /// failure, such as a rejected <c>Neotales.Results</c> result, is classified here
    /// rather than being turned into an exception first.
    /// </remarks>
    public delegate OutcomeClassification OutcomeClassifier<in T>(T value, ResilienceContext context);

    /// <summary>
    /// Decides whether an exception the operation threw is a failure a policy should act on.
    /// </summary>
    /// <param name="exception">The exception the operation threw.</param>
    /// <param name="context">The context the operation ran in, for tags and an operation key.</param>
    /// <returns>
    /// <see langword="true"/> to treat the exception as a handled failure, and
    /// <see langword="false"/> to return it as an outcome nothing should retry.
    /// </returns>
    /// <remarks>
    /// The pipeline handles every exception by default, which is what a library wants: an
    /// unexpected exception is a failed call, and a caller that would rather see it than
    /// retry it says so here. Build the delegate from
    /// <see cref="ExceptionClassifiers"/> rather than writing the test twice.
    /// </remarks>
    public delegate bool ExceptionClassifier(Exception exception, ResilienceContext context);
}
