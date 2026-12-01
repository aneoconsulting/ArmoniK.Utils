// This file is part of the ArmoniK project
// 
// Copyright (C) ANEO, 2022-2026. All rights reserved.
// 
// Licensed under the Apache License, Version 2.0 (the "License")
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
// 
//     http://www.apache.org/licenses/LICENSE-2.0
// 
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

using JetBrains.Annotations;

namespace ArmoniK.Utils;

/// <summary>
///   Extension class for <see cref="IEnumerable{T}" />
/// </summary>
public static class EnumerableExt
{
  /// <summary>
  ///   Convert an enumerable into a list, if it is not already a list
  ///   Beware that the return list may or may not be a reference to the input enumerable
  /// </summary>
  /// <param name="enumerable">The enumerable to convert into a list</param>
  /// <typeparam name="T">Type of the elements</typeparam>
  /// <returns>A list containing the same elements as the input enumerable</returns>
  [PublicAPI]
  public static IList<T> AsIList<T>(this IEnumerable<T>? enumerable)
  {
    if (enumerable is null)
    {
      return Array.Empty<T>();
    }

    return enumerable as IList<T> ?? enumerable.ToList();
  }

  /// <summary>
  ///   Convert an enumerable into a collection, if it is not already a collection
  ///   Beware that the return collection may or may not be a reference to the input enumerable
  /// </summary>
  /// <param name="enumerable">The enumerable to convert into a collection</param>
  /// <typeparam name="T">Type of the elements</typeparam>
  /// <returns>A collection containing the same elements as the input enumerable</returns>
  [PublicAPI]
  public static ICollection<T> AsICollection<T>(this IEnumerable<T>? enumerable)
  {
    if (enumerable is null)
    {
      return Array.Empty<T>();
    }

    return enumerable as ICollection<T> ?? enumerable.ToList();
  }

  /// <summary>
  ///   Split the elements of a sequence into chunks of size at most <paramref name="size" />.
  /// </summary>
  /// <remarks>
  ///   Every chunk except the last will be of size <paramref name="size" />.
  ///   The last chunk will contain the remaining elements and may be of a smaller size.
  /// </remarks>
  /// <param name="source">
  ///   An <see cref="IEnumerable{T}" /> whose elements to chunk.
  /// </param>
  /// <param name="size">
  ///   Maximum size of each chunk.
  /// </param>
  /// <typeparam name="TSource">
  ///   The type of the elements of source.
  /// </typeparam>
  /// <returns>
  ///   An <see cref="IEnumerable{T}" /> that contains the elements the input sequence split into chunks of size
  ///   <paramref name="size" />.
  /// </returns>
  /// <exception cref="ArgumentOutOfRangeException">
  ///   <paramref name="size" /> is below 1.
  /// </exception>
  [PublicAPI]
  public static IEnumerable<TSource[]> ToChunks<TSource>(this IEnumerable<TSource>? source,
                                                         int                        size)
  {
    if (size < 1)
    {
      throw new ArgumentOutOfRangeException(nameof(size));
    }

    if (source is null)
    {
      return Enumerable.Empty<TSource[]>();
    }

    return Chunk.Iterator(source,
                          size);
  }

  /// <inheritdoc cref="ToChunksAsync{TSource}(IAsyncEnumerable{TSource}?, int, TimeSpan?, ChunkFlusher?, CancellationToken)" />
  [PublicAPI]
  public static IAsyncEnumerable<TSource[]> ToChunksAsync<TSource>(this IAsyncEnumerable<TSource>? source,
                                                                   int                             size,
                                                                   TimeSpan                        maxDelay,
                                                                   CancellationToken               cancellationToken = default)
    => source.ToChunksAsync(size,
                            maxDelay,
                            null,
                            cancellationToken);

  /// <summary>
  ///   Split the elements of a sequence into chunks of size at most <paramref name="size" />.
  /// </summary>
  /// <remarks>
  ///   Every chunk will be of size <paramref name="size" />, except the last one and the ones yielded early because of
  ///   <paramref name="maxDelay" /> or <paramref name="flusher" />.
  ///   If the source throws, the elements already read are yielded before the exception is rethrown.
  ///   If the enumeration stops while the source is fetching, the fetch is cancelled and awaited before disposing the
  ///   source: the source should honor its cancellation token.
  /// </remarks>
  /// <param name="source">
  ///   An <see cref="IAsyncEnumerable{T}" /> whose elements to chunk.
  /// </param>
  /// <param name="size">
  ///   Maximum size of each chunk.
  /// </param>
  /// <param name="maxDelay">
  ///   Maximum delay between the reading of a value and the yielding of the chunk containing this value.
  ///   No timeout if null or infinite.
  /// </param>
  /// <param name="flusher">
  ///   Trigger to yield the buffered elements early.
  /// </param>
  /// <param name="cancellationToken">
  ///   Cancellation token used for stopping the enumeration.
  /// </param>
  /// <typeparam name="TSource">
  ///   The type of the elements of source.
  /// </typeparam>
  /// <returns>
  ///   An <see cref="IAsyncEnumerable{T}" /> that contains the elements the input sequence split into chunks of size
  ///   <paramref name="size" />.
  /// </returns>
  /// <exception cref="ArgumentOutOfRangeException">
  ///   <paramref name="size" /> is below 1, or <paramref name="maxDelay" /> is negative or too large.
  /// </exception>
  [PublicAPI]
  public static IAsyncEnumerable<TSource[]> ToChunksAsync<TSource>(this IAsyncEnumerable<TSource>? source,
                                                                   int                             size,
                                                                   TimeSpan?                       maxDelay          = null,
                                                                   ChunkFlusher?                   flusher           = null,
                                                                   CancellationToken               cancellationToken = default)
  {
    if (size < 1)
    {
      throw new ArgumentOutOfRangeException(nameof(size));
    }

    var delay = Chunk.ValidateMaxDelay(maxDelay);

    if (source is null)
    {
      return AsyncEnumerable.Empty<TSource[]>();
    }

    return Chunk.IteratorAsync(source,
                               size,
                               delay,
                               flusher,
                               cancellationToken);
  }

  /// <summary>
  ///   Rechunk a sequence of memory chunks into chunks of size between <paramref name="chunkMinSize" /> and
  ///   <paramref name="chunkMaxSize" />.
  /// </summary>
  /// <remarks>
  ///   <para>
  ///     Input chunks are merged until they reach <paramref name="chunkMinSize" />, and split when they exceed
  ///     <paramref name="chunkMaxSize" />. Every chunk is within bounds, except the last one and the ones yielded
  ///     early because of <paramref name="maxDelay" /> or <paramref name="flusher" />.
  ///   </para>
  ///   <para>
  ///     Only the elements that need to be merged are copied: a yielded chunk either references the memory of the
  ///     source, or an array owned by the caller. The source can reuse the memory of a chunk once the next one is
  ///     requested.
  ///   </para>
  ///   <para>
  ///     If the source throws, the elements already read are yielded before the exception is rethrown.
  ///   </para>
  ///   <para>
  ///     If the enumeration stops while the source is fetching, the fetch is cancelled and awaited before disposing
  ///     the source: the source should honor its cancellation token.
  ///   </para>
  /// </remarks>
  /// <param name="source">
  ///   An <see cref="IAsyncEnumerable{T}" /> whose chunks to rechunk.
  /// </param>
  /// <param name="chunkMinSize">
  ///   Minimum size of each chunk.
  /// </param>
  /// <param name="chunkMaxSize">
  ///   Maximum size of each chunk.
  /// </param>
  /// <param name="maxDelay">
  ///   Maximum delay between the reading of a value and the yielding of the chunk containing this value.
  ///   No timeout if null or infinite.
  /// </param>
  /// <param name="flusher">
  ///   Trigger to yield the buffered elements early.
  /// </param>
  /// <typeparam name="T">
  ///   The type of the elements of the chunks.
  /// </typeparam>
  /// <returns>
  ///   An <see cref="IAsyncEnumerable{T}" /> that contains the elements of the input sequence, rechunked.
  /// </returns>
  /// <exception cref="ArgumentOutOfRangeException">
  ///   <paramref name="chunkMinSize" /> is below 1, <paramref name="chunkMaxSize" /> is below
  ///   <paramref name="chunkMinSize" />, or <paramref name="maxDelay" /> is negative or too large.
  /// </exception>
  [PublicAPI]
  public static IAsyncEnumerable<ReadOnlyMemory<T>> Rechunk<T>(this IAsyncEnumerable<ReadOnlyMemory<T>>? source,
                                                               int                                       chunkMinSize,
                                                               int                                       chunkMaxSize,
                                                               TimeSpan?                                 maxDelay = null,
                                                               ChunkFlusher?                             flusher  = null)
  {
    if (chunkMinSize < 1)
    {
      throw new ArgumentOutOfRangeException(nameof(chunkMinSize));
    }

    if (chunkMaxSize < chunkMinSize)
    {
      throw new ArgumentOutOfRangeException(nameof(chunkMaxSize));
    }

    var delay = Chunk.ValidateMaxDelay(maxDelay);

    if (source is null)
    {
      return AsyncEnumerable.Empty<ReadOnlyMemory<T>>();
    }

    return Chunk.RechunkIteratorAsync<ReadOnlyMemory<T>, T, ReadOnlyMemory<T>, Chunk.MemoryAdapter<T>>(source,
                                                                                                       default,
                                                                                                       chunkMinSize,
                                                                                                       chunkMaxSize,
                                                                                                       delay,
                                                                                                       flusher);
  }

  /// <summary>
  ///   Converts an <see cref="IAsyncEnumerable{T}" /> instance into an <see cref="IEnumerable{T}" /> that enumerates
  ///   elements in a blocking manner.
  /// </summary>
  /// <param name="source">The source enumerable being iterated.</param>
  /// <typeparam name="T">The type of the objects being iterated.</typeparam>
  /// <returns>
  ///   An <see cref="IAsyncEnumerable{T}" /> instance that enumerates the source <see cref="IAsyncEnumerable{T}" />
  ///   in a blocking manner.
  /// </returns>
  [PublicAPI]
  public static IEnumerable<T> ToBlocking<T>(this IAsyncEnumerable<T> source)
  {
    var enumerator = source.GetAsyncEnumerator();

    try
    {
      while (enumerator.MoveNextAsync()
                       .WaitSync())
      {
        yield return enumerator.Current;
      }
    }
    finally
    {
      enumerator.DisposeAsync()
                .WaitSync();
    }
  }

  /// <summary>
  ///   Wrap an enumerable so that upcoming elements can be peeked at without being consumed.
  /// </summary>
  /// <remarks>
  ///   The source is enumerated at most once. Enumerating the result consumes the elements, and a partial enumeration
  ///   is resumed by the next one. Disposing the result releases the source. See <see cref="Peekable{T}" /> for details.
  /// </remarks>
  /// <param name="source">Elements to enumerate, <c>null</c> is treated as empty</param>
  /// <typeparam name="T">Type of the elements</typeparam>
  /// <returns>A <see cref="Peekable{T}" /> that must be disposed</returns>
  [PublicAPI]
  public static Peekable<T> AsPeekable<T>(this IEnumerable<T>? source)
    => new(source);

  /// <summary>
  ///   Wrap an enumerator so that upcoming elements can be peeked at without being consumed.
  /// </summary>
  /// <param name="enumerator">Enumerator to wrap, it will be disposed when the result is disposed</param>
  /// <typeparam name="T">Type of the elements</typeparam>
  /// <returns>A <see cref="PeekableEnumerator{T}" /> that must be disposed</returns>
  [PublicAPI]
  public static PeekableEnumerator<T> AsPeekable<T>(this IEnumerator<T> enumerator)
    => new(enumerator);

  /// <summary>
  ///   Wrap an async enumerable so that upcoming elements can be peeked at without being consumed.
  /// </summary>
  /// <remarks>
  ///   The source is enumerated at most once. Enumerating the result consumes the elements, and a partial enumeration
  ///   is resumed by the next one. Disposing the result releases the source. See <see cref="AsyncPeekable{T}" /> for
  ///   details.
  /// </remarks>
  /// <param name="source">Elements to enumerate, <c>null</c> is treated as empty</param>
  /// <param name="cancellationToken">Token given to the underlying enumerator of <paramref name="source" /></param>
  /// <typeparam name="T">Type of the elements</typeparam>
  /// <returns>An <see cref="AsyncPeekable{T}" /> that must be disposed</returns>
  [PublicAPI]
  public static AsyncPeekable<T> AsPeekableAsync<T>(this IAsyncEnumerable<T>? source,
                                                    CancellationToken         cancellationToken = default)
    => new(source,
           cancellationToken);

  /// <summary>
  ///   Wrap an async enumerator so that upcoming elements can be peeked at without being consumed.
  /// </summary>
  /// <param name="enumerator">Enumerator to wrap, it will be disposed when the result is disposed</param>
  /// <typeparam name="T">Type of the elements</typeparam>
  /// <returns>An <see cref="AsyncPeekableEnumerator{T}" /> that must be disposed</returns>
  [PublicAPI]
  public static AsyncPeekableEnumerator<T> AsPeekableAsync<T>(this IAsyncEnumerator<T> enumerator)
    => new(enumerator);
}
