namespace SeatIn;

/// <summary>The passenger's own app after login (the landing page is no longer shown).</summary>
public class PassengerForm : ShellForm
{
    public PassengerForm() : base("Passenger Portal")
    {
        Session.RequireLogin();
        AddPage("Book a Trip", "Pick a trip, choose your seat and pay to get your digital ticket.", () => new BookTripPanel());
        AddPage("My Bookings", "Pay, change seat, cancel or print your tickets.", () => new MyBookingsPanel());
    }
}
