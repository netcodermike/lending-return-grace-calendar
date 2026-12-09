# Lending Return Grace Calendar

Compute a synthetic tool library’s return deadlines after excluding specified closed dates.

![Excerpt of the sample command output](docs/demo.webp)

## Run

Install the .NET 8 SDK and run these commands from the repository root.

```sh
dotnet build --nologo -c Release
dotnet bin/Release/net8.0/App.dll sample.json
```

Add `--summary` after the input path for a readable terminal report.

## Input and deadline rules

List regular `closedWeekdays` by their full English names and one-off `closedDates` as `YYYY-MM-DD`. Each item in `checkouts` needs a distinct `id`, an open `checkout` date, `loanOpenDays` from 1 to 3650, and `graceOpenDays` from 0 to 3650.

The first loan day is the first open date after checkout. The grace period starts on the first open date after the return deadline. Zero grace days make the grace deadline equal to the return deadline. A date that is closed both weekly and explicitly counts as one closure. The report includes both deadlines and the number of closures skipped in each calculation.

Set an optional top-level `asOf` date to see which checkouts are upcoming, on loan, due today, in grace, or past grace on that date. The due date takes precedence when no grace period is configured. A checkout is in grace through the grace deadline, including intervening days when the library is closed. Leave out `asOf` to get the deadline report alone.

The example uses invented checkouts and a synthetic closure calendar.


## Verify

After building, run `python check.py` with Python 3.11 or newer.
The checks cover the sample, edge cases, and invalid inputs.
