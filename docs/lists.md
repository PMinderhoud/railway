# Lists

What you start with picks the row; how errors should be handled picks the column:

| You have… | Stop at the first error | Collect every error | Keep both sides |
| --- | --- | --- | --- |
| a list of results | `Sequence()` | `SequenceAll()` | `Partition()` |
| a list of values and a step that can fail | `Traverse(step)` | `TraverseAll(step)` | `Select(step).Partition()` |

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

`TraverseAsync` and `TraverseAllAsync` await the items one at a time, which is safe for a `DbContext`.
To run independent async steps in parallel instead, use [`Result.CombineAsync`](methods.md#combine).
