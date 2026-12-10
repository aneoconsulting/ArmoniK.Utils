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
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

using JetBrains.Annotations;

namespace ArmoniK.Utils;

/// <summary>
///   Async enumerable over a single enumeration of a source, that can peek at upcoming elements without consuming them.
/// </summary>
/// <remarks>
///   <para>
///     The source is enumerated once: its enumerator is obtained at construction, and elements are read on demand,
///     by peeks and enumerations.
///     Peeked elements are buffered until they are consumed.
///   </para>
///   <para>
///     As the enumerator of the source is obtained at construction, the source should not be modified afterwards:
///     changes made to an underlying collection after the construction are handled by the enumerator of the source,
///     which may fail or ignore them.
///   </para>
///   <para>
///     An error of the source, including its cancellation, does not prevent peeking at the elements read before it:
///     <see cref="PeekAsync(int)" /> returns them, possibly fewer than requested, or none, without failing.
///     The error is reported by the reads past these elements: <see cref="PeekAsync()" /> and
///     <see cref="TryPeekAsync" /> fail with it every time, whereas the first enumeration step past them fails with it,
///     and the next ones report the end of the sequence, as async iterators do.
///     The source is not read after an error, and is released by <see cref="DisposeAsync" />.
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
///     Errors of the operations are always reported through the returned tasks, never thrown by the calls
///     themselves. Only the construction may throw, if the source fails to provide its enumerator.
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
  private Queue<T>?              buffer_ = new(); // null once disposed
  private IAsyncEnumerator<T>?   enumerator_;     // null once the source is exhausted or released
  private ExceptionDispatchInfo? error_;          // error of the source, until reported by an enumeration step
  private bool                   failed_;         // whether the source failed, in which case it is not read anymore

  /// <summary>
  ///   Create a peekable over <paramref name="source" />.
  /// </summary>
  /// <param name="source">Elements to enumerate, <c>null</c> is treated as empty</param>
  /// <param name="cancellationToken">
  ///   Token given to the enumerator of <paramref name="source" />. It is the only token that can cancel a read pending
  ///   on the source.
  /// </param>
  public AsyncPeekable(IAsyncEnumerable<T>? source,
                       CancellationToken    cancellationToken = default)
    => enumerator_ = source?.GetAsyncEnumerator(cancellationToken);

  // Peeked elements, null once disposed
  private Queue<T> Buffer
    => buffer_ ?? throw new ObjectDisposedException(nameof(AsyncPeekable<>));

  /// <summary>
  ///   Release the source and the buffered elements.
  /// </summary>
  public ValueTask DisposeAsync()
  {
    if (buffer_ is null)
    {
      return new ValueTask();
    }

    buffer_ = null;
    error_  = null;

    var enumerator = enumerator_;
    enumerator_ = null;

    try
    {
      return enumerator?.DisposeAsync() ?? new ValueTask();
    }
    catch (OperationCanceledException ex)
    {
      return ValueTaskExt.FromCanceled(ex);
    }
    catch (Exception ex)
    {
      return ValueTaskExt.FromException(ex);
    }
  }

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
  ///   given to the source, which only observes the token given at construction. As a consequence, it does not interrupt
  ///   a read pending on the source: its cancellation is only observed at the next step.
  /// </param>
  /// <returns>A peekable enumerator over the remaining elements</returns>
  public AsyncPeekableEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default)
    => new(this,
           cancellationToken);

  /// <summary>
  ///   Get the next element without consuming it.
  /// </summary>
  /// <returns>The next element</returns>
  /// <exception cref="InvalidOperationException">There are no more elements</exception>
  /// <exception cref="ObjectDisposedException">The source has been released by a call to DisposeAsync</exception>
  public ValueTask<T> PeekAsync()
  {
    try
    {
      var fill = FillAsync(1);
      return fill.TryGetSync(out var n)
               ? new ValueTask<T>(PeekFirst(n))
               : Core(fill);
    }
    catch (OperationCanceledException ex)
    {
      return ValueTaskExt.FromCanceled<T>(ex);
    }
    catch (Exception ex)
    {
      return ValueTaskExt.FromException<T>(ex);
    }

    async ValueTask<T> Core(ValueTask<int> pending)
      => PeekFirst(await pending.ConfigureAwait(false));
  }

  /// <summary>
  ///   Get up to <paramref name="count" /> next elements without consuming them.
  /// </summary>
  /// <param name="count">Maximum number of elements to peek</param>
  /// <returns>
  ///   The next elements. If there are less than <paramref name="count" /> remaining elements, all of them are returned.
  ///   If the source fails, the elements read before the error are returned, and the error is reported by the next read
  ///   past them.
  /// </returns>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="count" /> is negative</exception>
  /// <exception cref="ObjectDisposedException">The source has been released by a call to DisposeAsync</exception>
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
    catch (OperationCanceledException ex)
    {
      return ValueTaskExt.FromCanceled<T[]>(ex);
    }
    catch (Exception ex)
    {
      return ValueTaskExt.FromException<T[]>(ex);
    }

    async ValueTask<T[]> Core(ValueTask<int> pending)
      => PeekMany(await pending.ConfigureAwait(false));
  }

  /// <summary>
  ///   Try to get the next element without consuming it.
  /// </summary>
  /// <returns>
  ///   Whether there is a next element, and the next element if there is one (<c>default</c> otherwise)
  /// </returns>
  /// <exception cref="ObjectDisposedException">The source has been released by a call to DisposeAsync</exception>
  public ValueTask<(bool Success, T Value)> TryPeekAsync()
    => TryFirstAsync(false);

  // Consume the next element, used by the enumerators. Never throws: errors are reported through the returned task.
  internal ValueTask<(bool Success, T Value)> TryTakeAsync()
    => TryFirstAsync(true);

  // Get the next element, and consume it if consume is true. Never throws: errors are reported through the returned task.
  private ValueTask<(bool Success, T Value)> TryFirstAsync(bool consume)
  {
    try
    {
      var fill = FillAsync(1);
      return fill.TryGetSync(out var n)
               ? new ValueTask<(bool Success, T Value)>(TryFirst(n,
                                                                 consume))
               : Core(fill,
                      consume);
    }
    catch (OperationCanceledException ex)
    {
      return ValueTaskExt.FromCanceled<(bool Success, T Value)>(ex);
    }
    catch (Exception ex)
    {
      return ValueTaskExt.FromException<(bool Success, T Value)>(ex);
    }

    async ValueTask<(bool Success, T Value)> Core(ValueTask<int> pending,
                                                  bool           consume)
      => TryFirst(await pending.ConfigureAwait(false),
                  consume);
  }

  private T PeekFirst(int buffered)
  {
    if (buffered > 0)
    {
      return Buffer.Peek();
    }

    ThrowSourceError(false);
    throw new InvalidOperationException("There are no more elements to peek");
  }

  private T[] PeekMany(int buffered)
    => CopyFirst(Buffer,
                 buffered);

  // Copy the first count buffered elements with a single exact allocation, as Take(count).ToArray() does not know
  // the count in advance on all frameworks
  private static T[] CopyFirst(Queue<T> buffer,
                               int      count)
  {
    if (count == buffer.Count)
    {
      return buffer.ToArray();
    }

    var result = new T[count];
    var i      = 0;
    foreach (var item in buffer)
    {
      if (i == count)
      {
        break;
      }

      result[i++] = item;
    }

    return result;
  }

  private (bool Success, T Value) TryFirst(int  buffered,
                                           bool consume)
  {
    if (buffered > 0)
    {
      return (true, consume
                      ? Buffer.Dequeue()
                      : Buffer.Peek());
    }

    ThrowSourceError(consume);
    return (false, default!);
  }

  // Throw the error of the source, if any. An enumeration step consumes it: the next ones report the end of the
  // sequence, as async iterators do.
  private void ThrowSourceError(bool consume)
  {
    var error = error_;
    if (consume)
    {
      error_ = null;
    }

    error?.Throw();
  }

  // Record an error of the source, which is not read anymore
  private void RecordSourceError(Exception ex)
  {
    failed_ = true;
    error_  = ExceptionDispatchInfo.Capture(ex);
  }

  // Buffer elements until there are at least count of them, or the source is exhausted or fails.
  // Returns the number of buffered elements, capped to count.
  private ValueTask<int> FillAsync(int count)
  {
    var buffer = Buffer;
    while (buffer.Count < count)
    {
      var moveNext = MoveSourceAsync();
      if (!moveNext.TryGetSync(out var hasNext))
      {
        return Core(moveNext,
                    buffer,
                    count);
      }

      if (!hasNext)
      {
        break;
      }

      buffer.Enqueue(enumerator_!.Current);
    }

    return new ValueTask<int>(Math.Min(buffer.Count,
                                       count));

    // buffer and count are passed explicitly: capturing locals in an async local function would allocate a closure
    // on every call, even when completing synchronously
    async ValueTask<int> Core(ValueTask<bool> pending,
                              Queue<T>        buffer,
                              int             count)
    {
      while (await pending.ConfigureAwait(false))
      {
        buffer.Enqueue(enumerator_!.Current);
        if (buffer.Count >= count)
        {
          break;
        }

        pending = MoveSourceAsync();
      }

      return Math.Min(buffer.Count,
                      count);
    }
  }

  // Advance the source. When it returns true, the new element is enumerator_.Current.
  // Never fails: an error of the source is recorded, and ends the reads.
  private ValueTask<bool> MoveSourceAsync()
  {
    if (enumerator_ is null || failed_)
    {
      return new ValueTask<bool>(false);
    }

    try
    {
      var moveNext = enumerator_.MoveNextAsync();
      if (!moveNext.TryGetSync(out var hasNext))
      {
        return Core(moveNext);
      }

      return hasNext
               ? new ValueTask<bool>(true)
               : ReleaseSourceAsync();
    }
    catch (Exception ex)
    {
      RecordSourceError(ex);
      return new ValueTask<bool>(false);
    }

    async ValueTask<bool> Core(ValueTask<bool> pending)
    {
      try
      {
        if (await pending.ConfigureAwait(false))
        {
          return true;
        }
      }
      catch (Exception ex)
      {
        RecordSourceError(ex);
        return false;
      }

      return await ReleaseSourceAsync()
               .ConfigureAwait(false);
    }
  }

  // Release the source as soon as it is exhausted. Always returns false.
  // Never fails: an error of the disposal is recorded as an error of the source.
  private ValueTask<bool> ReleaseSourceAsync()
  {
    var enumerator = enumerator_!;
    enumerator_ = null;

    try
    {
      var dispose = enumerator.DisposeAsync();
      if (!dispose.TryGetSync())
      {
        return Core(dispose);
      }
    }
    catch (Exception ex)
    {
      RecordSourceError(ex);
    }

    return new ValueTask<bool>(false);

    async ValueTask<bool> Core(ValueTask pending)
    {
      try
      {
        await pending.ConfigureAwait(false);
      }
      catch (Exception ex)
      {
        RecordSourceError(ex);
      }

      return false;
    }
  }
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
///     It is obtained from <see cref="AsyncPeekable{T}.GetAsyncEnumerator" />, and shares its position with the
///     <see cref="AsyncPeekable{T}" /> and all its other enumerators. Disposing it does not release the source.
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
  private readonly CancellationToken cancellationToken_;
  private readonly AsyncPeekable<T>  peekable_;

  internal AsyncPeekableEnumerator(AsyncPeekable<T>  peekable,
                                   CancellationToken cancellationToken)
  {
    peekable_          = peekable;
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
    var take = peekable_.TryTakeAsync();
    return take.IsCompletedSuccessfully
             ? new ValueTask<bool>(SetCurrent(take.Result))
             : Core(take);

    async ValueTask<bool> Core(ValueTask<(bool Success, T Value)> pending)
      => SetCurrent(await pending.ConfigureAwait(false));
  }

  /// <summary>
  ///   Does nothing: the source is owned by the <see cref="AsyncPeekable{T}" />.
  /// </summary>
  public ValueTask DisposeAsync()
    => new();

  /// <inheritdoc cref="AsyncPeekable{T}.PeekAsync()" />
  public ValueTask<T> PeekAsync()
    => peekable_.PeekAsync();

  /// <inheritdoc cref="AsyncPeekable{T}.PeekAsync(int)" />
  public ValueTask<T[]> PeekAsync(int count)
    => peekable_.PeekAsync(count);

  /// <inheritdoc cref="AsyncPeekable{T}.TryPeekAsync()" />
  public ValueTask<(bool Success, T Value)> TryPeekAsync()
    => peekable_.TryPeekAsync();

  private bool SetCurrent((bool Success, T Value) taken)
  {
    Current = taken.Value;
    return taken.Success;
  }
}
