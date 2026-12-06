using System;
using System.Collections.Generic;
using System.Data;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Data.Sqlite;

namespace Aractakip;

public partial class Form1 : Form
{
    private readonly string _databasePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AracTakip", "arac_takip.db");

    private readonly Color _navy = Color.FromArgb(17, 43, 105);
    private readonly Color _blue = Color.FromArgb(25, 91, 210);
    private readonly Color _paleBlue = Color.FromArgb(241, 246, 255);
    private readonly Color _pageBack = Color.FromArgb(245, 247, 252);
    private readonly Color _line = Color.FromArgb(220, 226, 238);
    private readonly Color _green = Color.FromArgb(24, 137, 76);
    private readonly Color _red = Color.FromArgb(192, 48, 58);
    private readonly Color _text = Color.FromArgb(31, 41, 55);

    private System.Windows.Forms.Timer _uiTimer = null!;
    private ContextMenuStrip? _insideGridContextMenu;
    private string _insideSearchText = string.Empty;
    private bool _isRefreshing;
    private DateTime _lastParkingClosingReminderDate = DateTime.MinValue;
    private DateTime _lastParkingClosingReminderCheck = DateTime.MinValue;

    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
    private const int DatabaseSchemaVersion = 6;
    private const string ParkingClosingReminderTimeSetting = "ParkingClosingReminderTime";
    private static readonly TimeSpan DefaultParkingClosingReminderTime = TimeSpan.FromHours(23);

    private enum AnalyticsPeriod
    {
        Daily,
        Weekly,
        Monthly,
        Yearly
    }

    private enum PaymentDecision
    {
        Cancelled,
        ConfirmedPaid,
        ExitWithoutPayment
    }

    private sealed class TariffTier
    {
        public int FromMinute { get; set; }
        public int? ToMinute { get; set; }
        public decimal Fee { get; set; }
    }

    private sealed class TariffSnapshot
    {
        public int FreeMinutes { get; set; } = 90;
        public string Mode { get; set; } = "Flat";
        public decimal FlatFee { get; set; } = 45m;
        public List<TariffTier> Tiers { get; set; } = new();
    }

    public Form1()
    {
        InitializeComponent();
        const string attributionPrefix = "Otopark Giriş – Çıkış ve Ücret Takip Sistemi · ";
        string attribution = DecryptAttribution();
        _subtitleLabel.Text = attributionPrefix + attribution;
        _subtitleLabel.Links.Add(attributionPrefix.Length, attribution.Length, AuthorProfileUrl);
        _subtitleLabel.LinkClicked += AttributionLinkLabel_LinkClicked;
        _entryPlateCombo.KeyDown += EntryPlateCombo_KeyDown;

        // Designer açılırken veritabanı, yedekleme veya timer başlatılmaz.
        if (LicenseManager.UsageMode == LicenseUsageMode.Designtime)
            return;

        Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath)
            ?? System.Drawing.SystemIcons.Application;
        WindowState = FormWindowState.Maximized;

        try
        {
            InitializeDatabase();
            ConfigureInsideGridContextMenu();
            CreateAutomaticDailyBackup();
            ShowVehicleTrackingPage();
            RefreshDashboard();
            UpdateClock();

            _uiTimer = new System.Windows.Forms.Timer { Interval = 5000 };
            _uiTimer.Tick += (_, _) =>
            {
                RefreshDashboard();
                UpdateSelectedVehicle();
                UpdateClock();
                CheckParkingClosingReminder();
            };
            _uiTimer.Start();
            FormClosing += (_, e) =>
            {
                if (e.CloseReason == CloseReason.UserClosing &&
                    MessageBox.Show("Programdan çıkmak istiyor musunuz?", "Programdan Çıkış",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }

                if (_uiTimer != null)
                {
                    _uiTimer.Stop();
                    _uiTimer.Dispose();
                }
                _insideGridContextMenu?.Dispose();
            };
        }
        catch (Exception ex)
        {
            AppErrorLog.Write(ex);
            MessageBox.Show(
                "Program başlatılırken bir hata oluştu. Veritabanı dosyası ve izinleri kontrol edilmelidir.\n\n" + ex.Message,
                "Başlatma Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
            throw;
        }
    }

    #region Database and migrations

    private SqliteConnection OpenDatabase()
    {
        var connection = new SqliteConnection($"Data Source={_databasePath};Mode=ReadWriteCreate;Cache=Shared");
        connection.Open();
        using var pragma = connection.CreateCommand();
        pragma.CommandText = "PRAGMA foreign_keys=ON; PRAGMA busy_timeout=5000;";
        pragma.ExecuteNonQuery();
        return connection;
    }

    private void InitializeDatabase()
    {
        string? folder = Path.GetDirectoryName(_databasePath);
        if (string.IsNullOrWhiteSpace(folder))
            throw new InvalidOperationException("Veritabanı klasörü belirlenemedi.");

        Directory.CreateDirectory(folder);
        using var connection = OpenDatabase();
        using var transaction = connection.BeginTransaction();

        ExecuteNonQuery(connection, transaction, @"
CREATE TABLE IF NOT EXISTS Visits (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Plate TEXT NOT NULL DEFAULT '',
    EntryTime TEXT NOT NULL DEFAULT '',
    ExitTime TEXT NULL,
    Fee REAL NOT NULL DEFAULT 0,
    Paid INTEGER NOT NULL DEFAULT 0,
    PaymentTime TEXT NULL,
    PaymentMethod TEXT NULL,
    TariffFreeMinutes INTEGER NOT NULL DEFAULT 90,
    TariffFlatFee REAL NOT NULL DEFAULT 45,
    TariffJson TEXT NULL
);
CREATE TABLE IF NOT EXISTS KnownPlates (Plate TEXT PRIMARY KEY);
CREATE TABLE IF NOT EXISTS ExemptVehicles (
    Plate TEXT PRIMARY KEY COLLATE NOCASE,
    Reason TEXT NOT NULL,
    CreatedAt TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS Settings ([Key] TEXT PRIMARY KEY, [Value] TEXT NOT NULL DEFAULT '');
CREATE TABLE IF NOT EXISTS TariffTiers (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    FromMinute INTEGER NOT NULL,
    ToMinute INTEGER NULL,
    Fee REAL NOT NULL
);
CREATE TABLE IF NOT EXISTS AuditLogs (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Action TEXT NOT NULL,
    Details TEXT NOT NULL DEFAULT '',
    CreatedAt TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS PlateNotes (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Plate TEXT NOT NULL,
    Note TEXT NOT NULL,
    CreatedAt TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS IX_PlateNotes_PlateCreatedAt ON PlateNotes(Plate, CreatedAt DESC);
CREATE TABLE IF NOT EXISTS SchemaInfo (Version INTEGER NOT NULL);
");

        // Eski kurulumlarda tablolar bulunabilir fakat yeni alanlar eksik olabilir.
        EnsureColumn(connection, transaction, "Visits", "Plate", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(connection, transaction, "Visits", "EntryTime", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(connection, transaction, "Visits", "ExitTime", "TEXT NULL");
        EnsureColumn(connection, transaction, "Visits", "Fee", "REAL NOT NULL DEFAULT 0");
        EnsureColumn(connection, transaction, "Visits", "Paid", "INTEGER NOT NULL DEFAULT 0");
        EnsureColumn(connection, transaction, "Visits", "PaymentTime", "TEXT NULL");
        EnsureColumn(connection, transaction, "Visits", "PaymentMethod", "TEXT NULL");
        EnsureColumn(connection, transaction, "Visits", "TariffFreeMinutes", "INTEGER NOT NULL DEFAULT 90");
        EnsureColumn(connection, transaction, "Visits", "TariffFlatFee", "REAL NOT NULL DEFAULT 45");
        EnsureColumn(connection, transaction, "Visits", "TariffJson", "TEXT NULL");

        EnsureColumn(connection, transaction, "KnownPlates", "Plate", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(connection, transaction, "Settings", "Key", "TEXT NULL");
        EnsureColumn(connection, transaction, "Settings", "Value", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(connection, transaction, "TariffTiers", "FromMinute", "INTEGER NOT NULL DEFAULT 91");
        EnsureColumn(connection, transaction, "TariffTiers", "ToMinute", "INTEGER NULL");
        EnsureColumn(connection, transaction, "TariffTiers", "Fee", "REAL NOT NULL DEFAULT 0");
        EnsureColumn(connection, transaction, "AuditLogs", "Action", "TEXT NOT NULL DEFAULT 'Legacy'");
        EnsureColumn(connection, transaction, "AuditLogs", "Details", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(connection, transaction, "AuditLogs", "CreatedAt", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(connection, transaction, "SchemaInfo", "Version", "INTEGER NOT NULL DEFAULT 1");

        SetDefaultSetting(connection, transaction, "FreeMinutes", "90");
        SetDefaultSetting(connection, transaction, "FlatFee", "45");
        SetDefaultSetting(connection, transaction, "TariffMode", "Flat");
        SetDefaultSetting(connection, transaction, ParkingClosingReminderTimeSetting, "23:00");

        ExecuteNonQuery(connection, transaction, @"
INSERT INTO TariffTiers(FromMinute,ToMinute,Fee)
SELECT 91,180,45 WHERE NOT EXISTS(SELECT 1 FROM TariffTiers)
UNION ALL SELECT 181,360,90 WHERE NOT EXISTS(SELECT 1 FROM TariffTiers)
UNION ALL SELECT 361,720,135 WHERE NOT EXISTS(SELECT 1 FROM TariffTiers)
UNION ALL SELECT 721,1440,180 WHERE NOT EXISTS(SELECT 1 FROM TariffTiers)
UNION ALL SELECT 1441,NULL,225 WHERE NOT EXISTS(SELECT 1 FROM TariffTiers);");

        ExecuteNonQuery(connection, transaction, @"
INSERT OR IGNORE INTO KnownPlates(Plate)
SELECT DISTINCT Plate FROM Visits WHERE TRIM(COALESCE(Plate,'')) <> '';");

        using (var versionCommand = connection.CreateCommand())
        {
            versionCommand.Transaction = transaction;
            versionCommand.CommandText = "DELETE FROM SchemaInfo; INSERT INTO SchemaInfo(Version) VALUES($version);";
            versionCommand.Parameters.AddWithValue("$version", DatabaseSchemaVersion);
            versionCommand.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    private static void EnsureColumn(SqliteConnection connection, SqliteTransaction transaction,
        string tableName, string columnName, string definition)
    {
        // tableName/columnName are hard-coded internal identifiers, not user input.
        using (var check = connection.CreateCommand())
        {
            check.Transaction = transaction;
            check.CommandText = $"PRAGMA table_info([{tableName}]);";
            using var reader = check.ExecuteReader();
            while (reader.Read())
            {
                if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase))
                    return;
            }
        }

        using var alter = connection.CreateCommand();
        alter.Transaction = transaction;
        alter.CommandText = $"ALTER TABLE [{tableName}] ADD COLUMN [{columnName}] {definition};";
        alter.ExecuteNonQuery();
    }

    private static void ExecuteNonQuery(SqliteConnection connection, SqliteTransaction transaction, string sql)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static void SetDefaultSetting(SqliteConnection connection, SqliteTransaction transaction, string key, string value)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = @"
INSERT INTO Settings([Key],[Value])
SELECT $key,$value
WHERE NOT EXISTS (SELECT 1 FROM Settings WHERE [Key]=$key);";
        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$value", value);
        command.ExecuteNonQuery();
    }

    private static string? GetSetting(SqliteConnection connection, string key)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT [Value] FROM Settings WHERE [Key]=$key ORDER BY rowid DESC LIMIT 1;";
        command.Parameters.AddWithValue("$key", key);
        return command.ExecuteScalar()?.ToString();
    }

    private static void SaveSetting(SqliteConnection connection, SqliteTransaction transaction, string key, string value)
    {
        using var delete = connection.CreateCommand();
        delete.Transaction = transaction;
        delete.CommandText = "DELETE FROM Settings WHERE [Key]=$key;";
        delete.Parameters.AddWithValue("$key", key);
        delete.ExecuteNonQuery();

        using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = "INSERT INTO Settings([Key],[Value]) VALUES($key,$value);";
        insert.Parameters.AddWithValue("$key", key);
        insert.Parameters.AddWithValue("$value", value);
        insert.ExecuteNonQuery();
    }

    private void WriteAudit(SqliteConnection connection, SqliteTransaction? transaction, string action, string details)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO AuditLogs(Action,Details,CreatedAt) VALUES($action,$details,$created);";
        command.Parameters.AddWithValue("$action", action);
        command.Parameters.AddWithValue("$details", details);
        command.Parameters.AddWithValue("$created", DateTime.Now.ToString("O"));
        command.ExecuteNonQuery();
    }

    private void SavePlateNote(string inputPlate, string inputNote)
    {
        string plate = NormalizePlate(inputPlate);
        string note = inputNote.Trim();
        if (string.IsNullOrWhiteSpace(plate))
            throw new ArgumentException("Plaka boş olamaz.", nameof(inputPlate));
        if (string.IsNullOrWhiteSpace(note))
            throw new ArgumentException("Vukuat notu boş olamaz.", nameof(inputNote));
        if (note.Length > 500)
            throw new ArgumentException("Vukuat notu en fazla 500 karakter olabilir.", nameof(inputNote));

        using var connection = OpenDatabase();
        using var transaction = connection.BeginTransaction();
        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "INSERT INTO PlateNotes(Plate,Note,CreatedAt) VALUES($plate,$note,$createdAt);";
            command.Parameters.AddWithValue("$plate", plate);
            command.Parameters.AddWithValue("$note", note);
            command.Parameters.AddWithValue("$createdAt", DateTime.Now.ToString("O", CultureInfo.InvariantCulture));
            command.ExecuteNonQuery();
        }
        using (var knownPlate = connection.CreateCommand())
        {
            knownPlate.Transaction = transaction;
            knownPlate.CommandText = "INSERT OR IGNORE INTO KnownPlates(Plate) VALUES($plate);";
            knownPlate.Parameters.AddWithValue("$plate", plate);
            knownPlate.ExecuteNonQuery();
        }
        WriteAudit(connection, transaction, "Plaka Vukuat Notu Eklendi", $"{plate} | {note}");
        transaction.Commit();
    }

    #endregion

    private void EntryActionButton_Click(object? sender, EventArgs e)
    {
        AddVehicleEntry();
    }

    private void EntryPlateCombo_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode != Keys.Enter)
            return;

        e.Handled = true;
        e.SuppressKeyPress = true;
        AddVehicleEntry();
    }

    private void ExitActionButton_Click(object? sender, EventArgs e)
    {
        CompleteVehicleExit();
    }

    private void ConfigureInsideGridContextMenu()
    {
        _insideGridContextMenu = new ContextMenuStrip();
        var queryIncidents = new ToolStripMenuItem("Vukuatları Sorgula") { Visible = false };
        var queryExemption = new ToolStripMenuItem("Muafiyet Sorgula") { Visible = false };
        queryIncidents.Click += (_, _) => ShowIncidentNotesForSelectedVehicle();
        queryExemption.Click += (_, _) => ShowExemptionReasonForSelectedVehicle();
        _insideGridContextMenu.Items.Add("Çıkışı Yap", null, (_, _) => CompleteVehicleExit());
        _insideGridContextMenu.Items.Add(new ToolStripSeparator());
        _insideGridContextMenu.Items.Add("Vukuat Ekle", null, (_, _) => AddIncidentNoteForSelectedVehicle());
        _insideGridContextMenu.Items.Add(queryIncidents);
        _insideGridContextMenu.Items.Add(queryExemption);
        _insideGridContextMenu.Opening += (_, e) =>
        {
            Point cursor = _insideGrid.PointToClient(Cursor.Position);
            if (_insideGrid.HitTest(cursor.X, cursor.Y).RowIndex < 0 ||
                _insideGrid.CurrentRow is not { } row || !_insideGrid.Columns.Contains("Plate"))
            {
                e.Cancel = true;
                return;
            }

            queryIncidents.Visible = false;
            queryExemption.Visible = false;
            string plate = row.Cells["Plate"].Value?.ToString() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(plate) || plate == "(Plaka Yok)")
                return;

            try
            {
                using var connection = OpenDatabase();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = @"
SELECT COUNT(*) FROM PlateNotes
WHERE REPLACE(REPLACE(UPPER(TRIM(Plate)), ' ', ''), '-', '') =
      REPLACE(REPLACE(UPPER(TRIM($plate)), ' ', ''), '-', '');";
                    command.Parameters.AddWithValue("$plate", plate);
                    queryIncidents.Visible = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) > 0;
                }
                queryExemption.Visible = !string.IsNullOrWhiteSpace(GetExemptVehicleReason(connection, plate));
            }
            catch (Exception ex)
            {
                AppErrorLog.Write(ex);
                queryIncidents.Visible = false;
                queryExemption.Visible = false;
            }
        };
        _insideGrid.ContextMenuStrip = _insideGridContextMenu;
        _insideGrid.CellMouseDown += InsideGrid_CellMouseDown;
    }

    private void InsideGrid_CellMouseDown(object? sender, DataGridViewCellMouseEventArgs e)
    {
        if (e.Button != MouseButtons.Right || e.RowIndex < 0 || e.ColumnIndex < 0 ||
            !_insideGrid.Columns.Contains("Plate"))
        {
            return;
        }

        DataGridViewRow row = _insideGrid.Rows[e.RowIndex];
        _insideGrid.CurrentCell = row.Cells[e.ColumnIndex];
        row.Selected = true;
        SelectVehicleForExit(row.Cells["Plate"].Value?.ToString());
    }

    private void AddIncidentNoteForSelectedVehicle()
    {
        if (_insideGrid.CurrentRow is not { } row || !_insideGrid.Columns.Contains("Plate"))
            return;

        string plate = row.Cells["Plate"].Value?.ToString() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(plate))
            return;

        using var dialog = new Form
        {
            Text = $"Vukuat Ekle — {plate}",
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            ClientSize = new Size(540, 238),
            Font = new Font("Segoe UI", 9.5F)
        };
        dialog.Controls.Add(new Label
        {
            Text = $"{plate} plakası için vukuat notu:",
            Location = new Point(16, 14),
            AutoSize = true,
            Font = new Font("Segoe UI", 10F, FontStyle.Bold)
        });
        var noteText = new TextBox
        {
            Location = new Point(16, 43),
            Size = new Size(508, 128),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            Multiline = true,
            MaxLength = 500,
            ScrollBars = ScrollBars.Vertical,
            PlaceholderText = "Örn. Ücret ödemeden ayrıldı veya kart okunmadı"
        };
        dialog.Controls.Add(noteText);

        var saveButton = new Button
        {
            Text = "Kaydet",
            Location = new Point(352, 188),
            Size = new Size(82, 34),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right
        };
        var cancelButton = new Button
        {
            Text = "Vazgeç",
            Location = new Point(442, 188),
            Size = new Size(82, 34),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
            DialogResult = DialogResult.Cancel
        };
        saveButton.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(noteText.Text))
            {
                MessageBox.Show(dialog, "Eklenecek vukuat notunu yazın.", "Vukuat Notu",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                noteText.Focus();
                return;
            }

            try
            {
                SavePlateNote(plate, noteText.Text);
                dialog.DialogResult = DialogResult.OK;
                dialog.Close();
            }
            catch (Exception ex)
            {
                AppErrorLog.Write(ex);
                MessageBox.Show(dialog, "Vukuat notu kaydedilemedi:\n" + ex.Message,
                    "Not Kaydetme Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        };
        dialog.Controls.Add(saveButton);
        dialog.Controls.Add(cancelButton);
        dialog.AcceptButton = saveButton;
        dialog.CancelButton = cancelButton;
        dialog.Shown += (_, _) => noteText.Focus();

        if (dialog.ShowDialog(this) == DialogResult.OK)
            RefreshDashboard();
    }

    private void ShowIncidentNotesForSelectedVehicle()
    {
        if (_insideGrid.CurrentRow is not { } row || !_insideGrid.Columns.Contains("Plate"))
            return;

        string plate = row.Cells["Plate"].Value?.ToString() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(plate) || plate == "(Plaka Yok)")
            return;

        var notes = new List<string>();
        using (var connection = OpenDatabase())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = @"
SELECT CreatedAt,Note FROM PlateNotes
WHERE REPLACE(REPLACE(UPPER(TRIM(Plate)), ' ', ''), '-', '') =
      REPLACE(REPLACE(UPPER(TRIM($plate)), ' ', ''), '-', '')
ORDER BY CreatedAt DESC, Id DESC;";
            command.Parameters.AddWithValue("$plate", plate);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                string createdAt = reader.GetString(0);
                string timestamp = DateTime.TryParse(createdAt, CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out DateTime created)
                    ? created.ToString("dd.MM.yyyy HH:mm", Tr)
                    : createdAt;
                notes.Add($"{timestamp}\r\n{reader.GetString(1)}");
            }
        }

        if (notes.Count == 0)
        {
            MessageBox.Show(this, "Bu plakaya ait vukuat kaydı bulunamadı.", "Vukuat Sorgula",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var dialog = new Form
        {
            Text = $"Vukuatlar — {plate}",
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.Sizable,
            MinimizeBox = false,
            MaximizeBox = true,
            ShowInTaskbar = false,
            ClientSize = new Size(640, 420),
            MinimumSize = new Size(480, 300),
            Font = new Font("Segoe UI", 9.5F)
        };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(12) };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        layout.Controls.Add(new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            WordWrap = true,
            Text = string.Join(Environment.NewLine + Environment.NewLine, notes)
        }, 0, 0);
        var close = new Button { Text = "Kapat", Width = 90, Height = 32, Anchor = AnchorStyles.Right, DialogResult = DialogResult.OK };
        layout.Controls.Add(close, 0, 1);
        dialog.Controls.Add(layout);
        dialog.AcceptButton = close;
        dialog.CancelButton = close;
        dialog.ShowDialog(this);
    }

    private void ShowExemptionReasonForSelectedVehicle()
    {
        if (_insideGrid.CurrentRow is not { } row || !_insideGrid.Columns.Contains("Plate"))
            return;

        string plate = row.Cells["Plate"].Value?.ToString() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(plate) || plate == "(Plaka Yok)")
            return;

        string? reason;
        using (var connection = OpenDatabase())
            reason = GetExemptVehicleReason(connection, plate);

        if (string.IsNullOrWhiteSpace(reason))
        {
            MessageBox.Show(this, "Bu plaka için muafiyet kaydı bulunamadı.", "Muafiyet Sorgula",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        MessageBox.Show(this, $"Plaka: {plate}\n\nMuafiyet sebebi:\n{reason}", "Muafiyet Sorgula",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void RefreshButton_Click(object? sender, EventArgs e)
    {
        RefreshDashboard();
    }

    private void CheckParkingClosingReminder()
    {
        DateTime now = DateTime.Now;
        if (_lastParkingClosingReminderDate.Date == now.Date || IsDisposed || Disposing || !Visible ||
            now - _lastParkingClosingReminderCheck < TimeSpan.FromMinutes(1))
            return;

        _lastParkingClosingReminderCheck = now;
        int vehiclesInside;
        TimeSpan reminderTime;
        using (var connection = OpenDatabase())
        {
            reminderTime = ReadParkingClosingReminderTime(connection);
            if (now.TimeOfDay < reminderTime)
                return;

            vehiclesInside = ReadScalarInt(connection, "SELECT COUNT(*) FROM Visits WHERE ExitTime IS NULL;");
        }

        if (vehiclesInside > 0)
        {
            _lastParkingClosingReminderDate = now.Date;
            string reminderTimeText = DateTime.Today.Add(reminderTime).ToString("HH:mm", CultureInfo.InvariantCulture);
            MessageBox.Show(
                $"Ayarlanan kapanış uyarı saati ({reminderTimeText}) geldi. Şu anda içeride {vehiclesInside} araç görünüyor.\n\n" +
                "Lütfen araç çıkışlarını tamamlayın.",
                "Otopark Kapanış Uyarısı", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ExitSearchBox_TextChanged(object? sender, EventArgs e)
    {
        LoadExitPlateChoices();
    }

    private void ExitPlateCombo_SelectedIndexChanged(object? sender, EventArgs e)
    {
        UpdateSelectedVehicle();
    }

    private void InsideSearchBox_TextChanged(object? sender, EventArgs e)
    {
        _insideSearchText = _insideSearchBox?.Text ?? string.Empty;
        ApplyInsideGridFilter();
    }

    private void InsideGrid_SelectionChanged(object? sender, EventArgs e)
    {
        if (_isRefreshing || _insideGrid.CurrentRow is not { } row || !_insideGrid.Columns.Contains("Plate"))
            return;

        SelectVehicleForExit(row.Cells["Plate"].Value?.ToString());
    }

    private void SelectVehicleForExit(string? plate)
    {
        if (string.IsNullOrWhiteSpace(plate) || _exitPlateCombo == null || _exitPlateCombo.IsDisposed)
            return;

        if (!_exitPlateCombo.Items.Contains(plate))
        {
            if (_exitSearchBox != null && !string.IsNullOrWhiteSpace(_exitSearchBox.Text) &&
                !_exitSearchBox.Text.Contains(plate, StringComparison.OrdinalIgnoreCase))
            {
                _exitSearchBox.Clear();
            }

            if (!_exitPlateCombo.Items.Contains(plate))
                LoadExitPlateChoices();
        }

        if (_exitPlateCombo.Items.Contains(plate))
            _exitPlateCombo.SelectedItem = plate;
    }

    #region Vehicle operations

    private void AddVehicleEntry()
    {
        string plate = NormalizePlate(_entryPlateCombo?.Text ?? string.Empty);
        if (!IsValidTurkishPlate(plate))
        {
            MessageBox.Show("Geçerli bir plaka girin. Örnek: 03 ABC 123", "Plaka Kontrolü",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _entryPlateCombo?.Focus();
            return;
        }

        using var connection = OpenDatabase();
        using var transaction = connection.BeginTransaction();
        using (var check = connection.CreateCommand())
        {
            check.Transaction = transaction;
            check.CommandText = "SELECT COUNT(*) FROM Visits WHERE UPPER(Plate)=$plate AND ExitTime IS NULL;";
            check.Parameters.AddWithValue("$plate", plate);
            if (Convert.ToInt32(check.ExecuteScalar(), CultureInfo.InvariantCulture) > 0)
            {
                MessageBox.Show("Bu araç zaten içeride görünüyor.", "Araç Girişi",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
        }

        TariffSnapshot tariff = ReadCurrentTariff(connection);
        string tariffJson = JsonSerializer.Serialize(tariff);
        using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = @"
INSERT INTO Visits(Plate,EntryTime,ExitTime,Fee,Paid,PaymentTime,PaymentMethod,
                   TariffFreeMinutes,TariffFlatFee,TariffJson)
VALUES($plate,$entry,NULL,0,0,NULL,NULL,$free,$flat,$json);";
            insert.Parameters.AddWithValue("$plate", plate);
            insert.Parameters.AddWithValue("$entry", DateTime.Now.ToString("O"));
            insert.Parameters.AddWithValue("$free", tariff.FreeMinutes);
            insert.Parameters.AddWithValue("$flat", (double)tariff.FlatFee);
            insert.Parameters.AddWithValue("$json", tariffJson);
            insert.ExecuteNonQuery();
        }

        using (var known = connection.CreateCommand())
        {
            known.Transaction = transaction;
            known.CommandText = "INSERT INTO KnownPlates(Plate) SELECT $plate WHERE NOT EXISTS(SELECT 1 FROM KnownPlates WHERE Plate=$plate);";
            known.Parameters.AddWithValue("$plate", plate);
            known.ExecuteNonQuery();
        }
        WriteAudit(connection, transaction, "Araç Girişi", plate);
        transaction.Commit();

        if (_entryPlateCombo is not null)
            _entryPlateCombo.Text = string.Empty;
        RefreshDashboard();
        LoadEntryPlateChoices();
        LoadExitPlateChoices();
    }

    private void CompleteVehicleExit()
    {
        if (_exitPlateCombo.SelectedItem == null)
        {
            MessageBox.Show("Çıkış yapılacak aracı seçin.", "Araç Çıkışı", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        string plate = _exitPlateCombo.SelectedItem.ToString() ?? string.Empty;
        using var connection = OpenDatabase();
        long rowId;
        DateTime entryTime;
        int freeMinutes;
        decimal flatFee;
        string? tariffJson;
        bool alreadyPaid;

        using (var read = connection.CreateCommand())
        {
            read.CommandText = @"
SELECT rowid,EntryTime,TariffFreeMinutes,TariffFlatFee,TariffJson,Paid
FROM Visits WHERE Plate=$plate AND ExitTime IS NULL
ORDER BY rowid DESC LIMIT 1;";
            read.Parameters.AddWithValue("$plate", plate);
            using var reader = read.ExecuteReader();
            if (!reader.Read())
            {
                MessageBox.Show("Seçilen araç artık içeride görünmüyor. Listeyi yenileyin.", "Araç Çıkışı",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            rowId = reader.GetInt64(0);
            if (!DateTime.TryParse(reader.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out entryTime))
            {
                MessageBox.Show("Aracın giriş tarihi okunamadı. Kayıt kontrol edilmelidir.", "Veri Hatası",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            freeMinutes = reader.GetInt32(2);
            flatFee = Convert.ToDecimal(reader.GetDouble(3), CultureInfo.InvariantCulture);
            tariffJson = reader.IsDBNull(4) ? null : reader.GetString(4);
            alreadyPaid = reader.GetInt32(5) == 1;
        }

        string? exemptionReason = GetExemptVehicleReason(connection, plate);
        bool exemptWithoutPayment = !alreadyPaid && !string.IsNullOrWhiteSpace(exemptionReason);
        decimal fee = exemptWithoutPayment
            ? 0m
            : CalculateFee(entryTime, DateTime.Now, tariffJson, freeMinutes, flatFee);
        bool exitWithoutPayment = false;
        string? unpaidExitNote = null;
        if (fee > 0 && !alreadyPaid)
        {
            PaymentDecision decision = ShowPaymentConfirmation(plate, fee);
            if (decision == PaymentDecision.Cancelled)
                return;

            if (decision == PaymentDecision.ExitWithoutPayment)
            {
                unpaidExitNote = PromptForUnpaidExitNote(plate);
                if (unpaidExitNote == null)
                    return;
                exitWithoutPayment = true;
                fee = CalculateFee(entryTime, DateTime.Now, tariffJson, freeMinutes, flatFee);
            }
        }

        using var transaction = connection.BeginTransaction();
        bool paymentCollected = fee > 0 && !exitWithoutPayment;
        string exitTime = DateTime.Now.ToString("O", CultureInfo.InvariantCulture);
        string paymentMethod = exemptWithoutPayment
            ? "Muaf: " + exemptionReason
            : exitWithoutPayment
                ? "Ödeme Yapmadan Çıkış: " + unpaidExitNote
                : fee > 0 ? "Kart" : "Ücretsiz";
        using (var update = connection.CreateCommand())
        {
            update.Transaction = transaction;
            update.CommandText = @"
UPDATE Visits
SET Fee=$fee,
    Paid=$paid,
    PaymentTime=$paymentTime,
    PaymentMethod=$method,
    ExitTime=$exitTime
WHERE rowid=$rowId AND ExitTime IS NULL;";
            update.Parameters.AddWithValue("$fee", (double)fee);
            update.Parameters.AddWithValue("$paid", paymentCollected ? 1 : 0);
            update.Parameters.AddWithValue("$paymentTime", paymentCollected ? exitTime : DBNull.Value);
            update.Parameters.AddWithValue("$method", paymentMethod);
            update.Parameters.AddWithValue("$exitTime", exitTime);
            update.Parameters.AddWithValue("$rowId", rowId);
            if (update.ExecuteNonQuery() != 1)
            {
                transaction.Rollback();
                MessageBox.Show("Araç çıkış kaydı güncellenemedi. Listeyi yenileyip tekrar deneyin.", "İşlem Hatası",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }
        if (unpaidExitNote != null)
        {
            using var note = connection.CreateCommand();
            note.Transaction = transaction;
            note.CommandText = "INSERT INTO PlateNotes(Plate,Note,CreatedAt) VALUES($plate,$note,$createdAt);";
            note.Parameters.AddWithValue("$plate", plate);
            note.Parameters.AddWithValue("$note", unpaidExitNote);
            note.Parameters.AddWithValue("$createdAt", exitTime);
            note.ExecuteNonQuery();
            WriteAudit(connection, transaction, "Plaka Vukuat Notu Eklendi", $"{plate} | {unpaidExitNote}");
        }
        WriteAudit(connection, transaction,
            exitWithoutPayment ? "Ödeme Yapmadan Çıkış" : exemptWithoutPayment ? "Muaf Araç Çıkışı" : "Araç Çıkışı",
            exitWithoutPayment
                ? $"{plate} | {fee.ToString("F2", CultureInfo.InvariantCulture)} TL tahsil edilmedi | {unpaidExitNote}"
                : exemptWithoutPayment
                ? $"{plate} | Muafiyet sebebi: {exemptionReason}"
                : $"{plate} | {fee.ToString("F2", CultureInfo.InvariantCulture)} TL");
        transaction.Commit();

        RefreshDashboard();
        LoadExitPlateChoices();
    }

    private PaymentDecision ShowPaymentConfirmation(string plate, decimal fee)
    {
        PaymentDecision decision = PaymentDecision.Cancelled;
        using var dialog = new Form
        {
            Text = "Ücret Tahsilat Onayı",
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            ClientSize = new Size(640, 205),
            Font = new Font("Segoe UI", 9.5F)
        };
        dialog.Controls.Add(new Label
        {
            Text = $"Plaka: {plate}\nÜcret: {fee.ToString("C2", Tr)}\n\n" +
                   "POS cihazında tahsilat yaptıysanız Evet'i seçin.",
            Location = new Point(18, 16),
            Size = new Size(604, 120),
            Font = new Font("Segoe UI", 10F),
            TextAlign = ContentAlignment.MiddleLeft
        });

        var actions = new TableLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 58,
            ColumnCount = 3,
            RowCount = 1,
            Padding = new Padding(14, 8, 14, 0)
        };
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));
        actions.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var unpaidExit = new Button { Text = "Ödeme Yapmadı", Size = new Size(180, 36), Margin = new Padding(3), Anchor = AnchorStyles.Left };
        var paid = new Button { Text = "Evet", Size = new Size(88, 36), Margin = new Padding(3), Dock = DockStyle.Fill };
        var cancel = new Button { Text = "Hayır", Size = new Size(88, 36), Margin = new Padding(3), Dock = DockStyle.Fill };
        unpaidExit.Click += (_, _) =>
        {
            decision = PaymentDecision.ExitWithoutPayment;
            dialog.DialogResult = DialogResult.OK;
            dialog.Close();
        };
        paid.Click += (_, _) =>
        {
            decision = PaymentDecision.ConfirmedPaid;
            dialog.DialogResult = DialogResult.OK;
            dialog.Close();
        };
        cancel.Click += (_, _) =>
        {
            decision = PaymentDecision.Cancelled;
            dialog.DialogResult = DialogResult.Cancel;
            dialog.Close();
        };
        actions.Controls.Add(unpaidExit, 0, 0);
        actions.Controls.Add(paid, 1, 0);
        actions.Controls.Add(cancel, 2, 0);
        dialog.Controls.Add(actions);
        dialog.CancelButton = cancel;
        dialog.Shown += (_, _) => cancel.Focus();
        dialog.ShowDialog(this);
        return decision;
    }

    private string? PromptForUnpaidExitNote(string plate)
    {
        using var dialog = new Form
        {
            Text = $"Ödemesiz Çıkış Vukuatı — {plate}",
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            ClientSize = new Size(680, 260),
            Font = new Font("Segoe UI", 9.5F)
        };
        dialog.Controls.Add(new Label
        {
            Text = $"{plate} plakalı aracın ödeme almadan çıkış sebebini yazın:",
            Location = new Point(16, 14),
            Size = new Size(648, 28),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            Font = new Font("Segoe UI", 10F, FontStyle.Bold)
        });
        var noteText = new TextBox
        {
            Location = new Point(16, 50),
            Size = new Size(648, 145),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            Multiline = true,
            MaxLength = 500,
            ScrollBars = ScrollBars.Vertical,
            PlaceholderText = "Örn. Ücret ödemeden ayrıldı"
        };
        dialog.Controls.Add(noteText);

        var saveButton = new Button
        {
            Text = "Çıkışı Kaydet",
            Location = new Point(472, 210),
            Size = new Size(100, 34),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right
        };
        var cancelButton = new Button
        {
            Text = "Vazgeç",
            Location = new Point(580, 210),
            Size = new Size(84, 34),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right
        };
        saveButton.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(noteText.Text))
            {
                MessageBox.Show(dialog, "Çıkış kaydı için vukuat notu yazın.", "Vukuat Notu",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                noteText.Focus();
                return;
            }

            dialog.DialogResult = DialogResult.OK;
            dialog.Close();
        };
        cancelButton.Click += (_, _) =>
        {
            dialog.DialogResult = DialogResult.Cancel;
            dialog.Close();
        };
        dialog.Controls.Add(saveButton);
        dialog.Controls.Add(cancelButton);
        dialog.AcceptButton = saveButton;
        dialog.CancelButton = cancelButton;
        dialog.Shown += (_, _) => noteText.Focus();

        return dialog.ShowDialog(this) == DialogResult.OK ? noteText.Text.Trim() : null;
    }

    private static string NormalizePlate(string input)
    {
        string upper = (input ?? string.Empty).ToUpper(Tr).Trim();
        upper = Regex.Replace(upper, @"\s+", " ");
        var match = Regex.Match(upper, @"^(\d{2})\s*([A-Z]{1,3})\s*(\d{2,4})$");
        return match.Success ? $"{match.Groups[1].Value} {match.Groups[2].Value} {match.Groups[3].Value}" : upper;
    }

    private static string? GetExemptVehicleReason(SqliteConnection connection, string plate)
    {
        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT Reason
FROM ExemptVehicles
WHERE REPLACE(REPLACE(UPPER(TRIM(Plate)), ' ', ''), '-', '') =
      REPLACE(REPLACE(UPPER(TRIM($plate)), ' ', ''), '-', '')
LIMIT 1;";
        command.Parameters.AddWithValue("$plate", plate);
        return command.ExecuteScalar()?.ToString();
    }

    private static bool IsValidTurkishPlate(string plate) =>
        Regex.IsMatch(plate, @"^\d{2} [A-Z]{1,3} \d{2,4}$");

    private TariffSnapshot ReadCurrentTariff(SqliteConnection connection)
    {
        var snapshot = new TariffSnapshot
        {
            FreeMinutes = ReadSettingInt(connection, "FreeMinutes", 90),
            FlatFee = ReadSettingDecimal(connection, "FlatFee", 45m),
            Mode = string.Equals(GetSetting(connection, "TariffMode"), "Tiered", StringComparison.OrdinalIgnoreCase) ? "Tiered" : "Flat"
        };
        if (snapshot.Mode == "Tiered")
            snapshot.Tiers = ReadTariffTiers(connection);
        return snapshot;
    }

    private static int ReadSettingInt(SqliteConnection connection, string key, int fallback)
    {
        return int.TryParse(GetSetting(connection, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
            ? value : fallback;
    }

    private static decimal ReadSettingDecimal(SqliteConnection connection, string key, decimal fallback)
    {
        return decimal.TryParse(GetSetting(connection, key), NumberStyles.Number, CultureInfo.InvariantCulture, out decimal value)
            ? value : fallback;
    }

    private static TimeSpan ReadParkingClosingReminderTime(SqliteConnection connection)
    {
        return TimeSpan.TryParseExact(
                GetSetting(connection, ParkingClosingReminderTimeSetting),
                @"hh\:mm",
                CultureInfo.InvariantCulture,
                out TimeSpan value) && value >= TimeSpan.Zero && value < TimeSpan.FromDays(1)
            ? value
            : DefaultParkingClosingReminderTime;
    }

    private static List<TariffTier> ReadTariffTiers(SqliteConnection connection)
    {
        var tiers = new List<TariffTier>();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT FromMinute,ToMinute,Fee FROM TariffTiers ORDER BY FromMinute;";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            tiers.Add(new TariffTier
            {
                FromMinute = reader.GetInt32(0),
                ToMinute = reader.IsDBNull(1) ? null : reader.GetInt32(1),
                Fee = Convert.ToDecimal(reader.GetDouble(2), CultureInfo.InvariantCulture)
            });
        }
        return tiers;
    }

    private decimal CalculateFee(DateTime entryTime, DateTime now, string? tariffJson, int legacyFreeMinutes, decimal legacyFlatFee)
    {
        TariffSnapshot snapshot;
        try
        {
            snapshot = !string.IsNullOrWhiteSpace(tariffJson)
                ? JsonSerializer.Deserialize<TariffSnapshot>(tariffJson) ?? new TariffSnapshot()
                : new TariffSnapshot { FreeMinutes = legacyFreeMinutes, FlatFee = legacyFlatFee };
        }
        catch
        {
            // Eski/bozuk JSON'lu kayıtlar için eski sütunlardaki tarife bilgisi kullanılır.
            snapshot = new TariffSnapshot { FreeMinutes = legacyFreeMinutes, FlatFee = legacyFlatFee };
        }

        double elapsed = Math.Max(0, (now - entryTime).TotalMinutes);
        if (elapsed <= snapshot.FreeMinutes)
            return 0m;
        if (!string.Equals(snapshot.Mode, "Tiered", StringComparison.OrdinalIgnoreCase))
            return snapshot.FlatFee;

        int elapsedMinutes = (int)Math.Ceiling(elapsed);
        var tier = snapshot.Tiers
            .OrderBy(x => x.FromMinute)
            .FirstOrDefault(x => elapsedMinutes >= x.FromMinute && (!x.ToMinute.HasValue || elapsedMinutes <= x.ToMinute.Value));
        if (tier != null)
            return tier.Fee;

        // Tanımlı aralıkların üzerinde kalınırsa en yüksek aralığın ücreti uygulanır.
        var last = snapshot.Tiers.OrderBy(x => x.FromMinute).LastOrDefault();
        return last?.Fee ?? snapshot.FlatFee;
    }

    #endregion

    #region Data refresh and statistics

    private void RefreshDashboard()
    {
        if (_isRefreshing || IsDisposed || Disposing)
            return;
        _isRefreshing = true;
        try
        {
            RefreshInsideVehicleGrid();
            RefreshStatistics();
            LoadEntryPlateChoices();
            LoadExitPlateChoices();
        }
        catch (Exception ex)
        {
            // Timer kaynaklı tekrarlı hata pencerelerini engelle; ayrıntı kullanıcıya bir defa gösterilir.
            if (_uiTimer != null)
                _uiTimer.Stop();
            MessageBox.Show("Ekran verileri yenilenemedi:\n" + ex.Message, "Veri Yenileme Hatası",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            if (_uiTimer != null && !IsDisposed)
                _uiTimer.Start();
        }
        finally
        {
            _isRefreshing = false;
        }
    }

    private void RefreshInsideVehicleGrid()
    {
        if (_insideGrid == null || _insideGrid.IsDisposed)
            return;

        string? selectedPlate = _insideGrid.CurrentRow?.Cells["Plate"].Value?.ToString();
        string? currentColumnName = _insideGrid.CurrentCell?.OwningColumn?.Name;
        bool gridHadFocus = _insideGrid.ContainsFocus;

        var data = new DataTable();
        data.Columns.Add("Sıra", typeof(int));
        data.Columns.Add("Plate", typeof(string));
        data.Columns.Add("Vukuat", typeof(string));
        data.Columns.Add("Giriş Tarihi", typeof(string));
        data.Columns.Add("İçeride Kalma Süresi", typeof(string));
        data.Columns.Add("Ücret", typeof(string));
        data.Columns.Add("Durum", typeof(string));

        var rows = new List<(string Plate, DateTime Entry, bool HasEntryTime, decimal Fee, int IncidentCount, bool IsExempt)>();
        using (var connection = OpenDatabase())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = @"
SELECT v.Plate,v.EntryTime,v.TariffFreeMinutes,v.TariffFlatFee,v.TariffJson,
       (SELECT COUNT(*) FROM PlateNotes n
        WHERE REPLACE(REPLACE(UPPER(TRIM(n.Plate)), ' ', ''), '-', '') =
              REPLACE(REPLACE(UPPER(TRIM(v.Plate)), ' ', ''), '-', '')) AS IncidentCount,
       EXISTS (
           SELECT 1 FROM ExemptVehicles e
           WHERE REPLACE(REPLACE(UPPER(TRIM(e.Plate)), ' ', ''), '-', '') =
                 REPLACE(REPLACE(UPPER(TRIM(v.Plate)), ' ', ''), '-', '')
       ) AS IsExempt
FROM Visits v
WHERE v.ExitTime IS NULL;";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                string rawPlate = reader.IsDBNull(0) ? string.Empty : reader.GetString(0);
                DateTime entry = DateTime.MinValue;
                bool hasEntryTime = !reader.IsDBNull(1) &&
                    DateTime.TryParse(reader.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out entry);
                string? tariffJson = reader.IsDBNull(4) ? null : reader.GetString(4);
                bool isExempt = Convert.ToInt32(reader.GetValue(6), CultureInfo.InvariantCulture) != 0;
                decimal fee = isExempt || !hasEntryTime
                    ? 0m
                    : CalculateFee(entry, DateTime.Now, tariffJson, reader.GetInt32(2), Convert.ToDecimal(reader.GetDouble(3), CultureInfo.InvariantCulture));
                int incidentCount = Convert.ToInt32(reader.GetValue(5), CultureInfo.InvariantCulture);
                rows.Add((string.IsNullOrWhiteSpace(rawPlate) ? "(Plaka Yok)" : rawPlate, entry, hasEntryTime, fee, incidentCount, isExempt));
            }
        }

        var sorted = rows
            .OrderByDescending(x => x.Fee > 0)
            .ThenByDescending(x => x.HasEntryTime)
            .ThenBy(x => x.Entry)
            .ToList();

        int index = 1;
        foreach (var row in sorted)
        {
            TimeSpan duration = row.HasEntryTime ? DateTime.Now - row.Entry : TimeSpan.Zero;
            bool due = row.Fee > 0;
            data.Rows.Add(index++, row.Plate, row.IncidentCount > 0 ? row.IncidentCount.ToString("N0", Tr) : "—",
                row.HasEntryTime ? row.Entry.ToString("dd.MM.yyyy HH:mm", Tr) : "Tarih Hatalı",
                row.HasEntryTime ? FormatDuration(duration) : "—",
                row.HasEntryTime ? row.Fee.ToString("C2", Tr) : "—",
                row.IsExempt ? "Ödemeden Muaf" : !row.HasEntryTime ? "Kontrol Gerekli" : due ? "Ödeme Bekliyor" : "Ücretsiz");
        }

        // Sütunları veri kaynağından otomatik üretmek yerine açıkça tanımla.
        // Böylece DataGridViewColumnCollection[string] null dönme hatası oluşmaz.
        _insideGrid.DataSource = null;
        _insideGrid.AutoGenerateColumns = false;
        if (_insideGrid.Columns.Count == 0)
        {
            _insideGrid.Columns.Add(CreateBoundTextColumn("OrderNo", "Sıra", "Sıra", 40));
            var plateColumn = CreateBoundTextColumn("Plate", "Plate", "Plaka", 90);
            plateColumn.DefaultCellStyle.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
            _insideGrid.Columns.Add(plateColumn);
            var incidentCountColumn = CreateBoundTextColumn("IncidentCount", "Vukuat", "Vukuat", 48);
            incidentCountColumn.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            _insideGrid.Columns.Add(incidentCountColumn);
            _insideGrid.Columns.Add(CreateBoundTextColumn("EntryTime", "Giriş Tarihi", "Giriş Tarihi", 130));
            _insideGrid.Columns.Add(CreateBoundTextColumn("Duration", "İçeride Kalma Süresi", "İçeride Kalma Süresi", 115));
            _insideGrid.Columns.Add(CreateBoundTextColumn("Fee", "Ücret", "Ücret", 85));
            _insideGrid.Columns.Add(CreateBoundTextColumn("Status", "Durum", "Durum", 112));
        }
        _insideGrid.DataSource = data;
        _gridCountLabel.Text = $"({rows.Count} araç)";
        ApplyInsideGridFilter();
        RestoreInsideGridSelection(selectedPlate, currentColumnName, gridHadFocus);
    }

    private void RestoreInsideGridSelection(string? plate, string? columnName, bool restoreFocus)
    {
        if (string.IsNullOrWhiteSpace(plate))
            return;

        foreach (DataGridViewRow row in _insideGrid.Rows)
        {
            if (!string.Equals(row.Cells["Plate"].Value?.ToString(), plate, StringComparison.OrdinalIgnoreCase))
                continue;

            DataGridViewCell cell =
                !string.IsNullOrEmpty(columnName) && _insideGrid.Columns.Contains(columnName)
                    ? row.Cells[columnName]
                    : row.Cells["Plate"];
            if (!cell.Visible)
                cell = row.Cells["Plate"];
            _insideGrid.CurrentCell = cell;
            row.Selected = true;
            if (restoreFocus)
                _insideGrid.Focus();
            _insideGrid.InvalidateRow(row.Index);
            return;
        }
    }

    private void ApplyInsideGridFilter()
    {
        if (_insideGrid?.DataSource is not DataTable data)
            return;
        string escaped = _insideSearchText.Replace("'", "''").Replace("[", "[[]");
        data.DefaultView.RowFilter = string.IsNullOrWhiteSpace(escaped)
            ? string.Empty
            : $"Plate LIKE '%{escaped}%'";
    }

    private void FormatInsideGridCell(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.ColumnIndex >= _insideGrid.Columns.Count)
            return;

        if (e.CellStyle is not { } cellStyle)
            return;

        if (_insideGrid.Columns[e.ColumnIndex].Name == "Status" && e.Value is not null)
        {
            string status = e.Value.ToString() ?? string.Empty;
            bool exempt = string.Equals(status, "Ödemeden Muaf", StringComparison.OrdinalIgnoreCase);
            bool due = string.Equals(status, "Ödeme Bekliyor", StringComparison.OrdinalIgnoreCase);
            bool needsReview = string.Equals(status, "Kontrol Gerekli", StringComparison.OrdinalIgnoreCase);
            cellStyle.ForeColor = exempt
                ? Color.FromArgb(145, 103, 0)
                : due ? _red : needsReview ? Color.FromArgb(168, 88, 0) : _green;
            cellStyle.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            cellStyle.BackColor = exempt
                ? Color.FromArgb(255, 246, 204)
                : due ? Color.FromArgb(255, 239, 240)
                : needsReview ? Color.FromArgb(255, 238, 214)
                : Color.FromArgb(237, 249, 241);
        }
        else if (_insideGrid.Columns[e.ColumnIndex].Name == "IncidentCount" &&
                 int.TryParse(Convert.ToString(e.Value, CultureInfo.InvariantCulture), out int incidentCount) && incidentCount > 0)
        {
            cellStyle.ForeColor = _red;
            cellStyle.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        }

        cellStyle.SelectionBackColor = cellStyle.BackColor.IsEmpty ? Color.White : cellStyle.BackColor;
        cellStyle.SelectionForeColor = cellStyle.ForeColor.IsEmpty ? _text : cellStyle.ForeColor;
    }

    private void DataGridView_DataError(object? sender, DataGridViewDataErrorEventArgs e)
    {
        var grid = sender as DataGridView;
        string columnName = grid is not null && e.ColumnIndex >= 0 && e.ColumnIndex < grid.Columns.Count
            ? grid.Columns[e.ColumnIndex].Name
            : "Bilinmeyen sütun";
        string cellType = grid is not null && e.ColumnIndex >= 0 && e.ColumnIndex < grid.Columns.Count
            ? grid.Columns[e.ColumnIndex].CellTemplate?.GetType().Name ?? "Bilinmeyen hücre"
            : "Bilinmeyen hücre";

        AppErrorLog.Write(new InvalidOperationException(
            $"DataGridView veri hatası. Sütun: {columnName}; hücre türü: {cellType}; satır: {e.RowIndex}.",
            e.Exception));
        e.ThrowException = false;
        e.Cancel = true;
    }

    private void DrawInsideGridSelectionBorder(object? sender, DataGridViewRowPostPaintEventArgs e)
    {
        if (!_insideGrid.Rows[e.RowIndex].Selected)
            return;

        Rectangle bounds = e.RowBounds;
        bounds.Width = Math.Min(bounds.Width, _insideGrid.ClientSize.Width) - 1;
        bounds.Height -= 1;
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return;

        using var pen = new Pen(_blue, 2F);
        e.Graphics.DrawRectangle(pen, bounds);
    }

    private void RefreshStatistics()
    {
        using var connection = OpenDatabase();
        string today = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        int inside = ReadScalarInt(connection, "SELECT COUNT(*) FROM Visits WHERE ExitTime IS NULL;");
        int due = 0;

        using (var command = connection.CreateCommand())
        {
            command.CommandText = @"
SELECT v.EntryTime,v.TariffFreeMinutes,v.TariffFlatFee,v.TariffJson,
       EXISTS (
           SELECT 1 FROM ExemptVehicles e
           WHERE REPLACE(REPLACE(UPPER(TRIM(e.Plate)), ' ', ''), '-', '') =
                 REPLACE(REPLACE(UPPER(TRIM(v.Plate)), ' ', ''), '-', '')
       ) AS IsExempt
FROM Visits v
WHERE v.ExitTime IS NULL;";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                if (Convert.ToInt32(reader.GetValue(4), CultureInfo.InvariantCulture) != 0)
                    continue;

                if (!DateTime.TryParse(reader.GetString(0), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime entry))
                    continue;
                decimal fee = CalculateFee(entry, DateTime.Now, reader.IsDBNull(3) ? null : reader.GetString(3),
                    reader.GetInt32(1), Convert.ToDecimal(reader.GetDouble(2), CultureInfo.InvariantCulture));
                if (fee > 0)
                    due++;
            }
        }

        decimal revenue = ReadScalarDecimal(connection,
            "SELECT COALESCE(SUM(Fee),0) FROM Visits WHERE Paid=1 AND substr(PaymentTime,1,10)=$day;", today);
        int paidVehicles = ReadScalarInt(connection,
            "SELECT COUNT(DISTINCT Plate) FROM Visits WHERE Paid=1 AND substr(PaymentTime,1,10)=$day;", today);
        int visits = ReadScalarInt(connection,
            "SELECT COUNT(*) FROM Visits WHERE substr(EntryTime,1,10)=$day;", today);

        if (_insideStat is { IsDisposed: false }) _insideStat.Text = inside.ToString(Tr);
        if (_dueStat is { IsDisposed: false }) _dueStat.Text = due.ToString(Tr);
        if (_revenueStat is { IsDisposed: false }) _revenueStat.Text = revenue.ToString("C2", Tr);
        if (_paidVehiclesStat is { IsDisposed: false }) _paidVehiclesStat.Text = paidVehicles.ToString(Tr);
        if (_visitsStat is { IsDisposed: false }) _visitsStat.Text = visits.ToString(Tr);
    }

    private static int ReadScalarInt(SqliteConnection connection, string sql, string? day = null)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        if (day != null) command.Parameters.AddWithValue("$day", day);
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static decimal ReadScalarDecimal(SqliteConnection connection, string sql, string day)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$day", day);
        return Convert.ToDecimal(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private void LoadEntryPlateChoices()
    {
        if (_entryPlateCombo == null || _entryPlateCombo.IsDisposed)
            return;
        string current = _entryPlateCombo.Text;
        var plates = new List<string>();
        using (var connection = OpenDatabase())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT Plate FROM KnownPlates WHERE TRIM(COALESCE(Plate,''))<>'' ORDER BY Plate;";
            using var reader = command.ExecuteReader();
            while (reader.Read()) plates.Add(reader.GetString(0));
        }

        bool choicesChanged = _entryPlateCombo.Items.Count != plates.Count;
        if (!choicesChanged)
        {
            for (int i = 0; i < plates.Count; i++)
            {
                if (!string.Equals(_entryPlateCombo.Items[i]?.ToString(), plates[i], StringComparison.Ordinal))
                {
                    choicesChanged = true;
                    break;
                }
            }
        }
        if (!choicesChanged)
            return;

        int selectionStart = _entryPlateCombo.SelectionStart;
        int selectionLength = _entryPlateCombo.SelectionLength;
        _entryPlateCombo.BeginUpdate();
        try
        {
            _entryPlateCombo.Items.Clear();
            _entryPlateCombo.Items.AddRange(plates.Cast<object>().ToArray());
            _entryPlateCombo.Text = current;
        }
        finally
        {
            _entryPlateCombo.EndUpdate();
        }

        selectionStart = Math.Min(selectionStart, _entryPlateCombo.Text.Length);
        _entryPlateCombo.SelectionStart = selectionStart;
        _entryPlateCombo.SelectionLength = Math.Min(selectionLength, _entryPlateCombo.Text.Length - selectionStart);
    }

    private void LoadExitPlateChoices()
    {
        if (_exitPlateCombo == null || _exitPlateCombo.IsDisposed)
            return;
        string selected = _exitPlateCombo.SelectedItem?.ToString() ?? string.Empty;
        string filter = _exitSearchBox?.Text.Trim() ?? string.Empty;
        var plates = new List<string>();
        using (var connection = OpenDatabase())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT Plate FROM Visits WHERE ExitTime IS NULL GROUP BY Plate ORDER BY Plate;";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                string plate = reader.GetString(0);
                if (string.IsNullOrWhiteSpace(filter) || plate.Contains(filter, StringComparison.OrdinalIgnoreCase))
                    plates.Add(plate);
            }
        }

        _exitPlateCombo.BeginUpdate();
        _exitPlateCombo.Items.Clear();
        _exitPlateCombo.Items.AddRange(plates.Cast<object>().ToArray());
        if (plates.Contains(selected))
            _exitPlateCombo.SelectedItem = selected;
        else if (_exitPlateCombo.Items.Count > 0)
            _exitPlateCombo.SelectedIndex = 0;
        _exitPlateCombo.EndUpdate();
        UpdateSelectedVehicle();
    }

    private void UpdateSelectedVehicle()
    {
        if (_selectedDurationLabel == null || _selectedFeeLabel == null ||
            _selectedDurationLabel.IsDisposed || _selectedFeeLabel.IsDisposed ||
            _exitPlateCombo == null || _exitPlateCombo.IsDisposed || _exitPlateCombo.SelectedItem == null)
        {
            if (_selectedDurationLabel != null) _selectedDurationLabel.Text = "Süre: -";
            if (_selectedFeeLabel != null) _selectedFeeLabel.Text = "Ücret: -";
            return;
        }

        using var connection = OpenDatabase();
        string plate = _exitPlateCombo.SelectedItem.ToString() ?? string.Empty;
        DateTime entry;
        int freeMinutes;
        decimal flatFee;
        string? tariffJson;
        using (var command = connection.CreateCommand())
        {
            command.CommandText = @"
SELECT EntryTime,TariffFreeMinutes,TariffFlatFee,TariffJson
FROM Visits WHERE Plate=$plate AND ExitTime IS NULL ORDER BY rowid DESC LIMIT 1;";
            command.Parameters.AddWithValue("$plate", plate);
            using var reader = command.ExecuteReader();
            if (!reader.Read())
            {
                _selectedDurationLabel.Text = "Süre: -";
                _selectedFeeLabel.Text = "Ücret: -";
                return;
            }
            if (!DateTime.TryParse(reader.GetString(0), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out entry))
                return;
            freeMinutes = reader.GetInt32(1);
            flatFee = Convert.ToDecimal(reader.GetDouble(2), CultureInfo.InvariantCulture);
            tariffJson = reader.IsDBNull(3) ? null : reader.GetString(3);
        }

        TimeSpan duration = DateTime.Now - entry;
        string? exemptionReason = GetExemptVehicleReason(connection, plate);
        decimal fee = string.IsNullOrWhiteSpace(exemptionReason)
            ? CalculateFee(entry, DateTime.Now, tariffJson, freeMinutes, flatFee)
            : 0m;
        _selectedDurationLabel.Text = "Süre: " + FormatDuration(duration);
        _selectedFeeLabel.Text = string.IsNullOrWhiteSpace(exemptionReason)
            ? "Ücret: " + fee.ToString("C2", Tr)
            : "Ücret: Ödemeden Muaf";
    }

    private static string FormatDuration(TimeSpan duration)
    {
        int totalMinutes = Math.Max(0, (int)duration.TotalMinutes);
        int days = totalMinutes / 1440;
        int hours = (totalMinutes % 1440) / 60;
        int minutes = totalMinutes % 60;
        if (days > 0) return $"{days} gün {hours} sa {minutes} dk";
        if (hours > 0) return $"{hours} sa {minutes} dk";
        return $"{minutes} dk";
    }

    private void UpdateClock()
    {
        if (_dateLabel == null || _clockLabel == null || _dateLabel.IsDisposed || _clockLabel.IsDisposed)
            return;
        _dateLabel.Text = DateTime.Now.ToString("dd MMMM yyyy dddd", Tr);
        _clockLabel.Text = DateTime.Now.ToString("HH:mm", Tr);
    }

    #endregion

    #region Reports and plate history









    private void ExportGridToCsv(DataGridView grid, string suggestedName)
    {
        if (grid.DataSource is not DataTable table)
        {
            MessageBox.Show("Dışa aktarılacak rapor bulunmuyor.", "CSV Dışa Aktarma", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        using var dialog = new SaveFileDialog { Filter = "CSV Dosyası (*.csv)|*.csv", FileName = suggestedName };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        var lines = new List<string>();
        lines.Add(string.Join(";", table.Columns.Cast<DataColumn>().Select(x => CsvEscape(x.ColumnName))));
        foreach (DataRow row in table.Rows)
            lines.Add(string.Join(";", row.ItemArray.Select(x => CsvEscape(Convert.ToString(x, Tr) ?? string.Empty))));
        File.WriteAllLines(dialog.FileName, lines, new System.Text.UTF8Encoding(true));
        MessageBox.Show("CSV raporu kaydedildi.", "Dışa Aktarma", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private static string CsvEscape(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";

    #endregion

    #region Settings: tariff and backup





    private void LoadTiersIntoTable(DataTable table)
    {
        using var connection = OpenDatabase();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT FromMinute,ToMinute,Fee FROM TariffTiers ORDER BY FromMinute;";
        using var reader = command.ExecuteReader();
        while (reader.Read())
            table.Rows.Add(reader.GetInt32(0), reader.IsDBNull(1) ? DBNull.Value : reader.GetInt32(1), Convert.ToDecimal(reader.GetDouble(2), CultureInfo.InvariantCulture));
    }

    private void TariffTiersGrid_EditingControlShowing(object? sender, DataGridViewEditingControlShowingEventArgs e)
    {
        if (e.Control is not DataGridViewTextBoxEditingControl editor)
            return;

        editor.KeyPress -= TariffTiersGrid_KeyPress;
        editor.KeyPress += TariffTiersGrid_KeyPress;
    }

    private void TariffTiersGrid_KeyPress(object? sender, KeyPressEventArgs e)
    {
        if (char.IsControl(e.KeyChar) || (e.KeyChar >= '0' && e.KeyChar <= '9'))
            return;

        if (sender is DataGridViewTextBoxEditingControl editor &&
            editor.EditingControlDataGridView?.CurrentCell?.OwningColumn?.Name == "Fee" &&
            (e.KeyChar == '.' || e.KeyChar == ','))
        {
            string currentText = editor.Text.Remove(editor.SelectionStart, editor.SelectionLength);
            if (!currentText.Contains('.') && !currentText.Contains(','))
                return;
        }

        e.Handled = true;
    }

    private void TariffTiersGrid_CellValidating(object? sender, DataGridViewCellValidatingEventArgs e)
    {
        if (sender is not DataGridView grid || e.RowIndex < 0 || e.ColumnIndex < 0)
            return;

        string columnName = grid.Columns[e.ColumnIndex].Name;
        string value = Convert.ToString(e.FormattedValue, CultureInfo.CurrentCulture)?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(value))
        {
            grid.Rows[e.RowIndex].ErrorText = string.Empty;
            return;
        }

        bool valid = columnName == "Fee"
            ? decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out _) ||
              decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _)
            : int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _);

        grid.Rows[e.RowIndex].ErrorText = valid ? string.Empty : "Bu alana yalnızca rakam girilebilir.";
        e.Cancel = !valid;
    }

    private void TariffTiersGrid_CellParsing(object? sender, DataGridViewCellParsingEventArgs e)
    {
        if (sender is not DataGridView grid || e.ColumnIndex < 0 || e.ColumnIndex >= grid.Columns.Count ||
            grid.Columns[e.ColumnIndex].Name != "Fee" || e.Value is not string value)
        {
            return;
        }

        if (decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out decimal fee) ||
            decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out fee))
        {
            e.Value = fee;
            e.ParsingApplied = true;
        }
    }

    private void SaveParkingClosingReminderSettings(DateTimePicker reminderTimePicker)
    {
        try
        {
            string reminderTime = reminderTimePicker.Value.ToString("HH:mm", CultureInfo.InvariantCulture);
            using var connection = OpenDatabase();
            using var transaction = connection.BeginTransaction();
            SaveSetting(connection, transaction, ParkingClosingReminderTimeSetting, reminderTime);
            WriteAudit(connection, transaction, "Kapanış Uyarı Saati Güncellendi", reminderTime);
            transaction.Commit();

            _lastParkingClosingReminderCheck = DateTime.MinValue;
            MessageBox.Show($"Kapanış uyarı saati {reminderTime} olarak kaydedildi.",
                "Bildirim Ayarları", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Kapanış uyarı saati kaydedilemedi:\n" + ex.Message,
                "Bildirim Ayarları", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void LoadExemptVehicles(DataGridView grid)
    {
        var table = new DataTable();
        table.Columns.Add("Plaka", typeof(string));
        table.Columns.Add("Muafiyet Sebebi", typeof(string));

        using (var connection = OpenDatabase())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT Plate,Reason FROM ExemptVehicles ORDER BY Plate;";
            using var reader = command.ExecuteReader();
            while (reader.Read())
                table.Rows.Add(reader.GetString(0), reader.GetString(1));
        }

        BindTextTable(grid, table);
    }

    private void SaveExemptVehicle(TextBox plateTextBox, TextBox reasonTextBox, DataGridView grid)
    {
        string plate = NormalizePlate(plateTextBox.Text);
        if (!IsValidTurkishPlate(plate))
        {
            MessageBox.Show("Geçerli bir plaka girin. Örnek: 03 ABC 123", "Muaf Araç",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            plateTextBox.Focus();
            return;
        }

        string reason = reasonTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(reason))
        {
            MessageBox.Show("Ödemeden muaf olma sebebini yazın.", "Muaf Araç",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            reasonTextBox.Focus();
            return;
        }

        try
        {
            using var connection = OpenDatabase();
            using var transaction = connection.BeginTransaction();
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"
INSERT INTO ExemptVehicles(Plate,Reason,CreatedAt)
VALUES($plate,$reason,$created)
ON CONFLICT(Plate) DO UPDATE SET Reason=excluded.Reason;";
                command.Parameters.AddWithValue("$plate", plate);
                command.Parameters.AddWithValue("$reason", reason);
                command.Parameters.AddWithValue("$created", DateTime.Now.ToString("O", CultureInfo.InvariantCulture));
                command.ExecuteNonQuery();
            }
            using (var known = connection.CreateCommand())
            {
                known.Transaction = transaction;
                known.CommandText = "INSERT OR IGNORE INTO KnownPlates(Plate) VALUES($plate);";
                known.Parameters.AddWithValue("$plate", plate);
                known.ExecuteNonQuery();
            }
            WriteAudit(connection, transaction, "Muaf Araç Kaydedildi", $"{plate} | {reason}");
            transaction.Commit();

            LoadExemptVehicles(grid);
            plateTextBox.Clear();
            reasonTextBox.Clear();
            RefreshDashboard();
            MessageBox.Show($"{plate} plakalı araç muaf araç listesine kaydedildi.", "Muaf Araç",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Muaf araç kaydedilemedi:\n" + ex.Message, "Muaf Araç Hatası",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void DeleteExemptVehicle(DataGridView grid, TextBox plateTextBox, TextBox reasonTextBox)
    {
        if (grid.CurrentRow == null || grid.CurrentRow.IsNewRow)
        {
            MessageBox.Show("Silinecek muaf araç kaydını seçin.", "Muaf Araç",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        string plate = grid.CurrentRow.Cells["Plaka"].Value?.ToString() ?? string.Empty;
        if (MessageBox.Show(
                $"{plate} plakalı aracın muafiyeti kaldırılacak. Araç içerideyse bundan sonra ücretlendirmeye tabi olur. Devam edilsin mi?",
                "Muafiyeti Kaldır", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
        {
            return;
        }

        try
        {
            using var connection = OpenDatabase();
            using var transaction = connection.BeginTransaction();
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "DELETE FROM ExemptVehicles WHERE Plate=$plate COLLATE NOCASE;";
                command.Parameters.AddWithValue("$plate", plate);
                command.ExecuteNonQuery();
            }
            WriteAudit(connection, transaction, "Muaf Araç Silindi", plate);
            transaction.Commit();

            plateTextBox.Clear();
            reasonTextBox.Clear();
            LoadExemptVehicles(grid);
            RefreshDashboard();
        }
        catch (Exception ex)
        {
            MessageBox.Show("Muaf araç silinemedi:\n" + ex.Message, "Muaf Araç Hatası",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void SaveTariffSettings(NumericUpDown free, NumericUpDown flatFee, ComboBox mode, DataGridView tiersGrid)
    {
        try
        {
            var tiers = new List<TariffTier>();
            if (mode.SelectedIndex == 1)
            {
                tiersGrid.EndEdit();
                if (tiersGrid.DataSource is not DataTable table)
                    throw new InvalidOperationException("Tarife tablosu okunamadı.");

                foreach (DataRow row in table.Rows)
                {
                    if (row.RowState == DataRowState.Deleted || row["FromMinute"] == DBNull.Value || row["Fee"] == DBNull.Value)
                        continue;
                    int from = Convert.ToInt32(row["FromMinute"], CultureInfo.InvariantCulture);
                    int? to = row["ToMinute"] == DBNull.Value || string.IsNullOrWhiteSpace(row["ToMinute"].ToString())
                        ? null : Convert.ToInt32(row["ToMinute"], CultureInfo.InvariantCulture);
                    decimal fee = Convert.ToDecimal(row["Fee"], CultureInfo.InvariantCulture);
                    if (from <= free.Value || (to.HasValue && to.Value < from) || fee < 0)
                        throw new InvalidOperationException("Her tarife aralığı ücretsiz süreden sonra başlamalı; bitiş başlangıçtan küçük ve ücret negatif olamaz.");
                    tiers.Add(new TariffTier { FromMinute = from, ToMinute = to, Fee = fee });
                }
                tiers = tiers.OrderBy(x => x.FromMinute).ToList();
                if (tiers.Count == 0)
                    throw new InvalidOperationException("Kademeli tarife seçildiğinde en az bir süre aralığı tanımlanmalıdır.");
                for (int i = 0; i < tiers.Count - 1; i++)
                {
                    int? toMinute = tiers[i].ToMinute;
                    if (!toMinute.HasValue || toMinute.Value >= tiers[i + 1].FromMinute)
                        throw new InvalidOperationException("Tarife aralıkları çakışıyor. Bitiş dakikalarını kontrol edin.");
                }
            }

            using var connection = OpenDatabase();
            using var transaction = connection.BeginTransaction();
            SaveSetting(connection, transaction, "FreeMinutes", ((int)free.Value).ToString(CultureInfo.InvariantCulture));
            SaveSetting(connection, transaction, "FlatFee", flatFee.Value.ToString(CultureInfo.InvariantCulture));
            SaveSetting(connection, transaction, "TariffMode", mode.SelectedIndex == 1 ? "Tiered" : "Flat");
            if (mode.SelectedIndex == 1)
            {
                ExecuteNonQuery(connection, transaction, "DELETE FROM TariffTiers;");
                foreach (var tier in tiers)
                {
                    using var insert = connection.CreateCommand();
                    insert.Transaction = transaction;
                    insert.CommandText = "INSERT INTO TariffTiers(FromMinute,ToMinute,Fee) VALUES($from,$to,$fee);";
                    insert.Parameters.AddWithValue("$from", tier.FromMinute);
                    insert.Parameters.AddWithValue("$to", tier.ToMinute.HasValue ? tier.ToMinute.Value : DBNull.Value);
                    insert.Parameters.AddWithValue("$fee", (double)tier.Fee);
                    insert.ExecuteNonQuery();
                }
            }
            WriteAudit(connection, transaction, "Tarife Güncellendi", mode.SelectedIndex == 1 ? "Kademeli" : "Sabit");
            transaction.Commit();
            MessageBox.Show("Tarife ayarları kaydedildi. Değişiklikler bundan sonra yapılacak araç girişlerine uygulanacaktır.",
                "Ayarlar", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Tarife ayarları kaydedilemedi:\n" + ex.Message, "Tarife Hatası", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ResetTariffSettings(NumericUpDown free, NumericUpDown flatFee, ComboBox mode, DataGridView tiersGrid)
    {
        if (MessageBox.Show(
                "Tarife ayarları varsayılan değerlere döndürülüp kaydedilecek. Değişiklik yeni araç girişlerine uygulanır; mevcut kayıtlar etkilenmez. Devam edilsin mi?",
                "Tarife Ayarlarını Sıfırla", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
        {
            return;
        }

        try
        {
            tiersGrid.EndEdit();
            using var connection = OpenDatabase();
            using var transaction = connection.BeginTransaction();
            SaveSetting(connection, transaction, "FreeMinutes", "90");
            SaveSetting(connection, transaction, "FlatFee", "45");
            SaveSetting(connection, transaction, "TariffMode", "Flat");
            ExecuteNonQuery(connection, transaction, @"
DELETE FROM TariffTiers;
INSERT INTO TariffTiers(FromMinute,ToMinute,Fee) VALUES
    (91,180,45),
    (181,360,90),
    (361,720,135),
    (721,1440,180),
    (1441,NULL,225);");
            WriteAudit(connection, transaction, "Tarife Varsayılana Sıfırlandı", "Ücretsiz süre: 90 dk; sabit ücret: 45 TL; tarife türü: Sabit.");
            transaction.Commit();

            free.Value = 90;
            flatFee.Value = 45;
            mode.SelectedIndex = 0;
            if (tiersGrid.DataSource is DataTable tiers)
            {
                tiers.Clear();
                tiers.Rows.Add(91, 180, 45m);
                tiers.Rows.Add(181, 360, 90m);
                tiers.Rows.Add(361, 720, 135m);
                tiers.Rows.Add(721, 1440, 180m);
                tiers.Rows.Add(1441, DBNull.Value, 225m);
            }

            MessageBox.Show("Tarife ayarları varsayılan değerlere döndürüldü.",
                "Ayarlar", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Tarife ayarları sıfırlanamadı:\n" + ex.Message,
                "Tarife Hatası", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }



    private void CreateAutomaticDailyBackup()
    {
        try
        {
            string folder = Path.Combine(Path.GetDirectoryName(_databasePath)!, "Backups");
            Directory.CreateDirectory(folder);
            string backupPath = Path.Combine(folder, $"arac_takip_{DateTime.Today:yyyyMMdd}.db");
            if (!File.Exists(backupPath))
            {
                using var source = OpenDatabase();
                using var destination = new SqliteConnection($"Data Source={backupPath};Mode=ReadWriteCreate;");
                destination.Open();
                source.BackupDatabase(destination);
            }

            foreach (string oldBackup in Directory.GetFiles(folder, "arac_takip_*.db"))
            {
                if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(oldBackup).Replace("arac_takip_", ""),
                    "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime backupDate) &&
                    backupDate.Date < DateTime.Today.AddDays(-30))
                {
                    try { File.Delete(oldBackup); } catch { /* Yedek temizliği uygulamanın açılmasını engellemez. */ }
                }
            }
        }
        catch
        {
            // Otomatik yedekleme başarısız olsa bile ana uygulama açılabilir; kullanıcı Ayarlar > Yedekleme'den manuel yedek alabilir.
        }
    }

    private void BackupDatabase()
    {
        using var dialog = new SaveFileDialog { Filter = "SQLite Veritabanı (*.db)|*.db", FileName = $"arac_takip_yedek_{DateTime.Now:yyyyMMdd_HHmm}.db" };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        try
        {
            using var source = OpenDatabase();
            using var destination = new SqliteConnection($"Data Source={dialog.FileName};Mode=ReadWriteCreate;");
            destination.Open();
            source.BackupDatabase(destination);
            MessageBox.Show("Veritabanı yedeği başarıyla oluşturuldu.", "Yedekleme", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Yedekleme başarısız:\n" + ex.Message, "Yedekleme Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void RestoreDatabase()
    {
        using var dialog = new OpenFileDialog { Filter = "SQLite Veritabanı (*.db)|*.db", Title = "Geri yüklenecek yedeği seçin" };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        if (MessageBox.Show("Seçilen yedek mevcut veritabanının üzerine yüklenecek. Önce mevcut veritabanı otomatik olarak yedeklenecek. Devam edilsin mi?",
            "Geri Yükleme Onayı", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;

        try
        {
            // Yedeğin SQLite olarak açılabildiğini ve bütünlük kontrolünü doğrula.
            using (var check = new SqliteConnection($"Data Source={dialog.FileName};Mode=ReadOnly;"))
            {
                check.Open();
                using var integrity = check.CreateCommand();
                integrity.CommandText = "PRAGMA quick_check;";
                if (!string.Equals(integrity.ExecuteScalar()?.ToString(), "ok", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Seçilen yedek veritabanı bütünlük kontrolünden geçemedi.");
            }

            string automaticBackup = _databasePath + ".before_restore_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            using (var source = OpenDatabase())
            using (var destination = new SqliteConnection($"Data Source={automaticBackup};Mode=ReadWriteCreate;"))
            {
                destination.Open();
                source.BackupDatabase(destination);
            }
            File.Copy(dialog.FileName, _databasePath, true);
            MessageBox.Show("Yedek geri yüklendi. Değişikliklerin tamamen uygulanması için programı kapatıp yeniden açın.",
                "Geri Yükleme", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Geri yükleme başarısız:\n" + ex.Message, "Geri Yükleme Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    #endregion

    private const string AuthorProfileUrl = "https://github.com/krrveth";

    private static string DecryptAttribution()
    {
        byte[] encrypted = { 23, 59, 62, 63, 122, 56, 35, 122, 49, 40, 40, 44, 63, 46, 50 };
        const byte key = 0x5A;
        for (int i = 0; i < encrypted.Length; i++)
            encrypted[i] ^= key;
        return System.Text.Encoding.UTF8.GetString(encrypted);
    }

    private void AttributionLinkLabel_LinkClicked(object? sender, LinkLabelLinkClickedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(AuthorProfileUrl) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show("GitHub profili açılamadı:\n" + ex.Message,
                "Bağlantı Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
