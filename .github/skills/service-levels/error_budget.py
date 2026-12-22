"""Turns an SLO into an error budget and burn-rate alert thresholds.

Example: python error_budget.py --slo 99.9 --days 30 --requests 500000
"""

import argparse

# (share of budget spent, long window in hours, short window, response)
WINDOWS = [(0.02, 1, "5 minutes", "page"), (0.05, 6, "30 minutes", "page"), (0.10, 72, "6 hours", "ticket")]


def budget_minutes(slo, days):
    return (1 - slo / 100) * days * 24 * 60


def burn_rate(share, window_hours, days):
    """The rate that spends `share` of the budget within the window."""
    return share * days * 24 / window_hours


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--slo", type=float, required=True, help="target in percent, such as 99.9")
    parser.add_argument("--days", type=int, default=30)
    parser.add_argument("--requests", type=int, help="valid requests expected in the period")
    args = parser.parse_args()
    if not 0 < args.slo < 100:
        parser.error("--slo must be between 0 and 100; 100% leaves no error budget")

    print(f"SLO {args.slo}% over {args.days} days")
    print(f"Error budget: {budget_minutes(args.slo, args.days):.1f} minutes of full outage")
    if args.requests:
        print(f"              {args.requests * (1 - args.slo / 100):,.0f} failed requests of {args.requests:,}")
    print("\nAlert when BOTH windows exceed the error rate:")
    for share, hours, short, response in WINDOWS:
        rate = burn_rate(share, hours, args.days)
        error_rate = rate * (100 - args.slo)
        note = "" if error_rate <= 100 else "  (above 100%: cannot fire; use another alert)"
        print(f"  {response:<6} burn {rate:>5.1f}x  error rate > {error_rate:.3g}%  over {hours} h and {short}{note}")


if __name__ == "__main__":
    main()
