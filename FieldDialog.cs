using System.Globalization;

namespace SeatIn;

public enum FieldKind { Text, Number, Money, Date, Combo }

public record Field(string Key, string Label, FieldKind Kind, string Value = "", string[]? Options = null);

/// <summary>A small reusable pop-up form that collects a few values (add / edit dialogs).</summary>
public class FieldDialog : Form
{
    private readonly List<Field> fields;
    private readonly Dictionary<string, Control> inputs = new();
    private readonly Func<Dictionary<string, string>, string?>? validate;
    private readonly Label lblError = new();

    public Dictionary<string, string> Values { get; } = new();

    public FieldDialog(string title, IEnumerable<Field> fields,
        Func<Dictionary<string, string>, string?>? validate = null, string okText = "Save")
    {
        this.fields = fields.ToList();
        this.validate = validate;

        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Color.White;
        Font = Theme.Ui();

        var band = Theme.HeaderBand(title, 52);
        Controls.Add(band);

        int y = 70;
        foreach (var f in this.fields)
        {
            Controls.Add(new Label { Text = f.Label, AutoSize = true, Location = new Point(24, y) });
            Control input = MakeInput(f);
            input.SetBounds(24, y + 22, 352, 28);
            Controls.Add(input);
            inputs[f.Key] = input;
            y += 62;
        }

        lblError.ForeColor = Theme.Primary;
        lblError.AutoSize = false;
        lblError.SetBounds(24, y - 4, 352, 36);
        Controls.Add(lblError);

        var ok = Theme.MakeButton(okText, (_, _) => OnOk(), true, 170, 38);
        ok.Location = new Point(24, y + 36);
        var cancel = Theme.MakeButton("Cancel", (_, _) => { DialogResult = DialogResult.Cancel; }, false, 170, 38);
        cancel.Location = new Point(206, y + 36);
        Controls.Add(ok);
        Controls.Add(cancel);
        AcceptButton = ok;
        CancelButton = cancel;

        ClientSize = new Size(400, y + 96);
    }

    private static Control MakeInput(Field f)
    {
        switch (f.Kind)
        {
            case FieldKind.Number:
                return new NumericUpDown
                {
                    Minimum = 0, Maximum = 1000, DecimalPlaces = 0,
                    Value = Math.Clamp(ParseDecimal(f.Value), 0m, 1000m)
                };
            case FieldKind.Money:
                return new NumericUpDown
                {
                    Minimum = 0, Maximum = 100000, DecimalPlaces = 2,
                    Value = Math.Clamp(ParseDecimal(f.Value), 0m, 100000m)
                };
            case FieldKind.Date:
                DateTime dt = DateTime.TryParse(f.Value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
                    ? parsed : DateTime.Now.AddHours(1);
                return new DateTimePicker
                {
                    Format = DateTimePickerFormat.Custom,
                    CustomFormat = "MMM dd, yyyy  hh:mm tt",
                    Value = dt
                };
            case FieldKind.Combo:
                var cbo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
                if (f.Options != null) cbo.Items.AddRange(f.Options);
                int idx = f.Options == null ? -1 : Array.IndexOf(f.Options, f.Value);
                if (idx < 0 && cbo.Items.Count > 0) idx = 0;
                cbo.SelectedIndex = idx;
                return cbo;
            default:
                return new TextBox { Text = f.Value, MaxLength = 100 };
        }
    }

    private static decimal ParseDecimal(string s) =>
        decimal.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out var d) ? d : 0m;

    private void OnOk()
    {
        Values.Clear();
        foreach (var f in fields)
        {
            Control c = inputs[f.Key];
            switch (c)
            {
                case NumericUpDown n:
                    Values[f.Key] = n.Value.ToString(CultureInfo.InvariantCulture);
                    break;
                case DateTimePicker d:
                    Values[f.Key] = d.Value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                    break;
                default:
                    Values[f.Key] = c.Text.Trim();
                    break;
            }
        }

        string? error = validate?.Invoke(Values);
        if (error != null)
        {
            lblError.Text = error;
            return;
        }
        DialogResult = DialogResult.OK;
    }

    /// <summary>Shows the dialog. Returns the values, or null if the user cancelled.</summary>
    public static Dictionary<string, string>? Ask(IWin32Window? owner, string title, IEnumerable<Field> fields,
        Func<Dictionary<string, string>, string?>? validate = null, string okText = "Save")
    {
        using var dlg = new FieldDialog(title, fields, validate, okText);
        return dlg.ShowDialog(owner) == DialogResult.OK ? dlg.Values : null;
    }
}
