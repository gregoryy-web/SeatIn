# SeatIn – setup and rubric coverage

## Run it
1. Start **MySQL** in XAMPP.
2. Put these files in your existing SeatIn project folder (replace the old ones) and keep your `Images\` folder (hero.jpg, about.jpg).
3. Build and run (`dotnet run` or F5 in Visual Studio). No SQL script is needed: on first run the app creates the `seatin` database, all 10 tables from your ERD, an admin account and sample routes, vehicles and trips.
   - If you already created `seatin` tables by hand with a different structure, drop the `seatin` database in phpMyAdmin first.
4. Log in as **admin / Admin@123** (change it after the demo) or click **Sign Up** to create a passenger.

## How the app flows
- **Landing page** (guests only): browse live trips, Login, Sign Up. No images are used any more.
- **After login** the landing page hides and a dedicated window opens (closing it logs out):
  - Passenger Portal: *Book a Trip* (trips + bus seat map + payment) and *My Bookings* (search, pay, view/print ticket, change seat, cancel).
  - Admin Console: sidebar with Dashboard, Trips, Bookings, Routes and Vehicles, Reports, Backup and Restore, Audit Log.
- Seats are labelled like the mockup (1A, 1B, 1C, 1D, 2A ...). Booking statuses: Pending = reserved/unpaid, Paid = confirmed, Cancelled, Expired.
- Delete `ImagePanel.cs`, `MyBookingsForm.cs` and `BookingForm.cs` from your folder if they are still there (replaced by `SeatPicker.cs`, `MyBookingsPanel.cs`, `WalkInForm.cs`).

## Payments: SeatInPay (simulated gateway)
GCash, MariBank and Cash. GCash and MariBank go through **SeatInPay**, our own simulated gateway with its own
wallets and transaction ledger. It follows the same steps as a real wallet, but **no real money moves** and every
window says so.

Customer flow: choose GCash or MariBank > enter the wallet mobile number > receive an SMS code (shown in a simulated
phone notification) > enter the code > enter the PIN > payment succeeds or fails > ticket.

What the gateway checks: unknown account, wrong or expired SMS code (3 tries), wrong PIN (3 tries), insufficient
balance, checkout timeout (10 minutes), resend limit (30 seconds). The debit, the ledger entry and the ticket happen in
one database transaction, so a failed payment never leaves a half-paid booking. Cancelling a paid booking or a trip
refunds the wallet.

Demo wallets (created on first run):

| Provider | Mobile | PIN | Balance |
|---|---|---|---|
| GCash | 09171234567 | 1234 | 10,000 |
| GCash | 09181112222 | 4321 | 150 (try an expensive trip to see "insufficient balance") |
| MariBank | 09191234567 | 123456 | 10,000 |
| MariBank | 09201112222 | 654321 | 100 |

Admin > **Payments** shows every transaction (search and filter), the totals, and the wallets (Top Up, Add Wallet).
Cash: the passenger holds a seat for 30 minutes and pays at the counter; the admin presses **Accept Cash** in Bookings.
Walk-in tickets can be paid by Cash, GCash or MariBank.

Be upfront in your defense: this is a simulation of a payment gateway. A production system would call a licensed
provider (PayMongo, Maya, HitPay) from a backend server.

## Rubric map
| # | Criteria | Where |
|---|----------|-------|
| 1 | Design, UI, TPS | Red theme (`Theme.cs`), landing page, role-based menus, input validation |
| 2 | Create | Sign up, online reservation, walk-in ticket, add trip/route/vehicle |
| 3 | Retrieve | Trip grid, seat map, My Bookings, admin grids, dashboard |
| 4 | Update | Update trip, update booking, edit route/vehicle, dispatch, cancel |
| 5 | Archive/Delete | Archive and Restore with confirmation (`is_archived`, nothing is deleted) |
| 6 | Search/Filter | Text search, type/status/date filters, click-header sorting |
| 7 | Backup | Admin > Backup & Restore > Create Backup (.sql, verified after writing) |
| 8 | Restore | File validation, automatic safety copy, auto-rollback on failure |
| 9 | Reports | Trip Manifest, Sales Report, Passenger List, Digital Ticket (print preview / PDF) |
| 10 | Security/Errors | BCrypt, parameterized SQL, role checks, login lockout, audit log, friendly errors |

## Crystal Reports note
Real SAP Crystal Reports needs .NET Framework 4.8, the SAP runtime and `.rpt` files, and does not run on net8.0.
The reports here are built from the same queries in `ReportService.cs` (each returns a `DataTable`).
If your instructor requires an actual `.rpt`, retarget to `net48`, add a CrystalReportViewer and bind `rpt.SetDataSource(table)`.

## Notes
- A seat is held 10 minutes; a timer in the landing page releases expired holds every minute.
- Payment is simulated (no real gateway).
