namespace SeatIn;

/// <summary>Admin: database backup and restore.</summary>
public class BackupPanel : UserControl, IRefreshable
{
    private readonly Label lblStatus = new() { AutoSize = false, ForeColor = Theme.Muted };

    public BackupPanel()
    {
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        Font = Theme.Ui();

        Controls.Add(new Label
        {
            Text = "Backup and Restore",
            Font = Theme.Ui(16, true),
            ForeColor = Theme.Navy,
            AutoSize = true,
            Location = new Point(30, 24)
        });

        Controls.Add(Box("Back up the database",
            "Saves every table (users, trips, seats, bookings, payments, tickets and the audit log) into one .sql file. " +
            "Keep copies on a USB drive or another computer.",
            "Create Backup", (_, _) => DoBackup(), true, 30, 80));

        Controls.Add(Box("Restore from a backup",
            "Replaces ALL current data with the contents of a backup file. The file is checked first, " +
            "a safety copy of today's data is saved automatically, everything is put back if the restore fails, and you stay signed in.",
            "Restore Backup", (_, _) => DoRestore(), false, 30, 250));

        lblStatus.SetBounds(30, 430, 760, 60);
        Controls.Add(lblStatus);
    }

    private static Panel Box(string title, string text, string button, EventHandler click, bool filled, int x, int y)
    {
        var p = new Panel { Bounds = new Rectangle(x, y, 760, 150), BackColor = Theme.Tint };
        p.Controls.Add(new Label
        {
            Text = title,
            Font = Theme.Ui(12, true),
            ForeColor = Theme.Navy,
            AutoSize = true,
            Location = new Point(18, 14)
        });
        p.Controls.Add(new Label
        {
            Text = text,
            AutoSize = false,
            ForeColor = Theme.Text,
            Bounds = new Rectangle(18, 44, 720, 50)
        });
        var b = Theme.MakeButton(button, click, filled, 190, 38);
        b.Location = new Point(18, 100);
        p.Controls.Add(b);
        return p;
    }

    public void RefreshData() { }

    private void DoBackup() => Safe.Run(() =>
    {
        Session.RequireAdmin();
        using var dlg = new SaveFileDialog
        {
            Title = "Save database backup",
            Filter = "SQL backup (*.sql)|*.sql",
            FileName = "seatin_backup_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".sql"
        };
        if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;

        BackupService.Backup(dlg.FileName);
        var info = new FileInfo(dlg.FileName);
        lblStatus.ForeColor = Color.SeaGreen;
        lblStatus.Text = "Last backup: " + DateTime.Now.ToString("MMM dd, yyyy hh:mm tt") + "  (" + info.Name + ", " + (info.Length / 1024 + 1) + " KB)";
        Audit.Log("Database backup created: " + info.Name);
        Msg.Info("Backup saved successfully:\n" + info.FullName);
    }, "The backup could not be created. Please choose another location and try again.");

    private void DoRestore() => Safe.Run(() =>
    {
        Session.RequireAdmin();
        using var dlg = new OpenFileDialog
        {
            Title = "Choose a SeatIn backup",
            Filter = "SQL backup (*.sql)|*.sql"
        };
        if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;

        string? problem = BackupService.ValidateFile(dlg.FileName);
        if (problem != null) throw new UserException(problem);

        if (!Msg.Confirm("This replaces ALL current data with the backup:\n" + Path.GetFileName(dlg.FileName) +
                         "\n\nA safety copy of the current data is saved first. Continue?")) return;

        bool stayedSignedIn = BackupService.Restore(dlg.FileName);

        if (stayedSignedIn)
        {
            // Session.UserId is already re-linked to the restored users table, so this is logged as the admin.
            Audit.Log("Database restored from " + Path.GetFileName(dlg.FileName));
            lblStatus.ForeColor = Color.SeaGreen;
            lblStatus.Text = "Last restore: " + DateTime.Now.ToString("MMM dd, yyyy hh:mm tt") +
                             "  (" + Path.GetFileName(dlg.FileName) + ")";
            Msg.Info("The database was restored successfully.\nYou are still signed in.");
            return;
        }

        // Fallback only: the admin session could not be re-linked, so sign out safely.
        Audit.LogAnonymous("Database restored from " + Path.GetFileName(dlg.FileName) + " by " + Session.Username);
        Msg.Info("The database was restored successfully.\nPlease log in again.");
        Session.Clear();
        FindForm()?.Close();
    }, "The restore could not be completed. Your data was not changed.");
}