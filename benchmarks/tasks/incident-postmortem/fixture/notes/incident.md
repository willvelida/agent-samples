# Raw notes, 9 December 2026

All times are Sydney time (UTC+11).

- 14:05 Priya Nair deployed release 418 of the ticket API. It lowered the database connection limit from 100 to 10.
- 14:09 Customers start to see "Something went wrong" when they submit a ticket.
- 14:31 First alert, from the support inbox. No monitoring alert fired.
- 14:40 On-call joins. Looks at the network first.
- 14:52 Database connections found at the limit.
- 14:56 Rolled back to release 417. Errors stop.
- About 1,240 ticket submissions failed. We do not know how many people that was.
- One customer, dana.lee@example.com, sent her ticket nine times.
- Sam in the chat: "Priya should have been more careful."
- The limit was in a config file that the review tool hides by default.
