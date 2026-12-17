# Example feature: Expense Claims, built with promises

**Status:** preview. Nothing here compiles or runs. These files sit under `docs/`, outside every project, so you can
read a whole feature in isolation. `[Text]`, `[Number]`, `IHasPromises<T>`, the VER diagnostics and `promises.txt`
are proposals (see [preview.md](../preview.md)); everything else follows the repo's conventions as they are.

The feature: a member drafts a claim for money spent on the organization's behalf and submits it. An admin who isn't
its author approves or rejects it, and an approved claim is paid.

## Read it in this order

This is the order an agent works in, too.

| # | File | What it shows |
|---|---|---|
| 1 | [docs/issues/expense-claims.md](docs/issues/expense-claims.md) | The issue a human refines. New: a **Promises** section, the rules as sentences |
| 2 | [Entities/ExpenseClaimValues.cs](Features.ExpenseClaims/Entities/ExpenseClaimValues.cs) | Refined types: what a value *is*, stated once |
| 3 | [Entities/ExpenseClaim.cs](Features.ExpenseClaims/Entities/ExpenseClaim.cs) | The entity: plain C#, errors as values |
| 4 | [Entities/ExpenseClaim.Promises.cs](Features.ExpenseClaims/Entities/ExpenseClaim.Promises.cs) | What the entity *does*: the issue's sentences, made checkable |
| 5 | [ExpenseClaimErrors.cs](Features.ExpenseClaims/ExpenseClaimErrors.cs) | The errors, as in every feature |
| 6 | [DTOs/ExpenseClaimDTOs.cs](Features.ExpenseClaims/DTOs/ExpenseClaimDTOs.cs) | Bodies typed with the refined types; `Validate` keeps only the line count |
| 7 | [Commands/](Features.ExpenseClaims/Commands/) | Handlers, the same shape as today. Create, Submit, Approve and Reject are shown; Edit and Pay follow the same pattern |
| 8 | [ViewModels/ExpenseClaimViewModel.cs](Features.ExpenseClaims/ViewModels/ExpenseClaimViewModel.cs) | The response |
| 9 | [Contract/promises.txt](Contract/promises.txt) | The committed list of promises. It only grows, like `operations.txt` |
| 10 | [build-output.txt](build-output.txt) | What `dotnet build` and `dotnet test` print: all well, then three ways it fails |
| 11 | [tests/ExpenseClaimApproveCommandTests.cs](tests/ExpenseClaimApproveCommandTests.cs) | Integration tests still cover what promises can't: HTTP, access, tenancy, the save |

Left out to keep it short: the EF configuration (lines stored as JSON), the migration, the generated endpoints and
mappings, Routes and FeatureKeys for the commands not shown, and the test fixture helpers.

## The names a feature author learns

| Name | Says |
|---|---|
| `[Text(...)]`, `[Number(...)]` | This type only ever holds a value that meets its rules |
| `IHasPromises<T>` | This type states what its operations guarantee |
| `Always(name, condition)` | True of every value, before and after every operation |
| `Once(name, condition).ThenAlways(name, condition)` | As soon as the first is true, the second stays true from then on: what can't be undone. The condition may also take the value as it was at that moment |
| `When(name, (inputs) => { ... })` | For any such inputs, this happens; reads like a unit test |
| `Given(name, condition)` | The block only covers inputs where this is true |
| `Snapshot(value)`, `Unchanged(value, snapshot)` | A copy to compare against later, and "nothing about it changed" |
| `Promise(name, condition)` | This must be true here |

## Who does what

- **A human** writes the issue, including its Promises section, and approves any change to `promises.txt` that removes
  or rewords a line.
- **An agent** turns each sentence into a `Promise`, writes the code, and runs `dotnet build` and `dotnet test` until
  every promise holds, the same way it already works through the ET and ELG diagnostics.
- **The build** checks every promise on generated inputs and sequences of actions, and shrinks each failure to the
  smallest example. It refuses a feature whose entity methods aren't covered or whose promises went missing.
