# Pricing rules

- An order of 100.00 or more gets 10% off.
- An order of 500.00 or more gets 20% off, instead of 10%.
- The final price is rounded to 2 decimal places. Halves are rounded away from zero, so 10.125 becomes 10.13.
- A negative amount is not valid. Reject it with `ArgumentOutOfRangeException`.
