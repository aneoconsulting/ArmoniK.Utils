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
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

using NUnit.Framework;

namespace ArmoniK.Utils.Tests;

public class PeekableTest
{
  [Test]
  public void NullSource()
  {
    using var peekable = (null as IEnumerable<int>).AsPeekable();

    Assert.That(peekable.TryPeek(out var value),
                Is.False);
    Assert.That(value,
                Is.Zero);
    Assert.That(() => peekable.Peek(),
                Throws.InstanceOf<InvalidOperationException>());
    Assert.That(peekable.Peek(3),
                Is.Empty);
    Assert.That(peekable,
                Is.Empty);
  }

  [Test]
  public void EnumeratorsDoNotOwnTheSource()
  {
    var       source   = new TrackedSource(5);
    using var peekable = source.AsPeekable();

    var first  = peekable.GetEnumerator();
    var second = peekable.GetEnumerator();
    Assert.That(first,
                Is.Not.SameAs(second));

    Assert.That(first.MoveNext(),
                Is.True);
    first.Dispose();
    Assert.That(source.DisposeCalls,
                Is.Zero);

    // The second enumerator shares the position of the first one
    Assert.That(second.MoveNext(),
                Is.True);
    Assert.That(second.Current,
                Is.EqualTo(1));
    Assert.That(first.Current,
                Is.Zero,
                "Each enumerator has its own Current");
  }

  [Test]
  public void PeekDoesNotConsume()
  {
    var       source   = new TrackedSource(5);
    using var peekable = source.AsPeekable();

    Assert.That(source.MoveNextCalls,
                Is.Zero,
                "Elements should be read on demand");

    Assert.That(peekable.Peek(),
                Is.Zero);
    Assert.That(peekable.Peek(),
                Is.Zero);
    Assert.That(peekable.TryPeek(out var value),
                Is.True);
    Assert.That(value,
                Is.Zero);
    Assert.That(source.MoveNextCalls,
                Is.EqualTo(1));

    Assert.That(peekable.ToList(),
                Is.EqualTo(Enumerable.Range(0,
                                            5)));
    Assert.That(source.GetEnumeratorCalls,
                Is.EqualTo(1));
    Assert.That(source.MoveNextCalls,
                Is.EqualTo(6));
  }

  [Test]
  public void PeekMany()
  {
    using var peekable = new TrackedSource(5).AsPeekable();

    Assert.That(peekable.Peek(0),
                Is.Empty);
    Assert.That(peekable.Peek(3),
                Is.EqualTo(new[]
                           {
                             0,
                             1,
                             2,
                           }));
    Assert.That(peekable.Peek(2),
                Is.EqualTo(new[]
                           {
                             0,
                             1,
                           }));
    Assert.That(peekable.Peek(10),
                Is.EqualTo(Enumerable.Range(0,
                                            5)));
    Assert.That(peekable.Peek(int.MaxValue),
                Is.EqualTo(Enumerable.Range(0,
                                            5)));
    Assert.That(() => peekable.Peek(-1),
                Throws.InstanceOf<ArgumentOutOfRangeException>());
    Assert.That(peekable.ToList(),
                Is.EqualTo(Enumerable.Range(0,
                                            5)));
  }

  [Test]
  public void PartialEnumerationResumes()
  {
    var       source   = new TrackedSource(7);
    using var peekable = source.AsPeekable();

    Assert.That(peekable.Peek(2),
                Is.EqualTo(new[]
                           {
                             0,
                             1,
                           }));
    Assert.That(peekable.First(),
                Is.Zero);
    Assert.That(peekable.Peek(),
                Is.EqualTo(1),
                "Peeked elements should survive a partial enumeration");
    Assert.That(peekable.Take(2)
                        .ToList(),
                Is.EqualTo(new[]
                           {
                             1,
                             2,
                           }));

    foreach (var x in peekable)
    {
      Assert.That(x,
                  Is.EqualTo(3));
      break;
    }

    Assert.That(peekable.ToList(),
                Is.EqualTo(new[]
                           {
                             4,
                             5,
                             6,
                           }));
    Assert.That(source.GetEnumeratorCalls,
                Is.EqualTo(1),
                "The source should be enumerated only once");
    Assert.That(source.DisposeCalls,
                Is.EqualTo(1),
                "The source should be released only when exhausted");
  }

  [Test]
  public void PeekWhileEnumerating()
  {
    using var peekable   = new TrackedSource(10).AsPeekable();
    using var enumerator = peekable.GetEnumerator();

    Assert.That(enumerator.Peek(),
                Is.Zero);

    for (var i = 0; i < 5; ++i)
    {
      Assert.That(enumerator.MoveNext(),
                  Is.True);
      Assert.That(enumerator.Current,
                  Is.EqualTo(i));
      Assert.That(enumerator.Peek(),
                  Is.EqualTo(i + 1));
      Assert.That(peekable.Peek(2),
                  Is.EqualTo(new[]
                             {
                               i + 1,
                               i + 2,
                             }));
    }

    Assert.That(peekable.ToList(),
                Is.EqualTo(Enumerable.Range(5,
                                            5)));
    Assert.That(enumerator.TryPeek(out _),
                Is.False);
    Assert.That(enumerator.MoveNext(),
                Is.False);
  }

  [Test]
  public void Disposal()
  {
    var source     = new TrackedSource(5);
    var peekable   = source.AsPeekable();
    var enumerator = peekable.GetEnumerator();

    Assert.That(peekable.Peek(2),
                Has.Length.EqualTo(2));

    peekable.Dispose();
    peekable.Dispose();

    Assert.That(source.DisposeCalls,
                Is.EqualTo(1));
    Assert.That(() => peekable.Peek(),
                Throws.InstanceOf<ObjectDisposedException>());
    Assert.That(() => peekable.Peek(1),
                Throws.InstanceOf<ObjectDisposedException>());
    Assert.That(() => peekable.TryPeek(out _),
                Throws.InstanceOf<ObjectDisposedException>());
    Assert.That(() => peekable.ToList(),
                Throws.InstanceOf<ObjectDisposedException>());
    Assert.That(() => enumerator.MoveNext(),
                Throws.InstanceOf<ObjectDisposedException>());
    Assert.That(() => enumerator.Peek(),
                Throws.InstanceOf<ObjectDisposedException>());
  }

  [Test]
  public void DisposeSourceWhenExhausted()
  {
    var       source   = new TrackedSource(3);
    using var peekable = source.AsPeekable();

    Assert.That(peekable.Peek(5),
                Has.Length.EqualTo(3));
    Assert.That(source.DisposeCalls,
                Is.EqualTo(1));

    // The exhausted source is not called anymore
    Assert.That(peekable.ToList(),
                Has.Count.EqualTo(3));
    Assert.That(peekable.TryPeek(out _),
                Is.False);
    Assert.That(peekable,
                Is.Empty);
    Assert.That(source.MoveNextCalls,
                Is.EqualTo(4));
    Assert.That(source.DisposeCalls,
                Is.EqualTo(1));
  }

  [Test]
  public void SourceError()
  {
    var source = new TrackedSource(5,
                                   3);
    using var peekable = source.AsPeekable();

    // Peeking returns the elements read before the error, without throwing nor reading the source again
    Assert.That(peekable.Peek(5),
                Is.EqualTo(new[]
                           {
                             0,
                             1,
                             2,
                           }));
    Assert.That(peekable.Peek(5),
                Has.Length.EqualTo(3));
    Assert.That(source.MoveNextCalls,
                Is.EqualTo(4));

    using var enumerator = peekable.GetEnumerator();
    for (var i = 0; i < 3; i++)
    {
      Assert.That(enumerator.MoveNext(),
                  Is.True);
      Assert.That(enumerator.Current,
                  Is.EqualTo(i));
    }

    // Peeks past these elements throw the error, without consuming it
    Assert.That(() => peekable.Peek(),
                Throws.InstanceOf<ApplicationException>());
    Assert.That(() => enumerator.TryPeek(out _),
                Throws.InstanceOf<ApplicationException>());
    Assert.That(peekable.Peek(5),
                Is.Empty);

    // The first enumeration step past these elements throws the error, then the sequence ends
    Assert.That(() => enumerator.MoveNext(),
                Throws.InstanceOf<ApplicationException>());
    Assert.That(enumerator.MoveNext(),
                Is.False);
    Assert.That(peekable.TryPeek(out _),
                Is.False);
    Assert.That(() => peekable.Peek(),
                Throws.InstanceOf<InvalidOperationException>());

    // The source is not read after the error, and is released by the disposal
    Assert.That(source.MoveNextCalls,
                Is.EqualTo(4));
    Assert.That(source.DisposeCalls,
                Is.Zero);
    peekable.Dispose();
    Assert.That(source.DisposeCalls,
                Is.EqualTo(1));
  }

  [Test]
  public void SourceErrorBehavesAsIterator()
  {
    using var peekable = Failing()
      .AsPeekable();

    Assert.That(peekable.Peek(5),
                Is.EqualTo(new[]
                           {
                             0,
                             1,
                           }));

    // Same as enumerating the iterator directly: the error is thrown after the elements, then the sequence ends
    Assert.That(Collect(Failing()),
                Is.EqualTo("0 1 error end"));
    Assert.That(Collect(peekable),
                Is.EqualTo("0 1 error end"));
    Assert.That(peekable,
                Is.Empty);

    static IEnumerable<int> Failing()
    {
      yield return 0;
      yield return 1;

      throw new ApplicationException("Source error");
    }

    // Trace of the enumeration, e.g. "0 1 error end"
    static string Collect(IEnumerable<int> enumerable)
    {
      var       trace      = new List<string>();
      using var enumerator = enumerable.GetEnumerator();
      try
      {
        while (enumerator.MoveNext())
        {
          trace.Add(enumerator.Current.ToString());
        }
      }
      catch (ApplicationException)
      {
        trace.Add("error");
        if (!enumerator.MoveNext())
        {
          trace.Add("end");
        }
      }

      return string.Join(" ",
                         trace);
    }
  }

  [Test]
  [TestCase(0)]
  [TestCase(1)]
  [TestCase(2)]
  [TestCase(3)]
  public void RandomOperations(int seed)
  {
    const int n      = 1000;
    var       random = new Random(seed);
    var expected = new Queue<int>(Enumerable.Range(0,
                                                   n));
    using var peekable = new TrackedSource(n).AsPeekable();

    while (expected.Count > 0)
    {
      var count = random.Next(100);
      Assert.That(peekable.Peek(count),
                  Is.EqualTo(expected.Take(count)));

      // Consume through a new partial enumeration each time
      var consume = Math.Min(random.Next(100),
                             expected.Count);
      Assert.That(peekable.Take(consume),
                  Is.EqualTo(Enumerable.Range(0,
                                              consume)
                                       .Select(_ => expected.Dequeue())
                                       .ToList()));
    }

    Assert.That(peekable,
                Is.Empty);
  }

  [Test]
  public async Task NullSourceAsync()
  {
    await using var peekable = (null as IAsyncEnumerable<int>).AsPeekableAsync();

    Assert.That(await peekable.TryPeekAsync()
                              .ConfigureAwait(false),
                Is.EqualTo((false, 0)));
    Assert.That(async () => await peekable.PeekAsync()
                                          .ConfigureAwait(false),
                Throws.InstanceOf<InvalidOperationException>());
    Assert.That(await peekable.PeekAsync(3)
                              .ConfigureAwait(false),
                Is.Empty);
    Assert.That(await peekable.ToListAsync()
                              .ConfigureAwait(false),
                Is.Empty);
  }

  [Test]
  public async Task EnumeratorsDoNotOwnTheSourceAsync([Values] bool synchronous)
  {
    var source = new TrackedSource(5)
                 {
                   Synchronous = synchronous,
                 };
    await using var peekable = source.AsPeekableAsync();

    var first  = peekable.GetAsyncEnumerator();
    var second = peekable.GetAsyncEnumerator();
    Assert.That(first,
                Is.Not.SameAs(second));

    Assert.That(await first.MoveNextAsync()
                           .ConfigureAwait(false),
                Is.True);
    await first.DisposeAsync()
               .ConfigureAwait(false);
    Assert.That(source.DisposeCalls,
                Is.Zero);

    Assert.That(await second.MoveNextAsync()
                            .ConfigureAwait(false),
                Is.True);
    Assert.That(second.Current,
                Is.EqualTo(1));
    Assert.That(first.Current,
                Is.Zero,
                "Each enumerator has its own Current");
  }

  [Test]
  public async Task PeekDoesNotConsumeAsync([Values] bool synchronous)
  {
    var source = new TrackedSource(5)
                 {
                   Synchronous = synchronous,
                 };
    await using var peekable = source.AsPeekableAsync();

    Assert.That(source.MoveNextCalls,
                Is.Zero,
                "Elements should be read on demand");

    Assert.That(await peekable.PeekAsync()
                              .ConfigureAwait(false),
                Is.Zero);
    Assert.That(await peekable.PeekAsync()
                              .ConfigureAwait(false),
                Is.Zero);
    Assert.That(await peekable.TryPeekAsync()
                              .ConfigureAwait(false),
                Is.EqualTo((true, 0)));
    Assert.That(source.MoveNextCalls,
                Is.EqualTo(1));

    Assert.That(await peekable.ToListAsync()
                              .ConfigureAwait(false),
                Is.EqualTo(Enumerable.Range(0,
                                            5)));
    Assert.That(source.GetEnumeratorCalls,
                Is.EqualTo(1));
    Assert.That(source.MoveNextCalls,
                Is.EqualTo(6));
  }

  [Test]
  public async Task PeekManyAsync([Values] bool synchronous)
  {
    await using var peekable = new TrackedSource(5)
                               {
                                 Synchronous = synchronous,
                               }.AsPeekableAsync();

    Assert.That(await peekable.PeekAsync(0)
                              .ConfigureAwait(false),
                Is.Empty);
    Assert.That(await peekable.PeekAsync(3)
                              .ConfigureAwait(false),
                Is.EqualTo(new[]
                           {
                             0,
                             1,
                             2,
                           }));
    Assert.That(await peekable.PeekAsync(10)
                              .ConfigureAwait(false),
                Is.EqualTo(Enumerable.Range(0,
                                            5)));
    Assert.That(async () => await peekable.PeekAsync(-1)
                                          .ConfigureAwait(false),
                Throws.InstanceOf<ArgumentOutOfRangeException>());
    Assert.That(await peekable.ToListAsync()
                              .ConfigureAwait(false),
                Is.EqualTo(Enumerable.Range(0,
                                            5)));
  }

  [Test]
  public async Task PartialEnumerationResumesAsync([Values] bool synchronous)
  {
    var source = new TrackedSource(7)
                 {
                   Synchronous = synchronous,
                 };
    await using var peekable = source.AsPeekableAsync();

    Assert.That(await peekable.PeekAsync(2)
                              .ConfigureAwait(false),
                Is.EqualTo(new[]
                           {
                             0,
                             1,
                           }));
    Assert.That(await peekable.FirstAsync()
                              .ConfigureAwait(false),
                Is.Zero);
    Assert.That(await peekable.PeekAsync()
                              .ConfigureAwait(false),
                Is.EqualTo(1),
                "Peeked elements should survive a partial enumeration");
    Assert.That(await peekable.Take(2)
                              .ToListAsync()
                              .ConfigureAwait(false),
                Is.EqualTo(new[]
                           {
                             1,
                             2,
                           }));

    await foreach (var x in peekable)
    {
      Assert.That(x,
                  Is.EqualTo(3));
      break;
    }

    Assert.That(await peekable.ToListAsync()
                              .ConfigureAwait(false),
                Is.EqualTo(new[]
                           {
                             4,
                             5,
                             6,
                           }));
    Assert.That(source.GetEnumeratorCalls,
                Is.EqualTo(1),
                "The source should be enumerated only once");
    Assert.That(source.DisposeCalls,
                Is.EqualTo(1),
                "The source should be released only when exhausted");
  }

  [Test]
  public async Task PeekWhileEnumeratingAsync([Values] bool synchronous)
  {
    await using var peekable = new TrackedSource(10)
                               {
                                 Synchronous = synchronous,
                               }.AsPeekableAsync();
    await using var enumerator = peekable.GetAsyncEnumerator();

    Assert.That(await enumerator.PeekAsync()
                                .ConfigureAwait(false),
                Is.Zero);

    for (var i = 0; i < 5; ++i)
    {
      Assert.That(await enumerator.MoveNextAsync()
                                  .ConfigureAwait(false),
                  Is.True);
      Assert.That(enumerator.Current,
                  Is.EqualTo(i));
      Assert.That(await enumerator.PeekAsync()
                                  .ConfigureAwait(false),
                  Is.EqualTo(i + 1));
      Assert.That(await peekable.PeekAsync(2)
                                .ConfigureAwait(false),
                  Is.EqualTo(new[]
                             {
                               i + 1,
                               i + 2,
                             }));
    }

    Assert.That(await peekable.ToListAsync()
                              .ConfigureAwait(false),
                Is.EqualTo(Enumerable.Range(5,
                                            5)));
    Assert.That((await enumerator.TryPeekAsync()
                                 .ConfigureAwait(false)).Success,
                Is.False);
    Assert.That(await enumerator.MoveNextAsync()
                                .ConfigureAwait(false),
                Is.False);
  }

  [Test]
  public async Task DisposalAsync([Values] bool synchronous)
  {
    var source = new TrackedSource(5)
                 {
                   Synchronous = synchronous,
                 };
    var peekable   = source.AsPeekableAsync();
    var enumerator = peekable.GetAsyncEnumerator();

    Assert.That(await peekable.PeekAsync(2)
                              .ConfigureAwait(false),
                Has.Length.EqualTo(2));

    await peekable.DisposeAsync()
                  .ConfigureAwait(false);
    await peekable.DisposeAsync()
                  .ConfigureAwait(false);

    Assert.That(source.DisposeCalls,
                Is.EqualTo(1));
    Assert.That(async () => await peekable.PeekAsync()
                                          .ConfigureAwait(false),
                Throws.InstanceOf<ObjectDisposedException>());
    Assert.That(async () => await peekable.PeekAsync(1)
                                          .ConfigureAwait(false),
                Throws.InstanceOf<ObjectDisposedException>());
    Assert.That(async () => await peekable.TryPeekAsync()
                                          .ConfigureAwait(false),
                Throws.InstanceOf<ObjectDisposedException>());
    Assert.That(async () => await peekable.ToListAsync()
                                          .ConfigureAwait(false),
                Throws.InstanceOf<ObjectDisposedException>());
    Assert.That(async () => await enumerator.MoveNextAsync()
                                            .ConfigureAwait(false),
                Throws.InstanceOf<ObjectDisposedException>());
  }

  [Test]
  public async Task DisposeSourceWhenExhaustedAsync([Values] bool synchronous)
  {
    var source = new TrackedSource(3)
                 {
                   Synchronous = synchronous,
                 };
    await using var peekable = source.AsPeekableAsync();

    Assert.That(await peekable.PeekAsync(5)
                              .ConfigureAwait(false),
                Has.Length.EqualTo(3));
    Assert.That(source.DisposeCalls,
                Is.EqualTo(1));
    Assert.That(await peekable.ToListAsync()
                              .ConfigureAwait(false),
                Has.Count.EqualTo(3));
    Assert.That(source.MoveNextCalls,
                Is.EqualTo(4));
    Assert.That(source.DisposeCalls,
                Is.EqualTo(1));
  }

  [Test]
  public async Task SourceErrorAsync([Values] bool synchronous)
  {
    var source = new TrackedSource(5,
                                   3)
                 {
                   Synchronous = synchronous,
                 };
    await using var peekable = source.AsPeekableAsync();

    // Peeking returns the elements read before the error, without failing nor reading the source again
    Assert.That(await peekable.PeekAsync(5)
                              .ConfigureAwait(false),
                Is.EqualTo(new[]
                           {
                             0,
                             1,
                             2,
                           }));
    Assert.That(await peekable.PeekAsync(5)
                              .ConfigureAwait(false),
                Has.Length.EqualTo(3));
    Assert.That(source.MoveNextCalls,
                Is.EqualTo(4));

    var enumerator = peekable.GetAsyncEnumerator();
    for (var i = 0; i < 3; i++)
    {
      Assert.That(await enumerator.MoveNextAsync()
                                  .ConfigureAwait(false),
                  Is.True);
      Assert.That(enumerator.Current,
                  Is.EqualTo(i));
    }

    // Peeks past these elements fail with the error, without consuming it
    Assert.That(async () => await peekable.PeekAsync()
                                          .ConfigureAwait(false),
                Throws.InstanceOf<ApplicationException>());
    Assert.That(async () => await enumerator.TryPeekAsync()
                                            .ConfigureAwait(false),
                Throws.InstanceOf<ApplicationException>());
    Assert.That(await peekable.PeekAsync(5)
                              .ConfigureAwait(false),
                Is.Empty);

    // The first enumeration step past these elements fails with the error, then the sequence ends
    Assert.That(async () => await enumerator.MoveNextAsync()
                                            .ConfigureAwait(false),
                Throws.InstanceOf<ApplicationException>());
    Assert.That(await enumerator.MoveNextAsync()
                                .ConfigureAwait(false),
                Is.False);
    Assert.That((await peekable.TryPeekAsync()
                               .ConfigureAwait(false)).Success,
                Is.False);
    Assert.That(async () => await peekable.PeekAsync()
                                          .ConfigureAwait(false),
                Throws.InstanceOf<InvalidOperationException>());

    // The source is not read after the error, and is released by the disposal
    Assert.That(source.MoveNextCalls,
                Is.EqualTo(4));
    Assert.That(source.DisposeCalls,
                Is.Zero);
    await peekable.DisposeAsync()
                  .ConfigureAwait(false);
    Assert.That(source.DisposeCalls,
                Is.EqualTo(1));
  }

  [Test]
  public async Task SourceErrorBehavesAsIteratorAsync([Values] bool synchronous)
  {
    await using var peekable = Failing()
      .AsPeekableAsync();

    Assert.That(await peekable.PeekAsync(5)
                              .ConfigureAwait(false),
                Is.EqualTo(new[]
                           {
                             0,
                             1,
                           }));

    // Same as enumerating the iterator directly: the error is reported after the elements, then the sequence ends
    Assert.That(await Collect(Failing())
                  .ConfigureAwait(false),
                Is.EqualTo("0 1 error end"));
    Assert.That(await Collect(peekable)
                  .ConfigureAwait(false),
                Is.EqualTo("0 1 error end"));
    Assert.That(await peekable.ToListAsync()
                              .ConfigureAwait(false),
                Is.Empty);

    async IAsyncEnumerable<int> Failing()
    {
      if (!synchronous)
      {
        await Task.Yield();
      }

      yield return 0;
      yield return 1;

      throw new ApplicationException("Source error");
    }

    // Trace of the enumeration, e.g. "0 1 error end"
    static async Task<string> Collect(IAsyncEnumerable<int> enumerable)
    {
      var trace      = new List<string>();
      var enumerator = enumerable.GetAsyncEnumerator();
      try
      {
        while (await enumerator.MoveNextAsync()
                               .ConfigureAwait(false))
        {
          trace.Add(enumerator.Current.ToString());
        }
      }
      catch (ApplicationException)
      {
        trace.Add("error");
        if (!await enumerator.MoveNextAsync()
                             .ConfigureAwait(false))
        {
          trace.Add("end");
        }
      }
      finally
      {
        await enumerator.DisposeAsync()
                        .ConfigureAwait(false);
      }

      return string.Join(" ",
                         trace);
    }
  }

  [Test]
  public async Task SourceCancellationTokenAsync([Values] bool synchronous)
  {
    using var cts   = new CancellationTokenSource();
    using var other = new CancellationTokenSource();
    var source = new TrackedSource(5)
                 {
                   Synchronous = synchronous,
                 };

    await using (var peekable = source.AsPeekableAsync(cts.Token))
    {
      Assert.That(await CollectAsync(peekable.WithCancellation(other.Token))
                    .ConfigureAwait(false),
                  Has.Count.EqualTo(5));
      Assert.That(source.CancellationToken,
                  Is.EqualTo(cts.Token),
                  "The construction token should be given to the source");
    }

    source = new TrackedSource(5)
             {
               Synchronous = synchronous,
             };
    await using (var peekable = source.AsPeekableAsync())
    {
      Assert.That(await CollectAsync(peekable.WithCancellation(other.Token))
                    .ConfigureAwait(false),
                  Has.Count.EqualTo(5));
      Assert.That(source.CancellationToken,
                  Is.EqualTo(CancellationToken.None),
                  "An enumeration token should not be given to the source");
    }
  }

  [Test]
  public async Task EnumerationCancellationAsync([Values] bool synchronous)
  {
    var source = new TrackedSource(5)
                 {
                   Synchronous = synchronous,
                 };
    await using var peekable = source.AsPeekableAsync();
    using var       cts      = new CancellationTokenSource();
    var             received = new List<int>();

    Assert.That(async () =>
                {
                  await foreach (var x in peekable.WithCancellation(cts.Token))
                  {
                    received.Add(x);
                    if (x == 1)
                    {
                      cts.Cancel();
                    }
                  }
                },
                Throws.InstanceOf<OperationCanceledException>());

    Assert.That(received,
                Is.EqualTo(new[]
                           {
                             0,
                             1,
                           }));

    // Cancelling an enumeration only stops this enumeration
    Assert.That(source.DisposeCalls,
                Is.Zero);
    Assert.That(await peekable.ToListAsync()
                              .ConfigureAwait(false),
                Is.EqualTo(new[]
                           {
                             2,
                             3,
                             4,
                           }));
  }

  [Test]
  public void MoveNextCancelledReturnsCancelledTask()
  {
    var source = new TrackedSource(5)
                 {
                   Synchronous = true,
                 };
    var       peekable = source.AsPeekableAsync();
    using var cts      = new CancellationTokenSource();
    cts.Cancel();

    var moveNext = CallWithoutThrowing(() => peekable.GetAsyncEnumerator(cts.Token)
                                                     .MoveNextAsync()
                                                     .AsTask());
    Assert.That(moveNext.IsCanceled,
                Is.True);
    Assert.That(source.MoveNextCalls,
                Is.Zero);
  }

  [Test]
  public void SynchronousErrorsAreReturnedAsFailedTasks([Values] bool faultedTasks)
  {
    // Source failing synchronously on its first element
    foreach (var operation in new Func<AsyncPeekable<int>, Task>[]
                              {
                                p => p.GetAsyncEnumerator()
                                      .MoveNextAsync()
                                      .AsTask(),
                                p => p.PeekAsync()
                                      .AsTask(),
                                p => p.TryPeekAsync()
                                      .AsTask(),
                              })
    {
      var peekable = new TrackedSource(5,
                                       0)
                     {
                       Synchronous  = true,
                       FaultedTasks = faultedTasks,
                     }.AsPeekableAsync();
      var task = CallWithoutThrowing(() => operation(peekable));
      Assert.That(task.IsFaulted,
                  Is.True);
      Assert.That(task.Exception!.InnerException,
                  Is.InstanceOf<ApplicationException>());
    }

    // Peeking many elements does not report the error of the source, which is kept for the next reads
    var failing = new TrackedSource(5,
                                    0)
                  {
                    Synchronous  = true,
                    FaultedTasks = faultedTasks,
                  }.AsPeekableAsync();
    var peekMany = failing.PeekAsync(3);
    Assert.That(peekMany.IsCompletedSuccessfully,
                Is.True);
    Assert.That(peekMany.Result,
                Is.Empty);
    Assert.That(CallWithoutThrowing(() => failing.PeekAsync()
                                                 .AsTask())
                .Exception!.InnerException,
                Is.InstanceOf<ApplicationException>());

    // Invalid argument
    var negative = CallWithoutThrowing(() => new TrackedSource(5).AsPeekableAsync()
                                                                 .PeekAsync(-1)
                                                                 .AsTask());
    Assert.That(negative.Exception!.InnerException,
                Is.InstanceOf<ArgumentOutOfRangeException>());

    // No more elements
    var empty = CallWithoutThrowing(() => (null as IAsyncEnumerable<int>).AsPeekableAsync()
                                                                         .PeekAsync()
                                                                         .AsTask());
    Assert.That(empty.Exception!.InnerException,
                Is.InstanceOf<InvalidOperationException>());

    // Failing disposal
    var disposable = new TrackedSource(5)
                     {
                       Synchronous  = true,
                       FaultedTasks = faultedTasks,
                       DisposeError = new ApplicationException("Dispose error"),
                     }.AsPeekableAsync();
    Assert.That(disposable.TryPeekAsync()
                          .IsCompletedSuccessfully,
                Is.True);
    var dispose = CallWithoutThrowing(() => disposable.DisposeAsync()
                                                      .AsTask());
    Assert.That(dispose.Exception!.InnerException,
                Is.InstanceOf<ApplicationException>());

    // Failing disposal of the exhausted source
    var exhausted = CallWithoutThrowing(() => new TrackedSource(0)
                                          {
                                            Synchronous  = true,
                                            FaultedTasks = faultedTasks,
                                            DisposeError = new ApplicationException("Dispose error"),
                                          }.AsPeekableAsync()
                                           .TryPeekAsync()
                                           .AsTask());
    Assert.That(exhausted.Exception!.InnerException,
                Is.InstanceOf<ApplicationException>());

    // Disposed
    var disposed = CallWithoutThrowing(() => disposable.GetAsyncEnumerator()
                                                       .MoveNextAsync()
                                                       .AsTask());
    Assert.That(disposed.Exception!.InnerException,
                Is.InstanceOf<ObjectDisposedException>());
  }

  [Test]
  public void SynchronousCancellationIsReturnedAsCancelledTask([Values] bool faultedTasks)
  {
    // The exception token is not cancelled, which Task.FromCanceled would reject
    var peekable = new TrackedSource(5,
                                     0)
                   {
                     Synchronous  = true,
                     FaultedTasks = faultedTasks,
                     Error        = () => new OperationCanceledException(),
                   }.AsPeekableAsync();

    var task = CallWithoutThrowing(() => peekable.PeekAsync()
                                                 .AsTask());
    Assert.That(task.IsCanceled,
                Is.True);
  }

  [Test]
  public void SynchronousCompletion()
  {
    var source = new TrackedSource(5)
                 {
                   Synchronous = true,
                 };
    var peekable   = source.AsPeekableAsync();
    var enumerator = peekable.GetAsyncEnumerator();

    AssertSync(peekable.TryPeekAsync(),
               (true, 0));
    AssertSync(peekable.PeekAsync(),
               0);
    AssertSync(peekable.PeekAsync(2),
               new[]
               {
                 0,
                 1,
               });

    // Consume buffered elements, then one not peeked yet
    for (var i = 0; i < 3; ++i)
    {
      AssertSync(enumerator.MoveNextAsync(),
                 true);
      Assert.That(enumerator.Current,
                  Is.EqualTo(i));
    }

    // Exhaust the source
    AssertSync(enumerator.PeekAsync(10),
               new[]
               {
                 3,
                 4,
               });
    Assert.That(source.DisposeCalls,
                Is.EqualTo(1));

    Assert.That(enumerator.DisposeAsync()
                          .IsCompletedSuccessfully,
                Is.True);
    Assert.That(peekable.DisposeAsync()
                        .IsCompletedSuccessfully,
                Is.True);
  }

  private static void AssertSync<TResult>(ValueTask<TResult> task,
                                          TResult            expected)
  {
    Assert.That(task.IsCompletedSuccessfully,
                Is.True,
                "The operation should complete synchronously");
    Assert.That(task.Result,
                Is.EqualTo(expected));
  }

  private static Task CallWithoutThrowing(Func<Task> call)
  {
    Task? task = null;
    Assert.That(() =>
                {
                  task = call();
                },
                Throws.Nothing,
                "The error should be reported through the returned task");
    return task!;
  }

  private static async Task<List<int>> CollectAsync(ConfiguredCancelableAsyncEnumerable<int> enumerable)
  {
    var list = new List<int>();
    await foreach (var x in enumerable)
    {
      list.Add(x);
    }

    return list;
  }

  /// <summary>
  ///   Source of integers 0..n-1 recording how it is used, and optionally throwing at a given index
  /// </summary>
  private sealed class TrackedSource : IEnumerable<int>, IAsyncEnumerable<int>
  {
    private readonly int  n_;
    private readonly int? throwAt_;

    public TrackedSource(int  n,
                         int? throwAt = null)
    {
      n_       = n;
      throwAt_ = throwAt;
    }

    /// <summary>
    ///   Whether the async operations complete synchronously
    /// </summary>
    public bool Synchronous { get; init; }

    /// <summary>
    ///   Whether the synchronous async operations report their errors through already faulted tasks, instead of
    ///   throwing them
    /// </summary>
    public bool FaultedTasks { get; init; }

    /// <summary>
    ///   Exception thrown at the index given at construction
    /// </summary>
    public Func<Exception> Error { get; init; } = () => new ApplicationException("Source error");

    /// <summary>
    ///   Exception thrown when disposing the enumerator, if any
    /// </summary>
    public Exception? DisposeError { get; init; }

    public int               GetEnumeratorCalls { get; private set; }
    public int               MoveNextCalls      { get; private set; }
    public int               DisposeCalls       { get; private set; }
    public CancellationToken CancellationToken  { get; private set; }

    public IAsyncEnumerator<int> GetAsyncEnumerator(CancellationToken cancellationToken = default)
    {
      GetEnumeratorCalls++;
      CancellationToken = cancellationToken;
      return new Enumerator(this);
    }

    public IEnumerator<int> GetEnumerator()
    {
      GetEnumeratorCalls++;
      return new Enumerator(this);
    }

    IEnumerator IEnumerable.GetEnumerator()
      => GetEnumerator();

    private sealed class Enumerator : IEnumerator<int>, IAsyncEnumerator<int>
    {
      private readonly TrackedSource source_;

      public Enumerator(TrackedSource source)
        => source_ = source;

      public ValueTask DisposeAsync()
      {
        if (source_.Synchronous)
        {
          try
          {
            Dispose();
            return default;
          }
          catch (Exception ex) when (source_.FaultedTasks)
          {
            return new ValueTask(Task.FromException(ex));
          }
        }

        return Core();

        async ValueTask Core()
        {
          await Task.Yield();
          Dispose();
        }
      }

      public ValueTask<bool> MoveNextAsync()
      {
        if (source_.Synchronous)
        {
          try
          {
            return new ValueTask<bool>(MoveNext());
          }
          catch (Exception ex) when (source_.FaultedTasks)
          {
            return new ValueTask<bool>(Task.FromException<bool>(ex));
          }
        }

        return Core();

        async ValueTask<bool> Core()
        {
          await Task.Yield();
          return MoveNext();
        }
      }

      public int Current { get; private set; } = -1;

      public bool MoveNext()
      {
        source_.MoveNextCalls++;
        if (Current + 1 == source_.throwAt_)
        {
          throw source_.Error();
        }

        if (Current + 1 >= source_.n_)
        {
          return false;
        }

        Current++;
        return true;
      }

      public void Reset()
        => throw new NotSupportedException();

      object IEnumerator.Current
        => Current;

      public void Dispose()
      {
        source_.DisposeCalls++;
        if (source_.DisposeError is not null)
        {
          throw source_.DisposeError;
        }
      }
    }
  }
}
