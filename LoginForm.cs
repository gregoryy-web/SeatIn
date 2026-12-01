namespace SeatIn;

public class LoginForm : Form
{
    // Simple brute-force protection: 5 wrong attempts lock the form for 30 seconds.
    private static int failedAttempts;
    private static DateTime lockedUntil = DateTime.MinValue;

    private readonly TextBox txtUser = new();
    private readonly TextBox txtPass = new();
    private readonly CheckBox chkShow = new();
    private readonly Button btnLogin = new();
    private readonly Label lblError = new();

    public string Username { get; private set; } = "";

    public LoginForm()
    {
        Text = "SeatIn - Login";
        ClientSize = new Size(380, 440);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Color.White;
        Font = Theme.Ui();

        Controls.Add(Theme.HeaderBand("Welcome back", 70));

        var lblU = new Label { Text = "Username", AutoSize = true, Location = new Point(32, 98) };
        txtUser.SetBounds(32, 122, 316, 28);
        txtUser.MaxLength = 20;

        var lblP = new Label { Text = "Password", AutoSize = true, Location = new Point(32, 162) };
        txtPass.SetBounds(32, 186, 316, 28);
        txtPass.UseSystemPasswordChar = true;
        txtPass.MaxLength = 64;

        chkShow.Text = "Show password";
        chkShow.AutoSize = true;
        chkShow.Location = new Point(32, 220);
        chkShow.CheckedChanged += (_, _) => txtPass.UseSystemPasswordChar = !chkShow.Checked;

        lblError.ForeColor = Theme.Primary;
        lblError.AutoSize = false;
        lblError.SetBounds(32, 250, 316, 40);

        btnLogin.Text = "Login";
        btnLogin.SetBounds(32, 296, 316, 42);
        Theme.StyleButton(btnLogin, true);
        btnLogin.Click += (_, _) => DoLogin();

        var link = new LinkLabel
        {
            Text = "No account yet? Sign up",
            AutoSize = true,
            LinkColor = Theme.Primary,
            ActiveLinkColor = Theme.PrimaryDark,
            Location = new Point(32, 356)
        };
        link.LinkClicked += (_, _) =>
        {
            using var f = new SignUpForm();
            if (f.ShowDialog(this) == DialogResult.OK)
            {
                txtUser.Text = f.CreatedUsername;
                txtPass.Clear();
                lblError.ForeColor = Color.SeaGreen;
                lblError.Text = "Account created. Please log in.";
                txtPass.Focus();
            }
        };

        AcceptButton = btnLogin;
        Controls.AddRange(new Control[] { lblU, txtUser, lblP, txtPass, chkShow, lblError, btnLogin, link });
    }

    private void DoLogin()
    {
        lblError.ForeColor = Theme.Primary;
        lblError.Text = "";

        if (DateTime.Now < lockedUntil)
        {
            int secs = (int)Math.Ceiling((lockedUntil - DateTime.Now).TotalSeconds);
            lblError.Text = "Too many attempts. Try again in " + secs + " seconds.";
            return;
        }

        string user = txtUser.Text.Trim();
        string pass = txtPass.Text;

        // Input validation
        if (user.Length == 0 || pass.Length == 0)
        {
            lblError.Text = "Please enter your username and password.";
            return;
        }

        try
        {
            using var conn = Db.Open();
            // Parameterized query prevents SQL injection
            using var cmd = Data.Cmd(conn, null,
                @"SELECT u.user_id, u.password_hash, u.role, p.passenger_id, p.full_name, p.discount_type
                  FROM users u LEFT JOIN passenger p ON p.user_id = u.user_id
                  WHERE u.username = @u LIMIT 1", ("u", user));
            using var rd = cmd.ExecuteReader();

            if (rd.Read() && BCrypt.Net.BCrypt.Verify(pass, rd.GetString(1)))
            {
                Session.UserId = Convert.ToInt32(rd.GetValue(0));
                Session.Username = user;
                Session.Role = rd.GetString(2);
                Session.PassengerId = rd.IsDBNull(3) ? null : Convert.ToInt32(rd.GetValue(3));
                Session.FullName = rd.IsDBNull(4) ? user : rd.GetString(4);
                Session.DiscountType = rd.IsDBNull(5) ? "Regular" : rd.GetString(5);
                Username = user;
                failedAttempts = 0;
                rd.Close();

                Audit.Log("Login successful");
                DialogResult = DialogResult.OK;
                Close();
            }
            else
            {
                rd.Close();
                failedAttempts++;
                Audit.LogAnonymous("Failed login attempt for '" + (user.Length > 30 ? user.Substring(0, 30) : user) + "'");
                if (failedAttempts >= 5)
                {
                    failedAttempts = 0;
                    lockedUntil = DateTime.Now.AddSeconds(30);
                    lblError.Text = "Too many failed attempts. Login is locked for 30 seconds.";
                }
                else
                {
                    lblError.Text = "Invalid username or password.";
                }
            }
        }
        catch (Exception)
        {
            lblError.Text = "Cannot connect right now. Please try again.";
        }
    }
}
