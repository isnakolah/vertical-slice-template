# Expense Claims: draft, submit, approve or reject, pay

## Problem

Members spend money on their organization's behalf and have no way to claim it back through the API. Admins have no
record of what was claimed, who decided it, or what was paid.

## Endpoint impact

**New endpoints**, all delivered by this issue. No existing endpoint changes.

| Method and route | Operation ID | Who |
|---|---|---|
| `POST /api/v1/expense-claims` | `ExpenseClaimCreateCommand` | Any member |
| `PUT /api/v1/expense-claims/{id}` | `ExpenseClaimUpdateCommand` | Any member, while it's a draft |
| `POST /api/v1/expense-claims/{id}/submit` | `ExpenseClaimSubmitCommand` | Any member |
| `POST /api/v1/expense-claims/{id}/approve` | `ExpenseClaimApproveCommand` | An admin of the organization who isn't the claim's author |
| `POST /api/v1/expense-claims/{id}/reject` | `ExpenseClaimRejectCommand` | An admin of the organization who isn't the claim's author |
| `POST /api/v1/expense-claims/{id}/pay` | `ExpenseClaimPayCommand` | An admin of the organization |
| `GET /api/v1/expense-claims/{id}` | `ExpenseClaimGetByIdQuery` | Any member |

## Client contract

### Create and replace: body

| Field | Type | Rules |
|---|---|---|
| `title` | string | Required, not blank, at most 200 characters. Stored trimmed. |
| `lines` | array | 1 to 50 lines. |
| `lines[].description` | string | Required, not blank, at most 500 characters. Stored trimmed. |
| `lines[].amountCents` | integer | 1 to 1000000 (10,000.00), in the smallest unit of the organization's currency. |

### Reject: body

| Field | Type | Rules |
|---|---|---|
| `reason` | string | Required, not blank, at most 1000 characters. Stored trimmed. |

### Success: the claim, bare

```json
{
  "id": "exp_01J...",
  "title": "Conference trip",
  "lines": [
    { "description": "Train tickets", "amountCents": 8450 },
    { "description": "Hotel, 2 nights", "amountCents": 31000 }
  ],
  "totalCents": 39450,
  "status": "submitted",
  "submittedAt": "2026-12-10T09:00:00Z",
  "createdAt": "2026-12-09T17:20:00Z",
  "updatedAt": "2026-12-10T09:00:00Z"
}
```

`decidedBy`, `decidedAt`, `rejectionReason` and `paidAt` appear once they're set. `ETag` carries the version.

### Errors

| Status | `code` | When |
|---|---|---|
| 400 | `request.invalid` | A body rule above is broken; every bad field is listed |
| 403 | `request.forbidden` | Approve, reject or pay by someone who isn't an admin of the organization |
| 403 | `expense_claim.own_claim` | Approve or reject by the claim's author |
| 404 | `expense_claim.not_found` | Unknown, deleted, or another organization's claim |
| 409 | `expense_claim.status_conflict` | The claim's status doesn't allow the action, such as approving a draft |

## Promises

The rules every claim keeps, in whatever order the endpoints are called. Each sentence becomes a `Promise` in
`ExpenseClaim.Promises.cs` with exactly this wording, and a line in `promises.txt`. A refused action never changes the
claim: every "can't" promise below includes that.

**Always**

- its total is the sum of its lines
- it has 1 to 50 lines
- only a rejected claim has a rejection reason
- a decided claim says who decided and when
- nobody decides their own claim
- only a paid claim has a payment time

**Can't be undone**

- once it is decided, it is never back in draft or review
- once it is rejected, it is never paid
- once it is decided, its lines and total never change

**Per action**

| Action | Promises |
|---|---|
| Create | it starts as a draft · it keeps what was sent |
| Edit | a draft takes the new title and lines · only a draft can be edited |
| Submit | a draft goes to review, stamped now · submitting again changes nothing · a decided claim can't be submitted |
| Approve | a claim in review is approved by that admin, now · approving again keeps the first decision · nobody approves their own claim · a draft or rejected claim can't be approved |
| Reject | a claim in review is rejected with the reason given · rejecting again keeps the first decision · nobody rejects their own claim · a draft, approved or paid claim can't be rejected |
| Pay | an approved claim is paid, now · paying again changes nothing · only an approved claim is paid |

## Constraints and scope

- Every endpoint requires authentication and has its own feature flag.
- Follow the change loop: commit the files the build writes, including `operations.txt`, `promises.txt` and `api.json`.
- A migration is expected: a new `ExpenseClaims` table, with the lines stored as JSON.
- Out of scope: currencies, receipts and attachments, listing claims.

## Test cases

The promises above are checked by the build on generated inputs and sequences of actions; they need no example tests.
These cases cover what promises can't see: HTTP, access, tenancy and persistence.

| ID | Input | Expected |
|---|---|---|
| E1 | A member creates a claim | 201, `status: draft`, `totalCents` the sum, `Location` set |
| E2 | Another admin approves a submitted claim | 200, `status: approved`; a later `GET` shows it approved |
| E3 | The author, an admin, approves their own claim | 403 `expense_claim.own_claim`; a later `GET` shows it still submitted |
| E4 | A member who isn't an admin approves | 403 `request.forbidden` |
| E5 | An admin of another organization approves | 404 `expense_claim.not_found` |
| E6 | Approve a draft | 409 `expense_claim.status_conflict` |
| E7 | A body with 51 lines and a blank title | 400, with both `lines` and `title` listed |

Executable tests: `ExpenseClaim*CommandTests`; each test's display name starts with its case ID.
