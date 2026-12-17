# The last-admin rule, under races

[`LastAdmin.tla`](LastAdmin.tla) is a TLA+ model of removing a member
([issue](../../issues/organizations-remove-member.md)). It checks one rule: **an organization always keeps at least one
active admin**, even when several removals run at once. The issue says the integration tests don't cover this, and the
promise checks of ADR 0010 race only identical requests.

TLC, the TLA+ model checker, runs every order in which the requests' steps can interleave and reports the shortest one
that breaks a rule. It checks the design, not the C#.

## What it models

Each request is the handler's steps, as
[`OrganizationMemberDeleteCommandHandler`](../../../apps/api/src/VerticalSlice.Api/Features.Organizations/Commands/OrganizationMemberDeleteCommand.cs#L21-L49)
will take them once it enforces the rule:

| Step | In the handler |
|---|---|
| `Begin` | The request opens its transaction. With `LockOrganization`, it locks the organization's row first. |
| `Check` | `FirstOrErrorAsync` reads the membership (404 if gone), then the other active admins (409 if none). |
| `Delete` | `SaveChangesOrErrorAsync` writes the soft delete it decided on, without reading again (204). |

| Model | Strategy | Expected |
|---|---|---|
| [`LastAdmin.ReadThenDelete.fails.cfg`](LastAdmin.ReadThenDelete.fails.cfg) | Read the admins, then save | Breaks `AlwaysAnAdmin` |
| [`LastAdmin.LockOrganization.cfg`](LastAdmin.LockOrganization.cfg) | Lock the organization's row, then read and save | Passes |

The failing order is two admins removing each other: both requests check while the other is still an admin, then both
save, and no admin is left.

All the models also check that a membership is gone exactly when a request answered 204 for it, and that every request
gets an answer: a lock is never held for ever.

## What it tells the C#

- The handler must lock something both racing requests touch, before it counts admins: the organization's row
  (`SELECT ... FOR UPDATE` on PostgreSQL, `WITH (UPDLOCK, ROWLOCK)` on SQL Server; SQLite already serializes writers
  once a transaction starts with `BEGIN IMMEDIATE`). Running the transaction as `Serializable` works too, if the
  conflict it raises is returned as an error.
- One conditional `UPDATE ... WHERE EXISTS (another active admin)` is **not** enough at Read Committed. The two
  statements change different rows, and each reads the other's row as it was before. That is the `ReadThenDelete`
  model again: the check and the write aren't atomic across rows.
- The model doesn't replace a test. A database test still has to send two different removals at once and check that
  one gets 204 and the other 409 `organization.last_admin`.

## Run it

Needs Java 11 or later (`brew install --cask temurin` on macOS). From the repo root:

```bash
bash docs/specs/check.sh
```

It downloads TLC once into `~/.cache/tlaplus`, then checks every model under `docs/specs`. A model named `*.fails.cfg`
must break an invariant, and every other one must pass. To see the failing trace, run TLC on that model directly:

```bash
cd docs/specs/last-admin
java -cp ~/.cache/tlaplus/v1.7.4/tla2tools.jar tlc2.TLC -config LastAdmin.ReadThenDelete.fails.cfg LastAdmin.tla
```

To look further, add admins or requests to a model's `CONSTANTS`. The number of orders grows fast; three of each
checks in seconds.
