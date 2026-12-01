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
using System.Threading.Tasks;

using JetBrains.Annotations;

namespace ArmoniK.Utils;

/// <summary>
///   Async enumerable over a single enumeration of a source, that can peek at upcoming elements without consuming them.
/// </summary>
/// <remarks>
///   <para>
///     The source is enumerated at most once, lazily, on the first peek or enumeration.
///     Peeked elements are buffered until they are consumed.
///   </para>
///   <para>
///     Elements are consumed by enumerating the <see cref="AsyncPeekable{T}" />. All its enumerators share the same
///     position: a partial enumeration (e.g. <c>FirstAsync()</c>, <c>Take(n)</c>, or <c>break</c> in an
///     <c>await foreach</c>) leaves the remaining elements available, and the next enumeration resumes from there.
///   </para>
///   <para>
///     The <see cref="AsyncPeekable{T}" /> owns the source: disposing it releases the source, whereas disposing its
///     enumerators does not. The source is also released as soon as it is exhausted.
///     Once disposed, any operation fails with <see cref="ObjectDisposedException" />.
///   </para>
///   <para>
///     Errors are always reported through the returned tasks, never thrown by the calls themselves.
///     Operations complete synchronously when the source does.
///   </para>
///   <para>
///     This class is not thread-safe: there must be at most one pending operation at a time
///     (peek, enumeration step or disposal), across the <see cref="AsyncPeekable{T}" /> and all its enumerators.
///   </para>
/// </remarks>
/// <typeparam name="T">Type of the elements</typeparam>
[PublicAPI]
public sealed class AsyncPeekable<T> : IAsyncEnumerable<T>, IAsyncDisposable
{
  private readonly AsyncPeekBuffer<T> buffer_;

  /// <summary>
  ///   Create a peekable over <paramref name="source" />.
  /// </summary>
  /// <param name="source">Elements to enumerate, <c>null</c> is treated as empty</param>
  /// <param name="cancellationToken">Token given to the enumerator of <paramref name="source" /></param>
  public AsyncPeekable(IAsyncEnumerable<T>? source,
                       CancellationToken    cancellationToken = default)
    => buffer_ = new AsyncPeekBuffer<T>(source,
                                        null,
                                        cancellationToken);

  /// <summary>
  ///   Release the source and the buffered elements.
  /// </summary>
  public ValueTask DisposeAsync()
    => buffer_.DisposeAsync();

  /// <inheritdoc cref="GetAsyncEnumerator" />
  IAsyncEnumerator<T> IAsyncEnumerable<T>.GetAsyncEnumerator(CancellationToken cancellationToken)
    => GetAsyncEnumerator(cancellationToken);

  /// <summary>
  ///   Get an enumerator that consumes the remaining elements.
  /// </summary>
  /// <remarks>
  ///   The enumerator shares its position with this <see cref="AsyncPeekable{T}" /> and all its other enumerators.
  ///   Disposing it does not release the source.
  /// </remarks>
  /// <param name="cancellationToken">
  ///   Token checked before each step of this enumeration. Its cancellation stops this enumeration only: it is not
  ///   given to the source, which only observes the token given at construction.
  /// </param>
  /// <returns>A peekable enumerator over the remaining elements</returns>
  public AsyncPeekableEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default)
    => new(buffer_,
           false,
           cancellationToken);

  /// <inheritdoc cref="AsyncPeekableEnumerator{T}.PeekAsync()" />
  public ValueTask<T> PeekAsync()
    => buffer_.PeekAsync();

  /// <inheritdoc cref="AsyncPeekableEnumerator{T}.PeekAsync(int)" />
  public ValueTask<T[]> PeekAsync(int count)
    => buffer_.PeekAsync(count);

  /// <inheritdoc cref="AsyncPeekableEnumerator{T}.TryPeekAsync()" />
  public ValueTask<(bool Success, T Value)> TryPeekAsync()
    => buffer_.TryPeekAsync();
}

/// <summary>
///   Async enumerator that can peek at upcoming elements without consuming them.
/// </summary>
/// <remarks>
///   <para>
///     Peeked elements are buffered and returned by subsequent calls to <see cref="MoveNextAsync" />.
///     Peeking is relative to the current position: before the first <see cref="MoveNextAsync" />,
///     <see cref="PeekAsync()" /> returns the first element.
///   </para>
///   <para>
///     An enumerator obtained from <see cref="AsyncPeekable{T}.GetAsyncEnumerator" /> shares its position with the
///     <see cref="AsyncPeekable{T}" />, and disposing it does not release the source.
///     An enumerator created from an <see cref="IAsyncEnumerator{T}" /> owns it, and disposing it releases it.
///   </para>
///   <para>
///     Errors are always reported through the returned tasks, never thrown by the calls themselves.
///     Operations complete synchronously when the source does.
///   </para>
///   <para>
///     This class is not thread-safe: there must be at most one pending operation at a time.
///   </para>
/// </remarks>
/// <typeparam name="T">Type of the elements</typeparam>
[PublicAPI]
public sealed class AsyncPeekableEnumerator<T> : IAsyncEnumerator<T>
{
  private readonly AsyncPeekBuffer<T> buffer_;
  private readonly CancellationToken  cancellationToken_;
  private readonly bool               ownsBuffer_;

  /// <summary>
  ///   Create a peekable enumerator over the remaining elements of <paramref name="enumerator" />.
  /// </summary>
  /// <param name="enumerator">Enumerator to wrap, it is disposed when this enumerator is disposed</param>
  public AsyncPeekableEnumerator(IAsyncEnumerator<T> enumerator)
    : this(new AsyncPeekBuffer<T>(null,
                                  enumerator ?? throw new ArgumentNullException(nameof(enumerator)),
                                  CancellationToken.None),
           true,
           CancellationToken.None)
  {
  }

  internal AsyncPeekableEnumerator(AsyncPeekBuffer<T> buffer,
                                   bool               ownsBuffer,
                                   CancellationToken  cancellationToken)
  {
    buffer_            = buffer;
    ownsBuffer_        = ownsBuffer;
    cancellationToken_ = cancellationToken;
  }

  /// <inheritdoc />
  public T Current { get; private set; } = default!;

  /// <inheritdoc />
  public ValueTask<bool> MoveNextAsync()
  {
    if (cancellationToken_.IsCancellationRequested)
    {
      return ValueTaskExt.FromCanceled<bool>(cancellationToken_);
    }

    // TryTakeAsync never throws: errors are in the returned task, and are propagated by Core
    var take = buffer_.TryTakeAsync();
    return take.IsCompletedSuccessfully
             ? new ValueTask<bool>(SetCurrent(take.Result))
             : Core(take);

    async ValueTask<bool> Core(ValueTask<(bool Success, T Value)> pending)
      => SetCurrent(await pending.ConfigureAwait(false));
  }

  /// <summary>
  ///   Release the source, if this enumerator owns it.
  /// </summary>
  public ValueTask DisposeAsync()
    => ownsBuffer_
         ? buffer_.DisposeAsync()
         : new ValueTask();

  /// <summary>
  ///   Get the next element without consuming it.
  /// </summary>
  /// <returns>The next element</returns>
  /// <exception cref="InvalidOperationException">There are no more elements</exception>
  /// <exception cref="ObjectDisposedException">The source has been released by a call to DisposeAsync</exception>
  public ValueTask<T> PeekAsync()
    => buffer_.PeekAsync();

  /// <summary>
  ///   Get up to <paramref name="count" /> next elements without consuming them.
  /// </summary>
  /// <param name="count">Maximum number of elements to peek</param>
  /// <returns>
  ///   The next elements. If there are less than <paramref name="count" /> remaining elements, all of them are returned.
  /// </returns>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="count" /> is negative</exception>
  /// <exception cref="ObjectDisposedException">The source has been released by a call to DisposeAsync</exception>
  public ValueTask<T[]> PeekAsync(int count)
    => buffer_.PeekAsync(count);

  /// <summary>
  ///   Try to get the next element without consuming it.
  /// </summary>
  /// <returns>
  ///   Whether there is a next element, and the next element if there is one (<c>default</c> otherwise)
  /// </returns>
  /// <exception cref="ObjectDisposedException">The source has been released by a call to DisposeAsync</exception>
  public ValueTask<(bool Success, T Value)> TryPeekAsync()
    => buffer_.TryPeekAsync();

  private bool SetCurrent((bool Success, T Value) taken)
  {
    Current = taken.Value;
    return taken.Success;
  }
}

/// <summary>
///   Lookahead buffer over a single async enumeration, shared by an <see cref="AsyncPeekable{T}" /> and its enumerators.
/// </summary>
/// <remarks>
///   The non-private methods never throw: errors are reported through the returned tasks.
/// </remarks>
internal sealed class AsyncPeekBuffer<T> : IAsyncDisposable
{
  private readonly Queue<T>             buffer_ = new();
  private readonly CancellationToken    cancellationToken_;
  private          bool                 completed_;
  private          bool                 disposed_;
  private          IAsyncEnumerator<T>? enumerator_;
  private          IAsyncEnumerable<T>? source_;

  public AsyncPeekBuffer(IAsyncEnumerable<T>? source,
                         IAsyncEnumerator<T>? enumerator,
                         CancellationToken    cancellationToken)
  {
    source_            = source;
    enumerator_        = enumerator;
    cancellationToken_ = cancellationToken;
    completed_         = source is null && enumerator is null;
  }

  public ValueTask DisposeAsync()
  {
    if (disposed_)
    {
      return new ValueTask();
    }

    disposed_  = true;
    completed_ = true;
    source_    = null;
    buffer_.Clear();

    var enumerator = enumerator_;
    enumerator_ = null;

    try
    {
      return enumerator?.DisposeAsync() ?? new ValueTask();
    }
    catch (Exception ex)
    {
      return new ValueTask(FailedTask<object?>(ex));
    }
  }

  public ValueTask<T> PeekAsync()
  {
    try
    {
      var fill = FillAsync(1);
      return fill.TryGetSync(out var n)
               ? new ValueTask<T>(PeekFirst(n))
               : Core(fill);
    }
    catch (Exception ex)
    {
      return new ValueTask<T>(FailedTask<T>(ex));
    }

    async ValueTask<T> Core(ValueTask<int> pending)
      => PeekFirst(await pending.ConfigureAwait(false));
  }

  public ValueTask<T[]> PeekAsync(int count)
  {
    try
    {
      if (count < 0)
      {
        throw new ArgumentOutOfRangeException(nameof(count),
                                              count,
                                              "Cannot peek a negative number of elements");
      }

      var fill = FillAsync(count);
      return fill.TryGetSync(out var n)
               ? new ValueTask<T[]>(PeekMany(n))
               : Core(fill);
    }
    catch (Exception ex)
    {
      return new ValueTask<T[]>(FailedTask<T[]>(ex));
    }

    async ValueTask<T[]> Core(ValueTask<int> pending)
      => PeekMany(await pending.ConfigureAwait(false));
  }

  public ValueTask<(bool Success, T Value)> TryPeekAsync()
  {
    try
    {
      var fill = FillAsync(1);
      return fill.TryGetSync(out var n)
               ? new ValueTask<(bool Success, T Value)>(TryPeekFirst(n))
               : Core(fill);
    }
    catch (Exception ex)
    {
      return new ValueTask<(bool Success, T Value)>(FailedTask<(bool Success, T Value)>(ex));
    }

    async ValueTask<(bool Success, T Value)> Core(ValueTask<int> pending)
      => TryPeekFirst(await pending.ConfigureAwait(false));
  }

  // Consume the next element
  public ValueTask<(bool Success, T Value)> TryTakeAsync()
  {
    try
    {
      ThrowIfDisposed();

      if (buffer_.Count > 0)
      {
        return new ValueTask<(bool Success, T Value)>((true, buffer_.Dequeue()));
      }

      // Nothing has been peeked, read directly from the source without buffering
      var moveNext = MoveSourceAsync();
      return moveNext.TryGetSync(out var hasNext)
               ? new ValueTask<(bool Success, T Value)>(Taken(hasNext))
               : Core(moveNext);
    }
    catch (Exception ex)
    {
      return new ValueTask<(bool Success, T Value)>(FailedTask<(bool Success, T Value)>(ex));
    }

    async ValueTask<(bool Success, T Value)> Core(ValueTask<bool> pending)
      => Taken(await pending.ConfigureAwait(false));
  }

  // Wrap an exception thrown synchronously into a failed task, as an async method would do:
  // an OperationCanceledException gives a cancelled task, any other exception a faulted one.
  // Unlike Task.FromCanceled, TrySetCanceled does not require the token to be cancelled.
  private static Task<TResult> FailedTask<TResult>(Exception exception)
  {
    if (exception is OperationCanceledException canceled)
    {
      var tcs = new TaskCompletionSource<TResult>();
      tcs.TrySetCanceled(canceled.CancellationToken);
      return tcs.Task;
    }

    return Task.FromException<TResult>(exception);
  }

  private (bool Success, T Value) Taken(bool hasNext)
    => hasNext
         ? (true, enumerator_!.Current)
         : (false, default!);

  private T PeekFirst(int buffered)
    => buffered > 0
         ? buffer_.Peek()
         : throw new InvalidOperationException("There are no more elements to peek");

  private T[] PeekMany(int buffered)
    => buffer_.Take(buffered)
              .ToArray();

  private (bool Success, T Value) TryPeekFirst(int buffered)
    => buffered > 0
         ? (true, buffer_.Peek())
         : (false, default!);

  // Buffer elements until there are at least count of them or the source is exhausted.
  // Returns the number of buffered elements, capped to count.
  private ValueTask<int> FillAsync(int count)
  {
    ThrowIfDisposed();

    while (buffer_.Count < count)
    {
      var moveNext = MoveSourceAsync();
      if (!moveNext.TryGetSync(out var hasNext))
      {
        return Core(moveNext);
      }

      if (!hasNext)
      {
        break;
      }

      buffer_.Enqueue(enumerator_!.Current);
    }

    return new ValueTask<int>(Math.Min(buffer_.Count,
                                       count));

    async ValueTask<int> Core(ValueTask<bool> pending)
    {
      while (await pending.ConfigureAwait(false))
      {
        buffer_.Enqueue(enumerator_!.Current);
        if (buffer_.Count >= count)
        {
          break;
        }

        pending = MoveSourceAsync();
      }

      return Math.Min(buffer_.Count,
                      count);
    }
  }

  // Advance the source. When it returns true, the new element is enumerator_.Current.
  private ValueTask<bool> MoveSourceAsync()
  {
    if (completed_)
    {
      return new ValueTask<bool>(false);
    }

    if (enumerator_ is null)
    {
      enumerator_ = source_!.GetAsyncEnumerator(cancellationToken_);
      source_     = null;
    }

    var moveNext = enumerator_.MoveNextAsync();
    if (moveNext.TryGetSync(out var hasNext))
    {
      return hasNext
               ? new ValueTask<bool>(true)
               : ReleaseSourceAsync();
    }

    return Core(moveNext);

    async ValueTask<bool> Core(ValueTask<bool> pending)
    {
      if (await pending.ConfigureAwait(false))
      {
        return true;
      }

      return await ReleaseSourceAsync()
               .ConfigureAwait(false);
    }
  }

  // Release the source as soon as it is exhausted. Always returns false.
  private ValueTask<bool> ReleaseSourceAsync()
  {
    completed_ = true;
    var enumerator = enumerator_!;
    enumerator_ = null;

    var dispose = enumerator.DisposeAsync();
    return dispose.TryGetSync()
             ? new ValueTask<bool>(false)
             : Core(dispose);

    static async ValueTask<bool> Core(ValueTask pending)
    {
      await pending.ConfigureAwait(false);
      return false;
    }
  }

  private void ThrowIfDisposed()
  {
    if (disposed_)
    {
      throw new ObjectDisposedException(nameof(AsyncPeekable<>));
    }
  }
}
