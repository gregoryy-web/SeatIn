using MySqlConnector;

namespace SeatIn;

public class SignUpForm : Form
{
    private readonly TextBox txtFirstName = new();
    private readonly TextBox txtMiddleName = new();
    private readonly TextBox txtLastName = new();
    private readonly TextBox txtContact = new();
    private readonly ComboBox cboType = new();
    private readonly TextBox txtUser = new();
    private readonly TextBox txtPass = new();
    private readonly TextBox txtConfirm = new();
    private readonly CheckBox chkShow = new();
    private readonly Label lblError = new();

    public string CreatedUsername { get; private set; } = "";

    public SignUpForm()
    {
        Text = "SeatIn - Sign Up";
        ClientSize = new Size(440, 585);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Color.White;
        Font = Theme.Ui();

        Controls.Add(Theme.HeaderBand("Create your account", 70));

        int y = 90;

        // 3-column name row: First name | Middle name (opt.) | Last name
        int gap = 8;
        int colWidth = (376 - gap * 2) / 3;
        int x1 = 32;
        int x2 = x1 + colWidth + gap;
        int x3 = x2 + colWidth + gap;

        Controls.Add(new Label { Text = "First name", AutoSize = true, Location = new Point(x1, y) });
        txtFirstName.MaxLength = 100;
        txtFirstName.SetBounds(x1, y + 22, colWidth, 28);
        Controls.Add(txtFirstName);

        Controls.Add(new Label { Text = "Middle name (opt.)", AutoSize = true, Location = new Point(x2, y) });
        txtMiddleName.MaxLength = 100;
        txtMiddleName.SetBounds(x2, y + 22, colWidth, 28);
        Controls.Add(txtMiddleName);

        Controls.Add(new Label { Text = "Last name", AutoSize = true, Location = new Point(x3, y) });
        txtLastName.MaxLength = 100;
        txtLastName.SetBounds(x3, y + 22, colWidth, 28);
        Controls.Add(txtLastName);

        y += 60;

        // Mobile number row with +63- prefix box + editable digits box
        Controls.Add(new Label { Text = "Mobile number (e.g. 9171234567)", AutoSize = true, Location = new Point(32, y) });

        var txtPrefix = new TextBox
        {
            Text = "+63-",
            ReadOnly = true,
            TabStop = false,
            TextAlign = HorizontalAlignment.Center,
            BackColor = Color.FromArgb(245, 247, 250)
        };
        txtPrefix.SetBounds(32, y + 22, 52, 28);
        Controls.Add(txtPrefix);

        txtContact.MaxLength = 11; // allows up to 10 digits (e.g. 9171234567) or 09171234567 before trimming leading 0
        txtContact.SetBounds(32 + 52 + 6, y + 22, 376 - 52 - 6, 28);
        txtContact.KeyPress += (_, e) =>
        {
            if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar))
                e.Handled = true;
        };
        Controls.Add(txtContact);

        y += 60;

        void AddRow(string label, Control input)
        {
            Controls.Add(new Label { Text = label, AutoSize = true, Location = new Point(32, y) });
            input.SetBounds(32, y + 22, 376, 28);
            Controls.Add(input);
            y += 60;
        }

        cboType.DropDownStyle = ComboBoxStyle.DropDownList;
        cboType.Items.AddRange(Data.PassengerTypes);
        cboType.SelectedIndex = 0;
        AddRow("Passenger type (Student, Senior and PWD get 20% off)", cboType);

        txtUser.MaxLength = 20;
        AddRow("Username", txtUser);

        txtPass.UseSystemPasswordChar = true;
        txtPass.MaxLength = 64;
        AddRow("Password (8+ characters, letters and numbers)", txtPass);

        txtConfirm.UseSystemPasswordChar = true;
        txtConfirm.MaxLength = 64;
        AddRow("Confirm password", txtConfirm);

        chkShow.Text = "Show passwords";
        chkShow.AutoSize = true;
        chkShow.Location = new Point(32, y - 6);
        chkShow.CheckedChanged += (_, _) =>
        {
            txtPass.UseSystemPasswordChar = !chkShow.Checked;
            txtConfirm.UseSystemPasswordChar = !chkShow.Checked;
        };
        Controls.Add(chkShow);

        lblError.ForeColor = Theme.Danger;
        lblError.AutoSize = false;
        lblError.SetBounds(32, y + 22, 376, 36);
        Controls.Add(lblError);

        var btn = Theme.MakeButton("Create Account", (_, _) => DoSignUp(), true, 376, 42);
        btn.Location = new Point(32, y + 62);
        Controls.Add(btn);
        AcceptButton = btn;
    }

    private void DoSignUp()
    {
        lblError.Text = "";
        string firstName = txtFirstName.Text.Trim();
        string middleName = txtMiddleName.Text.Trim();
        string lastName = txtLastName.Text.Trim();
        string rawDigits = new string(txtContact.Text.Where(char.IsDigit).ToArray());
        if (rawDigits.StartsWith("0"))
            rawDigits = rawDigits[1..];

        string contact = $"+63-{rawDigits}";
        string user = txtUser.Text.Trim();
        string pass = txtPass.Text;

        string? err = ValidateNamePart(firstName, "First name", required: true)
                      ?? ValidateNamePart(middleName, "Middle name", required: false)
                      ?? ValidateNamePart(lastName, "Last name", required: true)
                      ?? ValidateMobileDigits(rawDigits)
                      ?? Rules.Username(user)
                      ?? Rules.Password(pass, user);

        if (err == null && pass != txtConfirm.Text)
            err = "The two passwords do not match.";

        if (err != null)
        {
            lblError.Text = err;
            return;
        }

        try
        {
            using var conn = Db.Open();
            using var tx = conn.BeginTransaction();
            try
            {
                using (var chk = Data.Cmd(conn, tx, "SELECT COUNT(*) FROM users WHERE username = @u", ("u", user)))
                {
                    if (Convert.ToInt32(chk.ExecuteScalar()) > 0)
                    {
                        tx.Rollback();
                        lblError.Text = "That username is already taken.";
                        return;
                    }
                }

                int userId;
                using (var ins = Data.Cmd(conn, tx,
                    "INSERT INTO users (username, password_hash, role) VALUES (@u, @h, 'Passenger')",
                    ("u", user), ("h", BCrypt.Net.BCrypt.HashPassword(pass))))
                {
                    ins.ExecuteNonQuery();
                    userId = (int)ins.LastInsertedId;
                }

                object middleValue = string.IsNullOrWhiteSpace(middleName)
                    ? DBNull.Value
                    : middleName;

                using (var pas = Data.Cmd(conn, tx,
                    @"INSERT INTO passenger (user_id, first_name, middle_name, last_name, contact_no, discount_type)
                      VALUES (@u, @fn, @mn, @ln, @c, @d)",
                    ("u", userId),
                    ("fn", firstName),
                    ("mn", middleValue),
                    ("ln", lastName),
                    ("c", contact),
                    ("d", cboType.Text)))
                {
                    pas.ExecuteNonQuery();
                }

                tx.Commit();
            }
            catch
            {
                try { tx.Rollback(); } catch (Exception) { }
                throw;
            }

            CreatedUsername = user;
            Audit.LogAnonymous("New passenger account registered: " + user);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
        {
            lblError.Text = "That username is already taken.";
        }
        catch (Exception)
        {
            lblError.Text = "We could not create your account right now. Please try again.";
        }
    }

    private static string? ValidateMobileDigits(string digits)
    {
        if (string.IsNullOrWhiteSpace(digits))
            return "Mobile number is required.";

        if (digits.Length != 10 || !digits.StartsWith("9"))
            return "Enter a valid 10-digit mobile number starting with 9 (e.g. 9171234567).";

        return null;
    }

    private static string? ValidateNamePart(string value, string label, bool required)
    {
        if (string.IsNullOrWhiteSpace(value))
            return required ? $"{label} is required." : null;

        if (value.Length < 2)
            return $"{label} must be at least 2 characters.";

        foreach (char ch in value)
        {
            if (!char.IsLetter(ch) && ch != ' ' && ch != '-' && ch != '.' && ch != '\'')
                return $"{label} contains invalid characters.";
        }

        return null;
    }
}