using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace Neotales.Docker.Compose
{

    /// <summary>
    /// Merges several asynchronous frame sequences into one, in arrival order, with no scheduler of
    /// its own.
    /// </summary>
    internal static class ComposeStreams
    {

        /// <summary>
        /// Starts every source immediately. Ordered modes buffer each source independently and emit it
        /// in source order. Unordered modes multiplex frames as they arrive.
        /// </summary>
        /// <typeparam name="T">
        /// The element type carried through the merge.
        /// </typeparam>
        /// <param name="sources">
        /// The compose files merged into the document, in the order they are read.
        /// </param>
        /// <param name="preserveSourceOrder">
        /// Keeps the document's own key order instead of the canonical order. Diagnostics still name
        /// the same paths either way.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public static async IAsyncEnumerable<T> MergeAsync<T>(
            IReadOnlyList<Func<CancellationToken, IAsyncEnumerable<T>>> sources,
            bool preserveSourceOrder,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(sources);
            if (sources.Count == 0)
                yield break;

            if (preserveSourceOrder)
            {
                await foreach (T value in MergeInOrderAsync(
                    sources,
                    cancellationToken).ConfigureAwait(false))
                {
                    yield return value;
                }

                yield break;
            }

            await foreach (T value in MergeAsArrivedAsync(
                sources,
                cancellationToken).ConfigureAwait(false))
            {
                yield return value;
            }
        }

        private static async IAsyncEnumerable<T> MergeInOrderAsync<T>(
            IReadOnlyList<Func<CancellationToken, IAsyncEnumerable<T>>> sources,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            using CancellationTokenSource shutdown =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            Channel<T>[] channels = sources
                .Select(static _ => Channel.CreateUnbounded<T>(new UnboundedChannelOptions
                {
                    SingleReader = true,
                    SingleWriter = true,
                }))
                .ToArray();
            Task[] producers = sources
                .Select((source, index) => ProduceInOrderAsync(
                    source,
                    channels[index].Writer,
                    shutdown.Token))
                .ToArray();
            try
            {
                foreach (Channel<T> channel in channels)
                {
                    await foreach (T value in channel.Reader
                        .ReadAllAsync(shutdown.Token)
                        .ConfigureAwait(false))
                    {
                        yield return value;
                    }
                }
            }
            finally
            {
                shutdown.Cancel();
                await Task.WhenAll(producers).ConfigureAwait(false);
            }
        }

        private static async Task ProduceInOrderAsync<T>(
            Func<CancellationToken, IAsyncEnumerable<T>> source,
            ChannelWriter<T> writer,
            CancellationToken cancellationToken)
        {
            try
            {
                await foreach (T value in source(cancellationToken).ConfigureAwait(false))
                {
                    await writer.WriteAsync(value, cancellationToken).ConfigureAwait(false);
                }

                writer.TryComplete();
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                writer.TryComplete();
            }
            catch (Exception exception)
            {
                writer.TryComplete(exception);
            }
        }

        private static async IAsyncEnumerable<T> MergeAsArrivedAsync<T>(
            IReadOnlyList<Func<CancellationToken, IAsyncEnumerable<T>>> sources,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            using CancellationTokenSource shutdown =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            Channel<T> channel = Channel.CreateUnbounded<T>(new UnboundedChannelOptions
            {
                SingleReader = true,
                SingleWriter = false,
            });
            Task[] producers = sources
                .Select(source => ProduceAsArrivedAsync(
                    source,
                    channel.Writer,
                    shutdown.Token))
                .ToArray();
            Task completion = CompleteWhenFinishedAsync(producers, channel.Writer);
            try
            {
                await foreach (T value in channel.Reader
                    .ReadAllAsync(shutdown.Token)
                    .ConfigureAwait(false))
                {
                    yield return value;
                }
            }
            finally
            {
                shutdown.Cancel();
                await Task.WhenAll([completion, .. producers]).ConfigureAwait(false);
            }
        }

        private static async Task ProduceAsArrivedAsync<T>(
            Func<CancellationToken, IAsyncEnumerable<T>> source,
            ChannelWriter<T> writer,
            CancellationToken cancellationToken)
        {
            try
            {
                await foreach (T value in source(cancellationToken).ConfigureAwait(false))
                    await writer.WriteAsync(value, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
            catch (Exception exception)
            {
                writer.TryComplete(exception);
            }
        }

        private static async Task CompleteWhenFinishedAsync<T>(
            IEnumerable<Task> producers,
            ChannelWriter<T> writer)
        {
            await Task.WhenAll(producers).ConfigureAwait(false);
            writer.TryComplete();
        }
    }
}
