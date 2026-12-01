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
using System.Linq;

using JetBrains.Annotations;

namespace ArmoniK.Utils;

/// <summary>
///   Enumerable over a single enumeration of a source, that can peek at upcoming elements without consuming them.
/// </summary>
/// <remarks>
///   <para>
///     The source is enumerated at most once, lazily, on the first peek or enumeration.
///     Peeked elements are buffered until they are consumed.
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
  private readonly PeekBuffer<T> buffer_;

  /// <summary>
  ///   Create a peekable over <paramref name="source" />.
  /// </summary>
  /// <param name="source">Elements to enumerate, <c>null</c> is treated as empty</param>
  public Peekable(IEnumerable<T>? source)
    => buffer_ = new PeekBuffer<T>(source,
                                   null);

  /// <summary>
  ///   Release the source and the buffered elements.
  /// </summary>
  public void Dispose()
    => buffer_.Dispose();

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
    => new(buffer_,
           false);

  /// <inheritdoc cref="PeekableEnumerator{T}.Peek()" />
  public T Peek()
    => buffer_.Peek();

  /// <inheritdoc cref="PeekableEnumerator{T}.Peek(int)" />
  public T[] Peek(int count)
    => buffer_.Peek(count);

  /// <inheritdoc cref="PeekableEnumerator{T}.TryPeek(out T)" />
  public bool TryPeek(out T value)
    => buffer_.TryPeek(out value);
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
///     An enumerator obtained from <see cref="Peekable{T}.GetEnumerator" /> shares its position with the
///     <see cref="Peekable{T}" />, and disposing it does not release the source.
///     An enumerator created from an <see cref="IEnumerator{T}" /> owns it, and disposing it releases it.
///   </para>
///   <para>
///     This class is not thread-safe.
///   </para>
/// </remarks>
/// <typeparam name="T">Type of the elements</typeparam>
[PublicAPI]
public sealed class PeekableEnumerator<T> : IEnumerator<T>
{
  private readonly PeekBuffer<T> buffer_;
  private readonly bool          ownsBuffer_;
  private          T             current_ = default!;

  /// <summary>
  ///   Create a peekable enumerator over the remaining elements of <paramref name="enumerator" />.
  /// </summary>
  /// <param name="enumerator">Enumerator to wrap, it is disposed when this enumerator is disposed</param>
  public PeekableEnumerator(IEnumerator<T> enumerator)
    : this(new PeekBuffer<T>(null,
                             enumerator ?? throw new ArgumentNullException(nameof(enumerator))),
           true)
  {
  }

  internal PeekableEnumerator(PeekBuffer<T> buffer,
                              bool          ownsBuffer)
  {
    buffer_     = buffer;
    ownsBuffer_ = ownsBuffer;
  }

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
    if (buffer_.TryTake(out current_))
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
  ///   Release the source, if this enumerator owns it.
  /// </summary>
  public void Dispose()
  {
    if (ownsBuffer_)
    {
      buffer_.Dispose();
    }
  }

  /// <summary>
  ///   Get the next element without consuming it.
  /// </summary>
  /// <returns>The next element</returns>
  /// <exception cref="InvalidOperationException">There are no more elements</exception>
  /// <exception cref="ObjectDisposedException">The source has been released by a call to Dispose</exception>
  public T Peek()
    => buffer_.Peek();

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
    => buffer_.Peek(count);

  /// <summary>
  ///   Try to get the next element without consuming it.
  /// </summary>
  /// <param name="value">The next element if there is one, <c>default</c> otherwise</param>
  /// <returns>Whether there is a next element</returns>
  /// <exception cref="ObjectDisposedException">The source has been released by a call to Dispose</exception>
  public bool TryPeek(out T value)
    => buffer_.TryPeek(out value);
}

/// <summary>
///   Lookahead buffer over a single enumeration, shared by a <see cref="Peekable{T}" /> and its enumerators.
/// </summary>
internal sealed class PeekBuffer<T> : IDisposable
{
  private readonly Queue<T>        buffer_ = new();
  private          bool            completed_;
  private          bool            disposed_;
  private          IEnumerator<T>? enumerator_;
  private          IEnumerable<T>? source_;

  public PeekBuffer(IEnumerable<T>? source,
                    IEnumerator<T>? enumerator)
  {
    source_     = source;
    enumerator_ = enumerator;
    completed_  = source is null && enumerator is null;
  }

  public void Dispose()
  {
    if (disposed_)
    {
      return;
    }

    disposed_  = true;
    completed_ = true;
    source_    = null;
    buffer_.Clear();

    var enumerator = enumerator_;
    enumerator_ = null;
    enumerator?.Dispose();
  }

  public T Peek()
    => TryPeek(out var value)
         ? value
         : throw new InvalidOperationException("There are no more elements to peek");

  public T[] Peek(int count)
  {
    if (count < 0)
    {
      throw new ArgumentOutOfRangeException(nameof(count),
                                            count,
                                            "Cannot peek a negative number of elements");
    }

    return buffer_.Take(Fill(count))
                  .ToArray();
  }

  public bool TryPeek(out T value)
  {
    if (Fill(1) == 0)
    {
      value = default!;
      return false;
    }

    value = buffer_.Peek();
    return true;
  }

  public bool TryTake(out T value)
  {
    ThrowIfDisposed();

    if (buffer_.Count > 0)
    {
      value = buffer_.Dequeue();
      return true;
    }

    // Nothing has been peeked, read directly from the source without buffering
    return TryMoveNext(out value);
  }

  // Buffer elements until there are at least count of them or the source is exhausted.
  // Returns the number of buffered elements, capped to count.
  private int Fill(int count)
  {
    ThrowIfDisposed();

    while (buffer_.Count < count && TryMoveNext(out var value))
    {
      buffer_.Enqueue(value);
    }

    return Math.Min(buffer_.Count,
                    count);
  }

  private bool TryMoveNext(out T value)
  {
    if (completed_)
    {
      value = default!;
      return false;
    }

    if (enumerator_ is null)
    {
      enumerator_ = source_!.GetEnumerator();
      source_     = null;
    }

    if (enumerator_.MoveNext())
    {
      value = enumerator_.Current;
      return true;
    }

    // Release the source as soon as it is exhausted
    completed_ = true;
    var enumerator = enumerator_;
    enumerator_ = null;
    enumerator.Dispose();

    value = default!;
    return false;
  }

  private void ThrowIfDisposed()
  {
    if (disposed_)
    {
      throw new ObjectDisposedException(nameof(Peekable<>));
    }
  }
}
