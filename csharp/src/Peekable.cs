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
using System.Collections;
using System.Collections.Generic;

using JetBrains.Annotations;

namespace ArmoniK.Utils;

/// <summary>
///   Enumerable over a single enumeration of a source, that can peek at upcoming elements without consuming them.
/// </summary>
/// <remarks>
///   <para>
///     The source is enumerated once: its enumerator is obtained at construction, and elements are read on demand,
///     by peeks and enumerations.
///     Peeked elements are buffered until they are consumed.
///   </para>
///   <para>
///     As the enumerator of the source is obtained at construction, the source should not be modified afterwards:
///     changes made to a collection after the construction are handled by its enumerator, which may throw (e.g.
///     <see cref="List{T}" /> throws <see cref="InvalidOperationException" /> as the collection was modified) or
///     ignore them.
///   </para>
///   <para>
///     An error of the source is thrown by the peek or enumeration step that reads it.
///     The source is not enumerated past an error: the elements buffered before it remain available, but the next
///     reads go to the enumerator of the source that failed, which usually reports the end of the sequence (as
///     iterators do). The following elements are then lost.
///   </para>
///   <para>
///     Elements are consumed by enumerating the <see cref="Peekable{T}" />. All its enumerators share the same position:
///     a partial enumeration (e.g. <c>First()</c>, <c>Take(n)</c>, or <c>break</c> in a <c>foreach</c>) leaves the
///     remaining elements available, and the next enumeration resumes from there.
///   </para>
///   <para>
///     The <see cref="Peekable{T}" /> owns the source: disposing it releases the source, whereas disposing its
///     enumerators does not. The source is also released as soon as it is exhausted.
///     Once disposed, any operation throws <see cref="ObjectDisposedException" />.
///   </para>
///   <para>
///     This class is not thread-safe.
///   </para>
/// </remarks>
/// <typeparam name="T">Type of the elements</typeparam>
[PublicAPI]
public sealed class Peekable<T> : IEnumerable<T>, IDisposable
{
  private Queue<T>?       buffer_ = new(); // null once disposed
  private IEnumerator<T>? enumerator_;     // null once the source is exhausted or released

  /// <summary>
  ///   Create a peekable over <paramref name="source" />.
  /// </summary>
  /// <param name="source">Elements to enumerate, <c>null</c> is treated as empty</param>
  public Peekable(IEnumerable<T>? source)
    => enumerator_ = source?.GetEnumerator();

  // Peeked elements, null once disposed
  private Queue<T> Buffer
    => buffer_ ?? throw new ObjectDisposedException(nameof(Peekable<>));

  /// <summary>
  ///   Release the source and the buffered elements.
  /// </summary>
  public void Dispose()
  {
    if (buffer_ is null)
    {
      return;
    }

    buffer_ = null;

    var enumerator = enumerator_;
    enumerator_ = null;
    enumerator?.Dispose();
  }

  /// <inheritdoc cref="GetEnumerator" />
  IEnumerator<T> IEnumerable<T>.GetEnumerator()
    => GetEnumerator();

  /// <inheritdoc cref="GetEnumerator" />
  IEnumerator IEnumerable.GetEnumerator()
    => GetEnumerator();

  /// <summary>
  ///   Get an enumerator that consumes the remaining elements.
  /// </summary>
  /// <remarks>
  ///   The enumerator shares its position with this <see cref="Peekable{T}" /> and all its other enumerators.
  ///   Disposing it does not release the source.
  /// </remarks>
  /// <returns>A peekable enumerator over the remaining elements</returns>
  public PeekableEnumerator<T> GetEnumerator()
    => new(this);

  /// <summary>
  ///   Get the next element without consuming it.
  /// </summary>
  /// <returns>The next element</returns>
  /// <exception cref="InvalidOperationException">There are no more elements</exception>
  /// <exception cref="ObjectDisposedException">The source has been released by a call to Dispose</exception>
  public T Peek()
    => TryPeek(out var value)
         ? value
         : throw new InvalidOperationException("There are no more elements to peek");

  /// <summary>
  ///   Get up to <paramref name="count" /> next elements without consuming them.
  /// </summary>
  /// <param name="count">Maximum number of elements to peek</param>
  /// <returns>
  ///   The next elements. If there are less than <paramref name="count" /> remaining elements, all of them are returned.
  /// </returns>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="count" /> is negative</exception>
  /// <exception cref="ObjectDisposedException">The source has been released by a call to Dispose</exception>
  public T[] Peek(int count)
  {
    if (count < 0)
    {
      throw new ArgumentOutOfRangeException(nameof(count),
                                            count,
                                            "Cannot peek a negative number of elements");
    }

    var n = Fill(count);
    return CopyFirst(Buffer,
                     n);
  }

  /// <summary>
  ///   Try to get the next element without consuming it.
  /// </summary>
  /// <param name="value">The next element if there is one, <c>default</c> otherwise</param>
  /// <returns>Whether there is a next element</returns>
  /// <exception cref="ObjectDisposedException">The source has been released by a call to Dispose</exception>
  public bool TryPeek(out T value)
    => TryFirst(false,
                out value);

  // Consume the next element, used by the enumerators
  internal bool TryTake(out T value)
    => TryFirst(true,
                out value);

  // Get the next element, and consume it if consume is true
  private bool TryFirst(bool  consume,
                        out T value)
  {
    if (Fill(1) == 0)
    {
      value = default!;
      return false;
    }

    value = consume
              ? Buffer.Dequeue()
              : Buffer.Peek();
    return true;
  }

  // Buffer elements until there are at least count of them or the source is exhausted.
  // Returns the number of buffered elements, capped to count.
  private int Fill(int count)
  {
    var buffer = Buffer;
    while (buffer.Count < count && TryMoveNext(out var value))
    {
      buffer.Enqueue(value);
    }

    return Math.Min(buffer.Count,
                    count);
  }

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

  private bool TryMoveNext(out T value)
  {
    if (enumerator_ is null)
    {
      value = default!;
      return false;
    }

    if (enumerator_.MoveNext())
    {
      value = enumerator_.Current;
      return true;
    }

    // Release the source as soon as it is exhausted
    var enumerator = enumerator_;
    enumerator_ = null;
    enumerator.Dispose();

    value = default!;
    return false;
  }
}

/// <summary>
///   Enumerator that can peek at upcoming elements without consuming them.
/// </summary>
/// <remarks>
///   <para>
///     Peeked elements are buffered and returned by subsequent calls to <see cref="MoveNext" />.
///     Peeking is relative to the current position: before the first <see cref="MoveNext" />, <see cref="Peek()" />
///     returns the first element.
///   </para>
///   <para>
///     It is obtained from <see cref="Peekable{T}.GetEnumerator" />, and shares its position with the
///     <see cref="Peekable{T}" /> and all its other enumerators. Disposing it does not release the source.
///   </para>
///   <para>
///     This class is not thread-safe.
///   </para>
/// </remarks>
/// <typeparam name="T">Type of the elements</typeparam>
[PublicAPI]
public sealed class PeekableEnumerator<T> : IEnumerator<T>
{
  private readonly Peekable<T> peekable_;
  private          T           current_ = default!;

  internal PeekableEnumerator(Peekable<T> peekable)
    => peekable_ = peekable;

  /// <inheritdoc />
  public T Current
    => current_;

  /// <inheritdoc />
  object? IEnumerator.Current
    => current_;

  /// <inheritdoc />
  /// <exception cref="ObjectDisposedException">The source has been released by a call to Dispose</exception>
  public bool MoveNext()
  {
    if (peekable_.TryTake(out current_))
    {
      return true;
    }

    current_ = default!;
    return false;
  }

  /// <summary>
  ///   Not supported.
  /// </summary>
  /// <exception cref="NotSupportedException">Always thrown</exception>
  public void Reset()
    => throw new NotSupportedException();

  /// <summary>
  ///   Does nothing: the source is owned by the <see cref="Peekable{T}" />.
  /// </summary>
  public void Dispose()
  {
  }

  /// <inheritdoc cref="Peekable{T}.Peek()" />
  public T Peek()
    => peekable_.Peek();

  /// <inheritdoc cref="Peekable{T}.Peek(int)" />
  public T[] Peek(int count)
    => peekable_.Peek(count);

  /// <inheritdoc cref="Peekable{T}.TryPeek(out T)" />
  public bool TryPeek(out T value)
    => peekable_.TryPeek(out value);
}
