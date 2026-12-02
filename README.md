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
