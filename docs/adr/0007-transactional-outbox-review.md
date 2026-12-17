# Review: transactional outbox

**The problem.** When a user signs up, we save the user and then send the confirmation email from memory. If the server stops or the mail server is down at that moment, the email is lost and nobody retries it.

**The proposal.** Save the event ("user created") in the database, in the same transaction as the user. A background dispatcher on every server picks up saved events, runs their handlers, and retries the ones that fail.

**The catch.** If a server stops after sending an email but before recording it, the email goes out twice. Only the newer link works.

## What changes

- **Events** hold IDs instead of whole entities, so they can be stored.
- **Handlers** return an error instead of only logging it. Temporary errors are retried; permanent ones, such as an invalid address, are given up on and kept for someone to look at.
- **Cache events** go away. The code that raises them updates the cache directly.
- **Clients** see no contract change.

## Your decisions

I recommend the first option in each. Under **Your answer**, write "all recommended", or list the numbers you'd change.

1. **Build or buy?** Build it here, to fit the generated code and errors as values. *Or use Wolverine: less code to own, but a second handler system.*
2. **Message broker?** Not yet, because no other app reads these events. *Or add one now, and run it in every environment.*
3. **How long to retry?** 15 tries, up to about 3 hours. *Or 10 tries, up to about 43 minutes.*
4. **Password reset and resent confirmation emails?** Stop retrying after 15 minutes, because a late one cancels any newer link. *Or retry them like the rest.*
5. **Keep a record of handled events?** For 7 days, without their data. *Or delete them at once.*
6. **Retrying events we gave up on?** With a command, `requeue-outbox`. *Or add an admin endpoint too.*
7. **Who do handlers run as?** No user, as today. *Or the user who raised the event, even if they've since been deactivated.*

**Your answer:**

## Order of work

1. Change events and handlers as above. Delivery stays the same.
2. Update the cache directly.
3. Add the outbox table and the dispatcher.
4. Add cleanup, `requeue-outbox` and metrics.

Full detail is in [ADR 0007](0007-transactional-outbox.md).
