# Lists

What you start with picks the row; how errors should be handled picks the column:

| You have… | Stop at the first error | Collect every error | Keep both sides |
| --- | --- | --- | --- |
| a list of results | `Sequence()` | `SequenceAll()` | `Partition()` |
| a list of values and a step that can fail | `Traverse(step)` | `TraverseAll(step)` | `Select(step).Partition()`, or `PartitionAsync(step)` for an async step |

- `Traverse(step)` is `Select(step).Sequence()` in one call: it runs the step on each item and stops
  at the first error, so later items are not processed.
- The `All` variants process every item. Validation errors are merged into one `ValidationError`;
  any other mix becomes an [`AggregateError`](errors.md#aggregateerror).
- `Partition` is the only one that does not return a `Result`: it gives the values and the errors
  side by side, for a batch that keeps the good ones.

The outcome is one ordinary `Result<IReadOnlyList<T>>`, so the chain just continues. They do not
chain with each other: `Traverse` already did what `Sequence` would do.

```csharp
Result<OrderDto> order = FindOrder(id)
    .Bind(order => order.Lines.TraverseAll(ValidateLine))   // every invalid line, in one ValidationError
    .Map(lines => new OrderDto(id, lines));
```

```csharp
var (imported, failed) = rows.Select(ImportRow).Partition();
logger.LogInformation("Imported {Count}, {Failed} failed", imported.Count, failed.Count);
```

## Async

`TraverseAsync`, `TraverseAllAsync` and `PartitionAsync` await the items one at a time, which is safe
for a `DbContext`. For calls that may run side by side, such as a batch of HTTP calls, the `Parallel`
variants run up to a limit at the same time:

| One at a time | In parallel | On an error |
| --- | --- | --- |
| `TraverseAsync(step)` | `TraverseParallelAsync(step, maxDegreeOfParallelism)` | stops |
| `TraverseAllAsync(step)` | `TraverseAllParallelAsync(step, maxDegreeOfParallelism)` | collects every error |
| `PartitionAsync(step)` | `PartitionParallelAsync(step, maxDegreeOfParallelism)` | keeps both sides |

```csharp
Result<IReadOnlyList<Rate>> rates = await currencies.TraverseParallelAsync(
    (currency, ct) => http.GetAsync($"rates/{currency}", ct).ToResultAsync(AppJson.Default.Rate, ct),
    maxDegreeOfParallelism: 4,
    cancellationToken);
```

- **The limit is required.** Pick it for what the service you call can take; the number of
  processors says nothing about that.
- **The values keep the order of the items**, whatever finishes first.
- **`TraverseParallelAsync` stops at the first error**: it starts no new items and cancels the
  running ones through their token. When several items failed by then, the earliest one's error is returned.
  An earlier item that was cancelled first does not count, so which error you get can depend on timing;
  use `TraverseAllParallelAsync` to get every error.
- **The step gets a token**, or leave it out: `currency => …`. Your own cancellation keeps
  propagating, and an exception from the step is not caught.

For a fixed number of different steps in parallel, use [`Result.CombineAsync`](methods.md#combine).
