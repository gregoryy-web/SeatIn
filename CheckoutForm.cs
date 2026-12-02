namespace SeatIn;

/// <summary>
/// The SeatInPay checkout window (simulated GCash / MariBank wallet login):
/// mobile number, SMS code, PIN, result. Always labelled as a simulation.
/// </summary>
public class CheckoutForm : Form
{
    private GatewayTxn txn;
    private readonly string provider;
    private readonly Color accent;

    private readonly Panel step1 = new() { Dock = DockStyle.Fill, BackColor = Color.White };
    private readonly Panel step2 = new() { Dock = DockStyle.Fill, BackColor = Color.White };
    private readonly Panel step3 = new() { Dock = DockStyle.Fill, BackColor = Color.White };
    private readonly Panel step4 = new() { Dock = DockStyle.Fill, BackColor = Color.White };

    private readonly TextBox txtMobile = new();
    private readonly TextBox txtOtp = new();
    private readonly TextBox txtPin = new();
    private readonly Label err1 = new();
    private readonly Label err2 = new();
    private readonly Label err3 = new();
    private readonly Label lblSms = new();
    private readonly Label lblWho = new();
    private readonly Label lblBalance = new();
    private readonly Label lblExpires = new();
    private readonly Label lblTxn = new();
    private readonly Label lblResultIcon = new();
    private readonly Label lblResultTitle = new();
    private readonly Label lblResultMsg = new();
    private readonly Button btnResend;
    private readonly Button btnPay;
    private readonly Button btnAgain;
    private readonly Button btnDone;
    private Button btnNext = null!;
    private Button btnVerify = null!;
    private readonly System.Windows.Forms.Timer tick = new() { Interval = 1000 };

    private DateTime started = DateTime.Now;
    private DateTime lastOtp = DateTime.MinValue;
    private string mobile = "";
    private bool closedByResult;

    public string? TicketNo { get; private set; }

    /// <summary>Opens a checkout for the booking. Returns the ticket number, or null if nothing was paid.</summary>
    public static string? Run(IWin32Window? owner, int reservationId, string provider)
    {
        GatewayTxn t;
        using (var conn = Db.Open())
            t = PayGateway.CreateTransaction(conn, reservationId, provider);

        using var f = new CheckoutForm(t);
        f.ShowDialog(owner);
        return f.TicketNo;
    }

    private CheckoutForm(GatewayTxn txn)
    {
        this.txn = txn;
        provider = txn.Provider;
        accent = provider == "MariBank" ? Color.FromArgb(240, 100, 20) : Color.FromArgb(0, 105, 255);

        Text = "SeatInPay - " + provider;
        ClientSize = new Size(460, 700);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Color.White;
        Font = Theme.Ui();

        btnResend = Theme.MakeButton("Resend code", (_, _) => OnResend(), false, 150, 42);
        btnPay = Theme.MakeButton("Pay", (_, _) => OnPay(), true, 392, 46);
        btnAgain = Theme.MakeButton("Try again", (_, _) => OnTryAgain(), true, 392, 46);
        btnDone = Theme.MakeButton("Done", (_, _) => { DialogResult = DialogResult.OK; }, true, 392, 46);

        BuildChrome();
        BuildStep1();
        BuildStep2();
        BuildStep3();
        BuildStep4();
        ShowStep(step1);

        tick.Tick += (_, _) => OnTick();
        tick.Start();
        FormClosing += (_, _) => OnClosing();
    }

    // ------------------------------------------------------------------ layout
    private void BuildChrome()
    {
        var host = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
        host.Controls.Add(step1);
        host.Controls.Add(step2);
        host.Controls.Add(step3);
        host.Controls.Add(step4);

        var summary = new Panel { Dock = DockStyle.Top, Height = 112, BackColor = Theme.Surface };
        summary.Controls.Add(new Label
        {
            Text = "Pay to SeatIn Terminal",
            ForeColor = Theme.Muted,
            AutoSize = true,
            Location = new Point(34, 12)
        });
        summary.Controls.Add(new Label
        {
            Text = "PHP " + txn.Amount.ToString("N2"),
            Font = Theme.Ui(22, true),
            ForeColor = Theme.Text,
            AutoSize = true,
            Location = new Point(32, 30)
        });
        summary.Controls.Add(new Label
        {
            Text = "Booking " + txn.BookingRef,
            ForeColor = Theme.Muted,
            AutoSize = true,
            Location = new Point(34, 78)
        });
        lblExpires.ForeColor = Theme.Muted;
        lblExpires.AutoSize = true;
        lblExpires.Location = new Point(300, 14);
        summary.Controls.Add(lblExpires);

        var banner = new Label
        {
            Text = "SIMULATION  -  no real money is moved",
            Dock = DockStyle.Top,
            Height = 26,
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Theme.SeatHold,
            ForeColor = Color.FromArgb(110, 70, 0),
            Font = Theme.Ui(9, true)
        };

        var header = new Panel { Dock = DockStyle.Top, Height = 64, BackColor = accent };
        header.Controls.Add(new Label
        {
            Text = provider,
            Font = Theme.Ui(18, true),
            ForeColor = Color.White,
            AutoSize = true,
            Location = new Point(22, 16)
        });
        header.Controls.Add(new Label
        {
            Text = "SeatInPay Sandbox",
            ForeColor = Color.FromArgb(235, 240, 255),
            AutoSize = true,
            Location = new Point(316, 22)
        });

        var footer = new Label
        {
            Text = "Transaction " + txn.TxnRef,
            Dock = DockStyle.Bottom,
            Height = 28,
            ForeColor = Theme.Muted,
            Font = Theme.Ui(8.5f),
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Theme.Surface
        };
        lblTxn.Text = txn.TxnRef;

        Controls.Add(host);
        Controls.Add(footer);
        Controls.Add(summary);
        Controls.Add(banner);
        Controls.Add(header);
    }

    private static Label Title(string text) => new Label
    {
        Text = text,
        Font = Theme.Ui(15, true),
        AutoSize = true,
        Location = new Point(34, 20)
    };

    private static Label Sub(string text, int y) => new Label
    {
        Text = text,
        ForeColor = Theme.Muted,
        AutoSize = false,
        Bounds = new Rectangle(34, y, 392, 40)
    };

    private static void StyleError(Label l, int y)
    {
        l.ForeColor = Theme.Danger;
        l.AutoSize = false;
        l.Bounds = new Rectangle(34, y, 392, 44);
    }

    private void BuildStep1()
    {
        step1.Controls.Add(Title("Log in to " + provider));
        step1.Controls.Add(Sub("Enter the mobile number of your " + provider + " account.", 56));
        step1.Controls.Add(new Label { Text = "Mobile number", AutoSize = true, Location = new Point(34, 108) });
        txtMobile.SetBounds(34, 132, 392, 32);
        txtMobile.Font = Theme.Ui(13);
        txtMobile.MaxLength = 13;
        step1.Controls.Add(txtMobile);
        StyleError(err1, 176);
        step1.Controls.Add(err1);

        var next = Theme.MakeButton("Next", (_, _) => OnMobile(), true, 392, 46);
        next.Location = new Point(34, 228);
        btnNext = next;
        step1.Controls.Add(next);
        step1.Controls.Add(new Label
        {
            Text = "Demo wallets:  GCash 09171234567 (PIN 1234)\n" +
                   "MariBank 09191234567 (PIN 123456)\n" +
                   "More demo wallets are in the admin Payments tab.",
            ForeColor = Theme.Muted,
            Font = Theme.Ui(9),
            AutoSize = false,
            Bounds = new Rectangle(34, 296, 392, 64)
        });
    }

    private void BuildStep2()
    {
        step2.Controls.Add(Title("Enter the code"));
        step2.Controls.Add(Sub("We sent a 6-digit code by SMS.", 56));

        // simulated phone notification
        var toast = new Panel { Bounds = new Rectangle(34, 98, 392, 104), BackColor = Color.FromArgb(34, 40, 56) };
        toast.Controls.Add(new Label
        {
            Text = "Messages  -  now",
            ForeColor = Color.FromArgb(160, 172, 200),
            Font = Theme.Ui(8.5f),
            AutoSize = true,
            Location = new Point(12, 8)
        });
        lblSms.ForeColor = Color.White;
        lblSms.AutoSize = false;
        lblSms.Bounds = new Rectangle(12, 28, 368, 70);
        toast.Controls.Add(lblSms);
        step2.Controls.Add(toast);

        txtOtp.SetBounds(34, 226, 392, 40);
        txtOtp.Font = Theme.Ui(18, true);
        txtOtp.TextAlign = HorizontalAlignment.Center;
        txtOtp.MaxLength = 6;
        step2.Controls.Add(txtOtp);
        StyleError(err2, 276);
        step2.Controls.Add(err2);

        var verify = Theme.MakeButton("Verify", (_, _) => OnVerify(), true, 230, 46);
        btnVerify = verify;
        verify.Location = new Point(34, 332);
        btnResend.Location = new Point(276, 334);
        step2.Controls.Add(verify);
        step2.Controls.Add(btnResend);
    }

    private void BuildStep3()
    {
        step3.Controls.Add(Title("Confirm payment"));
        lblWho.Font = Theme.Ui(11, true);
        lblWho.AutoSize = true;
        lblWho.Location = new Point(34, 62);
        lblBalance.ForeColor = Theme.Muted;
        lblBalance.AutoSize = true;
        lblBalance.Location = new Point(34, 90);
        step3.Controls.Add(lblWho);
        step3.Controls.Add(lblBalance);

        step3.Controls.Add(new Label { Text = "Enter your PIN", AutoSize = true, Location = new Point(34, 140) });
        txtPin.SetBounds(34, 164, 392, 36);
        txtPin.Font = Theme.Ui(16);
        txtPin.UseSystemPasswordChar = true;
        txtPin.TextAlign = HorizontalAlignment.Center;
        step3.Controls.Add(txtPin);
        StyleError(err3, 212);
        step3.Controls.Add(err3);

        btnPay.Location = new Point(34, 268);
        step3.Controls.Add(btnPay);
    }

    private void BuildStep4()
    {
        lblResultIcon.Font = Theme.Ui(40, true);
        lblResultIcon.AutoSize = false;
        lblResultIcon.TextAlign = ContentAlignment.MiddleCenter;
        lblResultIcon.Bounds = new Rectangle(34, 24, 392, 70);
        lblResultTitle.Font = Theme.Ui(16, true);
        lblResultTitle.AutoSize = false;
        lblResultTitle.TextAlign = ContentAlignment.MiddleCenter;
        lblResultTitle.Bounds = new Rectangle(34, 100, 392, 34);
        lblResultMsg.AutoSize = false;
        lblResultMsg.ForeColor = Theme.Muted;
        lblResultMsg.TextAlign = ContentAlignment.TopCenter;
        lblResultMsg.Bounds = new Rectangle(34, 142, 392, 90);
        btnAgain.Location = new Point(34, 250);
        btnDone.Location = new Point(34, 250);
        step4.Controls.AddRange(new Control[] { lblResultIcon, lblResultTitle, lblResultMsg, btnAgain, btnDone });
    }

    private void ShowStep(Panel p)
    {
        foreach (var s in new[] { step1, step2, step3, step4 })
            s.Visible = ReferenceEquals(s, p);
        p.BringToFront();
        AcceptButton = ReferenceEquals(p, step1) ? btnNext
                     : ReferenceEquals(p, step2) ? btnVerify
                     : ReferenceEquals(p, step3) ? btnPay
                     : (btnDone.Visible ? btnDone : btnAgain);
    }

    // ------------------------------------------------------------------ actions
    private void Guard(Label errLabel, Action action)
    {
        errLabel.Text = "";
        try
        {
            action();
        }
        catch (GatewayFailedException ex)
        {
            ShowFailure(ex.Message);
        }
        catch (UserException ex)
        {
            errLabel.Text = ex.Message;
        }
        catch (UnauthorizedAccessException)
        {
            errLabel.Text = "You do not have permission to pay for this booking.";
        }
        catch (Exception)
        {
            errLabel.Text = "Something went wrong. Please try again.";
        }
    }

    private void SendCode()
    {
        using var conn = Db.Open();
        string otp = PayGateway.RequestOtp(conn, txn.TxnId, mobile);
        string masked = mobile.Length >= 8 ? mobile.Substring(0, 4) + "***" + mobile.Substring(mobile.Length - 4) : mobile;
        lblSms.Text = provider + " to " + masked + ":\nYour SeatInPay code is " + otp +
                      ". It expires in " + PayGateway.OtpMinutes + " minutes. Never share this code.";
        lastOtp = DateTime.Now;
    }

    private void OnMobile() => Guard(err1, () =>
    {
        mobile = PayGateway.NormalizeMobile(txtMobile.Text);
        SendCode();
        txtOtp.Clear();
        ShowStep(step2);
        txtOtp.Focus();
    });

    private void OnResend() => Guard(err2, () =>
    {
        SendCode();
        txtOtp.Clear();
    });

    private void OnVerify() => Guard(err2, () =>
    {
        using var conn = Db.Open();
        PayGateway.VerifyOtp(conn, txn.TxnId, txtOtp.Text);
        WalletInfo w = PayGateway.GetWallet(conn, txn.TxnId);
        string first = w.OwnerName.Split(' ')[0];
        lblWho.Text = first + " " + (w.OwnerName.Contains(' ') ? w.OwnerName.Split(' ')[^1].Substring(0, 1) + "." : "");
        lblBalance.Text = w.Mobile.Substring(0, Math.Min(4, w.Mobile.Length)) + "***" +
                          w.Mobile.Substring(Math.Max(0, w.Mobile.Length - 4)) + "   |   Balance PHP " + w.Balance.ToString("N2");
        btnPay.Text = "Pay PHP " + txn.Amount.ToString("N2");
        txtPin.MaxLength = PayGateway.PinLength(provider);
        txtPin.Clear();
        ShowStep(step3);
        txtPin.Focus();
    });

    private void OnPay() => Guard(err3, () =>
    {
        using var conn = Db.Open();
        string ticket = PayGateway.Pay(conn, txn.TxnId, txtPin.Text);
        TicketNo = ticket;
        Audit.Log("SeatInPay " + provider + " payment " + txn.TxnRef + " succeeded, ticket " + ticket);
        ShowSuccess();
    });

    private void ShowSuccess()
    {
        closedByResult = true;
        tick.Stop();
        lblResultIcon.Text = "\u2714";
        lblResultIcon.ForeColor = Theme.SeatFree;
        lblResultTitle.Text = "Payment successful";
        lblResultTitle.ForeColor = Theme.SeatFree;
        lblResultMsg.Text = "PHP " + txn.Amount.ToString("N2") + " was paid with " + provider + ".\n" +
                            "Transaction " + txn.TxnRef + "\nYour ticket is ready.";
        btnAgain.Visible = false;
        btnDone.Visible = true;
        ShowStep(step4);
    }

    private void ShowFailure(string message)
    {
        closedByResult = true;
        tick.Stop();
        lblResultIcon.Text = "\u2716";
        lblResultIcon.ForeColor = Theme.Danger;
        lblResultTitle.Text = "Payment failed";
        lblResultTitle.ForeColor = Theme.Danger;
        lblResultMsg.Text = message;
        btnDone.Visible = false;
        btnAgain.Visible = true;
        ShowStep(step4);
    }

    private void OnTryAgain() => Guard(err1, () =>
    {
        using var conn = Db.Open();
        txn = PayGateway.CreateTransaction(conn, txn.ReservationId, provider);
        started = DateTime.Now;
        closedByResult = false;
        foreach (var l in Controls.OfType<Label>())
            if (l.Dock == DockStyle.Bottom) l.Text = "Transaction " + txn.TxnRef;
        txtPin.Clear();
        txtOtp.Clear();
        tick.Start();
        ShowStep(step1);
    });

    private void OnTick()
    {
        int left = PayGateway.CheckoutMinutes * 60 - (int)(DateTime.Now - started).TotalSeconds;
        if (left < 0) left = 0;
        lblExpires.Text = "Expires in " + (left / 60) + ":" + (left % 60).ToString("D2");

        int wait = PayGateway.OtpResendSeconds - (int)(DateTime.Now - lastOtp).TotalSeconds;
        btnResend.Enabled = wait <= 0;
        btnResend.Text = wait > 0 ? "Resend in " + wait + "s" : "Resend code";
    }

    private void OnClosing()
    {
        tick.Stop();
        if (closedByResult) return;
        try
        {
            using var conn = Db.Open();
            PayGateway.CancelTransaction(conn, txn.TxnId);
        }
        catch (Exception)
        {
            // the checkout simply times out
        }
    }
}
