using MySqlConnector;

namespace SeatIn;

public class LoginForm : Form
{
    private readonly TextBox txtUser = new();
    private readonly TextBox txtPass = new();
    private readonly Button btnLogin = new();
    private readonly Label lblError = new();

    public string Username { get; private set; } = "";
    public string Role { get; private set; } = "";

    public LoginForm()
    {
        Text = "SeatIn - Login";
        ClientSize = new Size(360, 270);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Color.White;
        Font = new Font("Segoe UI", 10);

        var title = new Label
        {
            Text = "Login",
            Font = new Font("Segoe UI", 18, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(28, 20)
        };
        var lblU = new Label { Text = "Username", AutoSize = true, Location = new Point(30, 72) };
        txtUser.SetBounds(30, 94, 300, 28);
        var lblP = new Label { Text = "Password", AutoSize = true, Location = new Point(30, 130) };
        txtPass.SetBounds(30, 152, 300, 28);
        txtPass.UseSystemPasswordChar = true;

        lblError.ForeColor = Color.Black;
        lblError.AutoSize = true;
        lblError.Location = new Point(30, 186);

        btnLogin.Text = "Login";
        btnLogin.SetBounds(30, 214, 300, 38);
        btnLogin.BackColor = Color.Black;
        btnLogin.ForeColor = Color.White;
        btnLogin.FlatStyle = FlatStyle.Flat;
        btnLogin.Click += (_, _) => DoLogin();

        AcceptButton = btnLogin;
        Controls.AddRange(new Control[] { title, lblU, txtUser, lblP, txtPass, lblError, btnLogin });
    }

    private void DoLogin()
    {
        lblError.Text = "";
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
            using var cmd = new MySqlCommand(
                "SELECT password_hash, role FROM users WHERE username = @u", conn);
            cmd.Parameters.AddWithValue("u", user);
            using var rd = cmd.ExecuteReader();

            if (rd.Read() && BCrypt.Net.BCrypt.Verify(pass, rd.GetString(0)))
            {
                Username = user;
                Role = rd.GetString(1);
                DialogResult = DialogResult.OK;
                Close();
            }
            else
            {
                lblError.Text = "Invalid username or password.";
            }
        }
        catch (Exception)
        {
            // Friendly message only, no SQL or connection details shown
            lblError.Text = "Cannot connect right now. Please try again.";
        }
    }
}