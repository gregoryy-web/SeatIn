using System.Data;
using System.Globalization;
using System.Text;

namespace SeatIn;

/// <summary>Admin: SeatInPay transaction ledger and demo wallets (view, top up, add).</summary>
public class GatewayPanel : UserControl, IRefreshable
{
    private readonly TextBox txtSearch = new() { Width = 200 };
    private readonly ComboBox cboProvider = new() { Width = 110, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox cboStatus = new() { Width = 120, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Label lblTotals = new() { AutoSize = true, ForeColor = Theme.PrimaryDark, Margin = new Padding(12, 8, 0, 0), Font = Theme.Ui(10, true) };
    private readonly DataGridView txnGrid = new() { Dock = DockStyle.Fill };
    private readonly DataGridView walletGrid = new() { Dock = DockStyle.Fill };

    public GatewayPanel()
    {
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        Font = Theme.Ui();
        cboProvider.Items.AddRange(new object[] { "All", "GCash", "MariBank" });
        cboProvider.SelectedIndex = 0;
        cboStatus.Items.AddRange(new object[] { "All", "Succeeded", "Failed", "Cancelled", "Expired", "Refunded", "Created", "OtpSent", "OtpVerified" });
        cboStatus.SelectedIndex = 0;
        Theme.StyleGrid(txnGrid);
        Theme.StyleGrid(walletGrid);

        // transactions (fills the space)
        var top = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 6, 12, 6) };
        var bar = Theme.Bar();
        bar.Padding = new Padding(0, 4, 0, 4);
        bar.Controls.Add(Theme.Lbl("Search"));
        bar.Controls.Add(txtSearch);
        bar.Controls.Add(Theme.Lbl("Provider"));
        bar.Controls.Add(cboProvider);
        bar.Controls.Add(Theme.Lbl("Status"));
        bar.Controls.Add(cboStatus);
        bar.Controls.Add(Theme.MakeButton("Search", (_, _) => RefreshData(), true, 100, 30));
        bar.Controls.Add(Theme.MakeButton("Reset", (_, _) =>
        {
            txtSearch.Clear();
            cboProvider.SelectedIndex = 0;
            cboStatus.SelectedIndex = 0;
            RefreshData();
        }, false, 90, 30));
        bar.Controls.Add(lblTotals);
        txtSearch.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { RefreshData(); e.SuppressKeyPress = true; }
        };
        top.Controls.Add(txnGrid);
        top.Controls.Add(bar);

        // wallets (bottom)
        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 250, Padding = new Padding(12, 6, 12, 12) };
        var wbar = Theme.Bar();
        wbar.Padding = new Padding(0, 4, 0, 4);
        wbar.Controls.Add(new Label
        {
            Text = "Demo wallets",
            Font = Theme.Ui(12, true),
            ForeColor = Theme.PrimaryDark,
            AutoSize = true,
            Margin = new Padding(0, 4, 18, 0)
        });
        wbar.Controls.Add(Theme.MakeButton("Top Up", (_, _) => TopUp(), true, 110, 30));
        wbar.Controls.Add(Theme.MakeButton("Add Wallet", (_, _) => AddWallet(), false, 120, 30));
        bottom.Controls.Add(walletGrid);
        bottom.Controls.Add(wbar);

        Controls.Add(top);
        Controls.Add(bottom);
    }

    public void RefreshData()
    {
        Safe.Run(() =>
        {
            Session.RequireAdmin();
            var sql = new StringBuilder(@"
                SELECT t.txn_id,
                       t.txn_ref AS `Transaction`,
                       rv.reference_no AS `Booking`,
                       t.provider AS `Provider`,
                       t.amount AS `Amount (PHP)`,
                       t.status AS `Status`,
                       COALESCE(CONCAT(LEFT(w.mobile_no, 4), '***', RIGHT(w.mobile_no, 4)), '-') AS `Wallet`,
                       t.created_at AS `Started`,
                       t.completed_at AS `Finished`,
                       COALESCE(t.failure_reason, '') AS `Note`
                FROM gw_transaction t
                JOIN reservation rv ON rv.reservation_id = t.reservation_id
                LEFT JOIN gw_wallet w ON w.wallet_id = t.wallet_id
                WHERE (t.txn_ref LIKE @q OR rv.reference_no LIKE @q)");
            var ps = new List<(string, object?)> { ("q", "%" + txtSearch.Text.Trim() + "%") };
            if (cboProvider.SelectedIndex > 0)
            {
                sql.Append(" AND t.provider = @p");
                ps.Add(("p", cboProvider.Text));
            }
            if (cboStatus.SelectedIndex > 0)
            {
                sql.Append(" AND t.status = @s");
                ps.Add(("s", cboStatus.Text));
            }
            sql.Append(" ORDER BY t.txn_id DESC LIMIT 500");

            using var conn = Db.Open();
            DataTable t = Data.Table(conn, sql.ToString(), ps.ToArray());
            txnGrid.DataSource = t;
            Theme.FinishGrid(txnGrid, "txn_id");

            using (var c = new MySqlConnector.MySqlCommand(
                @"SELECT COALESCE(SUM(CASE WHEN status = 'Succeeded' THEN amount END), 0),
                         COALESCE(SUM(CASE WHEN status = 'Refunded' THEN amount END), 0),
                         COUNT(*) FROM gw_transaction", conn))
            using (var rd = c.ExecuteReader())
            {
                if (rd.Read())
                    lblTotals.Text = "Collected PHP " + rd.GetDecimal(0).ToString("N2") +
                                     "   |   Refunded PHP " + rd.GetDecimal(1).ToString("N2") +
                                     "   |   " + rd.GetInt64(2) + " transaction(s)";
            }

            walletGrid.DataSource = Data.Table(conn,
                @"SELECT wallet_id, provider AS `Provider`, mobile_no AS `Mobile`, owner_name AS `Owner`,
                         balance AS `Balance (PHP)` FROM gw_wallet ORDER BY provider, mobile_no");
            Theme.FinishGrid(walletGrid, "wallet_id");
        });
    }

    private void TopUp() => Safe.Run(() =>
    {
        Session.RequireAdmin();
        int? id = Theme.GridId(walletGrid, "wallet_id");
        if (id == null) { Msg.Info("Please select a wallet first."); return; }

        var v = FieldDialog.Ask(FindForm(), "Top Up Wallet", new[]
        {
            new Field("amt", "Amount to add (PHP)", FieldKind.Money, "1000")
        }, vals => decimal.Parse(vals["amt"], CultureInfo.InvariantCulture) <= 0 ? "Enter an amount above zero." : null);
        if (v == null) return;

        decimal amount = decimal.Parse(v["amt"], CultureInfo.InvariantCulture);
        using var conn = Db.Open();
        using var up = Data.Cmd(conn, null,
            "UPDATE gw_wallet SET balance = balance + @a WHERE wallet_id = @w", ("a", amount), ("w", id));
        up.ExecuteNonQuery();
        Audit.Log("Topped up demo wallet " + Theme.GridText(walletGrid, "Mobile") + " by PHP " + amount.ToString("N2"));
        RefreshData();
    });

    private void AddWallet() => Safe.Run(() =>
    {
        Session.RequireAdmin();
        var v = FieldDialog.Ask(FindForm(), "Add Demo Wallet", new[]
        {
            new Field("prov", "Provider", FieldKind.Combo, "GCash", new[] { "GCash", "MariBank" }),
            new Field("mobile", "Mobile number", FieldKind.Text),
            new Field("name", "Owner name", FieldKind.Text),
            new Field("pin", "PIN (4 digits for GCash, 6 for MariBank)", FieldKind.Text),
            new Field("bal", "Opening balance (PHP)", FieldKind.Money, "1000")
        }, vals =>
        {
            int len = PayGateway.PinLength(vals["prov"]);
            return Rules.Contact(vals["mobile"]) ?? Rules.FullName(vals["name"]) ??
                   (vals["pin"].Length != len || !vals["pin"].All(char.IsDigit) ? "The PIN must be exactly " + len + " digits." : null);
        });
        if (v == null) return;

        using var conn = Db.Open();
        using var ins = Data.Cmd(conn, null,
            "INSERT INTO gw_wallet (provider, mobile_no, owner_name, pin_hash, balance) VALUES (@p, @m, @o, @h, @b)",
            ("p", v["prov"]), ("m", PayGateway.NormalizeMobile(v["mobile"])), ("o", v["name"]),
            ("h", BCrypt.Net.BCrypt.HashPassword(v["pin"])), ("b", decimal.Parse(v["bal"], CultureInfo.InvariantCulture)));
        ins.ExecuteNonQuery();
        Audit.Log("Added demo wallet " + v["prov"] + " " + v["mobile"]);
        RefreshData();
    });
}
