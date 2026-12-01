using MySqlConnector;

namespace SeatIn;

public class SignUpForm : Form
{
    private readonly TextBox txtName = new();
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
        ClientSize = new Size(400, 585);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Color.White;
        Font = Theme.Ui();

        Controls.Add(Theme.HeaderBand("Create your account", 70));

        int y = 90;
        void AddRow(string label, Control input)
        {
            Controls.Add(new Label { Text = label, AutoSize = true, Location = new Point(32, y) });
            input.SetBounds(32, y + 22, 336, 28);
            Controls.Add(input);
            y += 60;
        }

        txtName.MaxLength = 100;
        AddRow("Full name", txtName);
        txtContact.MaxLength = 13;
        AddRow("Mobile number (e.g. 09171234567)", txtContact);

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

        lblError.ForeColor = Theme.Primary;
        lblError.AutoSize = false;
        lblError.SetBounds(32, y + 22, 336, 36);
        Controls.Add(lblError);

        var btn = Theme.MakeButton("Create Account", (_, _) => DoSignUp(), true, 336, 42);
        btn.Location = new Point(32, y + 62);
        Controls.Add(btn);
        AcceptButton = btn;
    }

    private void DoSignUp()
    {
        lblError.Text = "";
        string name = txtName.Text.Trim();
        string contact = txtContact.Text.Trim();
        string user = txtUser.Text.Trim();
        string pass = txtPass.Text;

        string? err = Rules.FullName(name)
                      ?? Rules.Contact(contact)
                      ?? Rules.Username(user)
                      ?? Rules.Password(pass, user);
        if (err == null && pass != txtConfirm.Text) err = "The two passwords do not match.";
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

                using (var pas = Data.Cmd(conn, tx,
                    "INSERT INTO passenger (user_id, full_name, contact_no, discount_type) VALUES (@u, @n, @c, @d)",
                    ("u", userId), ("n", name), ("c", contact), ("d", cboType.Text)))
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
}
