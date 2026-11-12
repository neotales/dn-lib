namespace Neotales.Resilience
{

    /// <summary>
    /// Builds the <see cref="ExceptionClassifier"/> a pipeline uses to decide whether a
    /// thrown exception is a failure worth acting on.
    /// </summary>
    /// <remarks>
    /// Every method here returns a delegate rather than a predicate, because the pipeline
    /// takes a delegate and a caller who has to write the same <c>is</c> test at every call
    /// site writes it differently. Use <see cref="Handle{TException}()"/> for a type that
    /// means "this call failed, try again" and <see cref="Skip{TException}()"/> for a type
    /// that means "this is a bug, stop".
    /// </remarks>
    public static class ExceptionClassifiers
    {
        /// <summary>
        /// Creates a classifier that handles <typeparamref name="TException"/> and nothing
        /// else.
        /// </summary>
        /// <typeparam name="TException">The exception type that means the call failed.</typeparam>
        /// <returns>A classifier that returns <see langword="true"/> for that type and its subclasses.</returns>
        public static ExceptionClassifier Handle<TException>()
            where TException : Exception
            => static (exception, _) => exception is TException;

        /// <summary>
        /// Creates a classifier that handles everything except <typeparamref name="TException"/>.
        /// </summary>
        /// <typeparam name="TException">The exception type that is a bug rather than a failed call.</typeparam>
        /// <returns>
        /// A classifier that returns <see langword="false"/> for that type and its
        /// subclasses, and <see langword="true"/> for anything else.
        /// </returns>
        /// <remarks>
        /// A <see cref="TimeoutException"/> is the usual choice: a timeout is a transient
        /// failure and a retry is the right answer, while a
        /// <see cref="InvalidOperationException"/> usually means the caller is wrong and
        /// repeating the call will not change that.
        /// </remarks>
        public static ExceptionClassifier Skip<TException>()
            where TException : Exception
            => static (exception, _) => exception is not TException;

        /// <summary>
        /// Creates a classifier that handles the listed exception types and nothing else.
        /// </summary>
        /// <param name="exceptionTypes">The exception types that mean the call failed.</param>
        /// <returns>
        /// A classifier that returns <see langword="true"/> when the thrown exception is an
        /// instance of one of <paramref name="exceptionTypes"/>.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="exceptionTypes"/> is <see langword="null"/>.</exception>
        public static ExceptionClassifier Handle(params Type[] exceptionTypes)
        {
            ArgumentNullException.ThrowIfNull(exceptionTypes);
            return (exception, _) => exceptionTypes.Any(type => type.IsInstanceOfType(exception));
        }

        /// <summary>
        /// Creates a classifier that handles everything except the listed exception types.
        /// </summary>
        /// <param name="exceptionTypes">The exception types that are bugs rather than failed calls.</param>
        /// <returns>
        /// A classifier that returns <see langword="false"/> when the thrown exception is an
        /// instance of one of <paramref name="exceptionTypes"/>, and <see langword="true"/>
        /// otherwise.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="exceptionTypes"/> is <see langword="null"/>.</exception>
        public static ExceptionClassifier Skip(params Type[] exceptionTypes)
        {
            ArgumentNullException.ThrowIfNull(exceptionTypes);
            return (exception, _) => exceptionTypes.All(type => !type.IsInstanceOfType(exception));
        }
    }
}
