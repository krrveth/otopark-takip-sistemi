//------------------------------------------------------------------------------
// Form1.UI.cs
// Runtime'da açılan rapor, geçmiş ve ayarlar sayfalarının yardımcı arayüzleri.
// Ana otopark takip ekranı Form1.Designer.cs içinde standart WinForms Designer
// kontrolleri olarak tanımlanmıştır.
//------------------------------------------------------------------------------
using System;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace Aractakip;

public partial class Form1
{
    private void ShowVehicleTrackingPage()
    {
        if (_reportsTab.Controls.Count == 0)
            _reportsTab.Controls.Add(BuildReports());
        if (_historyTab.Controls.Count == 0)
            _historyTab.Controls.Add(BuildPlateHistory());
        if (_settingsTab.Controls.Count == 0)
            _settingsTab.Controls.Add(BuildSettingsPage());

        _mainTabs.SelectedTab = _dashboardTab;
    }

    private Panel CreateCardPanel() => new()
    {
        Dock = DockStyle.Fill,
        BackColor = Color.White,
        BorderStyle = BorderStyle.FixedSingle,
        Margin = Padding.Empty,
        Padding = new Padding(1)
    };

    private Label SectionHeading(string text) => new()
    {
        Text = text,
        Dock = DockStyle.Fill,
        Font = new Font("Segoe UI", 12F, FontStyle.Bold),
        ForeColor = _text,
        TextAlign = ContentAlignment.MiddleLeft,
        AutoEllipsis = true
    };

    private TextBox CreateTextBox(string placeholder) => new()
    {
        Dock = DockStyle.Fill,
        Font = new Font("Segoe UI", 10F),
        PlaceholderText = placeholder,
        BorderStyle = BorderStyle.FixedSingle,
        Margin = new Padding(0, 2, 0, 2)
    };

    private Button CreateActionButton(string text, Color background, Color foreground)
    {
        var button = new Button
        {
            Text = text,
            Dock = DockStyle.Fill,
            BackColor = background,
            ForeColor = foreground,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 10F, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 2, 0, 0)
        };
        button.FlatAppearance.BorderSize = 0;
        return button;
    }

    private Button CreateSmallButton(string text)
    {
        var button = new Button
        {
            Text = text,
            Dock = DockStyle.Fill,
            BackColor = Color.White,
            ForeColor = _navy,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
            Margin = new Padding(3, 3, 3, 3),
            Cursor = Cursors.Hand
        };
        button.FlatAppearance.BorderColor = _line;
        button.FlatAppearance.BorderSize = 1;
        return button;
    }

    private Control BuildReports()
    {
        var tabs = new TabControl
        {
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 9.5F),
            Padding = new Point(12, 5)
        };

        tabs.TabPages.Add(CreateAnalyticsTab(AnalyticsPeriod.Daily, "Günlük"));
        tabs.TabPages.Add(CreateAnalyticsTab(AnalyticsPeriod.Weekly, "Haftalık"));
        tabs.TabPages.Add(CreateAnalyticsTab(AnalyticsPeriod.Monthly, "Aylık"));
        tabs.TabPages.Add(CreateAnalyticsTab(AnalyticsPeriod.Yearly, "Yıllık"));

        var operationsTab = new TabPage("İşlem Listesi") { BackColor = Color.White, Padding = new Padding(8) };
        operationsTab.Controls.Add(BuildDetailedReports());
        tabs.TabPages.Add(operationsTab);
        return tabs;
    }

    private TabPage CreateAnalyticsTab(AnalyticsPeriod period, string title)
    {
        var page = new TabPage(title) { BackColor = Color.White, Padding = new Padding(12) };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.White
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var toolbar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Padding = new Padding(0, 0, 0, 8) };
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 205));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 142));
        toolbar.Controls.Add(SectionHeading(title + " araç girişleri ve tahsilat özeti"), 0, 0);

        var selectedDate = new DateTimePicker
        {
            Dock = DockStyle.Fill,
            Format = DateTimePickerFormat.Custom,
            CustomFormat = period == AnalyticsPeriod.Yearly ? "yyyy" : "dd MMMM yyyy",
            ShowUpDown = period == AnalyticsPeriod.Yearly,
            Value = DateTime.Today,
            Font = new Font("Segoe UI", 9.5F),
            Margin = new Padding(4, 7, 8, 4)
        };
        toolbar.Controls.Add(selectedDate, 1, 0);

        var refresh = CreateSmallButton("Raporu Güncelle");
        toolbar.Controls.Add(refresh, 2, 0);
        layout.Controls.Add(toolbar, 0, 0);

        var metrics = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(0, 2, 0, 10) };
        metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        var entriesValue = CreateMetricCard(metrics, 0, "Toplam Araç Girişi", _blue);
        var collectionsValue = CreateMetricCard(metrics, 1, "Toplam Tahsilat", _green);
        layout.Controls.Add(metrics, 0, 1);

        var charts = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(0, 2, 0, 0) };
        charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        var entryChart = new AnalyticsBarChart("Araç Giriş Sayısı", _blue, false) { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 8, 0) };
        var collectionChart = new AnalyticsBarChart("Tahsilat Tutarı", _green, true) { Dock = DockStyle.Fill, Margin = new Padding(8, 0, 0, 0) };
        charts.Controls.Add(entryChart, 0, 0);
        charts.Controls.Add(collectionChart, 1, 0);
        layout.Controls.Add(charts, 0, 2);
        page.Controls.Add(layout);

        void LoadAnalytics()
        {
            DateTime chosen = selectedDate.Value.Date;
            DateTime start;
            int bucketCount;
            string[] labels;
            switch (period)
            {
                case AnalyticsPeriod.Daily:
                    start = chosen;
                    bucketCount = 24;
                    labels = Enumerable.Range(0, bucketCount).Select(hour => hour.ToString("00", CultureInfo.InvariantCulture)).ToArray();
                    break;
                case AnalyticsPeriod.Weekly:
                    int daysFromMonday = ((int)chosen.DayOfWeek + 6) % 7;
                    start = chosen.AddDays(-daysFromMonday);
                    bucketCount = 7;
                    labels = Enumerable.Range(0, bucketCount)
                        .Select(day => start.AddDays(day).ToString("ddd dd", Tr))
                        .ToArray();
                    break;
                case AnalyticsPeriod.Monthly:
                    start = new DateTime(chosen.Year, chosen.Month, 1);
                    bucketCount = DateTime.DaysInMonth(start.Year, start.Month);
                    labels = Enumerable.Range(1, bucketCount).Select(day => day.ToString(CultureInfo.InvariantCulture)).ToArray();
                    break;
                case AnalyticsPeriod.Yearly:
                default:
                    start = new DateTime(chosen.Year, 1, 1);
                    bucketCount = 12;
                    labels = Enumerable.Range(0, bucketCount)
                        .Select(month => start.AddMonths(month).ToString("MMM", Tr))
                        .ToArray();
                    break;
            }

            var entryValues = new decimal[bucketCount];
            var collectionValues = new decimal[bucketCount];
            DateTime end = period switch
            {
                AnalyticsPeriod.Daily => start.AddDays(1),
                AnalyticsPeriod.Weekly => start.AddDays(7),
                AnalyticsPeriod.Monthly => start.AddMonths(1),
                _ => start.AddYears(1)
            };

            using (var connection = OpenDatabase())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"
SELECT EntryTime, PaymentTime, Paid, COALESCE(Fee,0)
FROM Visits
WHERE (substr(EntryTime,1,10) >= $from AND substr(EntryTime,1,10) < $to)
   OR (Paid=1 AND PaymentTime IS NOT NULL AND substr(PaymentTime,1,10) >= $from AND substr(PaymentTime,1,10) < $to);";
                command.Parameters.AddWithValue("$from", start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                command.Parameters.AddWithValue("$to", end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    if (!reader.IsDBNull(0) && DateTime.TryParse(reader.GetString(0), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime entryTime))
                    {
                        int index = GetAnalyticsBucket(period, start, entryTime);
                        if (index >= 0 && index < entryValues.Length)
                            entryValues[index]++;
                    }

                    if (Convert.ToInt32(reader.GetValue(2), CultureInfo.InvariantCulture) == 1 && !reader.IsDBNull(1) &&
                        DateTime.TryParse(reader.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime paymentTime))
                    {
                        int index = GetAnalyticsBucket(period, start, paymentTime);
                        if (index >= 0 && index < collectionValues.Length)
                            collectionValues[index] += Convert.ToDecimal(reader.GetValue(3), CultureInfo.InvariantCulture);
                    }
                }
            }

            entriesValue.Text = entryValues.Sum().ToString("N0", Tr) + " araç";
            collectionsValue.Text = collectionValues.Sum().ToString("C2", Tr);
            entryChart.SetData(labels, entryValues);
            collectionChart.SetData(labels, collectionValues);
        }

        refresh.Click += (_, _) => LoadAnalytics();
        selectedDate.ValueChanged += (_, _) => LoadAnalytics();
        if (LicenseManager.UsageMode != LicenseUsageMode.Designtime)
            LoadAnalytics();
        return page;
    }

    private Label CreateMetricCard(TableLayoutPanel parent, int column, string title, Color accent)
    {
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(column == 0 ? 0 : 8, 0, column == 0 ? 8 : 0, 0),
            Padding = new Padding(15, 9, 12, 8)
        };
        var content = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 42));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 58));
        content.Controls.Add(new Label
        {
            Text = title,
            Dock = DockStyle.Fill,
            ForeColor = Color.FromArgb(105, 113, 128),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, 0);
        var value = new Label
        {
            Text = "—",
            Dock = DockStyle.Fill,
            ForeColor = accent,
            Font = new Font("Segoe UI", 19F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        };
        content.Controls.Add(value, 0, 1);
        card.Controls.Add(content);
        parent.Controls.Add(card, column, 0);
        return value;
    }

    private static int GetAnalyticsBucket(AnalyticsPeriod period, DateTime start, DateTime value) => period switch
    {
        AnalyticsPeriod.Daily when value.Date == start.Date => value.Hour,
        AnalyticsPeriod.Weekly => (value.Date - start.Date).Days,
        AnalyticsPeriod.Monthly when value.Year == start.Year && value.Month == start.Month => value.Day - 1,
        AnalyticsPeriod.Yearly when value.Year == start.Year => value.Month - 1,
        _ => -1
    };

    private Control BuildDetailedReports()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Color.White, Padding = new Padding(12) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 108));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var filters = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 6, RowCount = 3 };
        filters.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
        filters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        filters.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
        filters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        filters.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
        filters.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
        filters.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        filters.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        filters.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        filters.Controls.Add(new Label { Text = "Başlangıç", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
        var from = new DateTimePicker { Dock = DockStyle.Fill, Format = DateTimePickerFormat.Short, Value = DateTime.Today };
        filters.Controls.Add(from, 1, 0);
        filters.Controls.Add(new Label { Text = "Bitiş", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter }, 2, 0);
        var to = new DateTimePicker { Dock = DockStyle.Fill, Format = DateTimePickerFormat.Short, Value = DateTime.Today };
        filters.Controls.Add(to, 3, 0);
        var type = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        type.Items.AddRange(new object[] { "Tüm İşlemler", "Günlük Tahsilat", "Haftalık", "Aylık" });
        type.SelectedIndex = 0;
        filters.Controls.Add(type, 0, 1);
        filters.SetColumnSpan(type, 2);
        filters.Controls.Add(new Label { Text = "Plaka", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 2, 1);
        var plateFilter = CreateTextBox("Tüm plakalar");
        filters.Controls.Add(plateFilter, 3, 1);
        filters.SetColumnSpan(plateFilter, 3);
        var show = CreateSmallButton("Raporu Göster");
        var export = CreateSmallButton("CSV Dışa Aktar");
        filters.Controls.Add(show, 4, 0);
        filters.Controls.Add(export, 5, 0);
        var hint = new Label { Text = "Plaka alanını boş bırakarak tüm plakaları gösterin. Giriş ve çıkış hareketleri en yeniden eskiye sıralanır.", Dock = DockStyle.Fill, ForeColor = Color.FromArgb(105, 113, 128), TextAlign = ContentAlignment.MiddleLeft };
        filters.Controls.Add(hint, 0, 2);
        filters.SetColumnSpan(hint, 6);
        layout.Controls.Add(filters, 0, 0);

        var grid = CreateReportGrid();
        layout.Controls.Add(grid, 0, 1);
        void LoadReport()
        {
            DateTime start = from.Value.Date;
            DateTime end = to.Value.Date;
            string plateFilterValue = new string(plateFilter.Text
                .Where(char.IsLetterOrDigit)
                .Select(char.ToUpperInvariant)
                .ToArray());
            if (type.SelectedIndex == 2) start = end.AddDays(-6);
            if (type.SelectedIndex == 3) start = new DateTime(end.Year, end.Month, 1);
            if (type.SelectedIndex == 1) start = end;
            if (start > end)
            {
                MessageBox.Show("Başlangıç tarihi bitiş tarihinden ileri olamaz.", "Tarih Kontrolü", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var table = new DataTable();
            using var connection = OpenDatabase();
            using var command = connection.CreateCommand();
            command.CommandText = type.SelectedIndex == 1
                ? @"SELECT Plate AS [Plaka], EntryTime AS [Giriş Tarihi], ExitTime AS [Çıkış Tarihi],
                           ROUND(COALESCE(Fee,0),2) AS [Ücret (TL)], PaymentTime AS [Tahsilat Tarihi], 'Kart' AS [Durum]
                    FROM Visits WHERE Paid=1 AND substr(PaymentTime,1,10) BETWEEN $from AND $to
                      AND ($plate='' OR REPLACE(REPLACE(UPPER(TRIM(Plate)), ' ', ''), '-', '')=$plate)
                    ORDER BY ExitTime DESC, EntryTime DESC;"
                : @"SELECT Plate AS [Plaka], MovementTime AS [Hareket Tarihi], Movement AS [Hareket],
                           ROUND(Fee,2) AS [Ücret (TL)], Details AS [Detay]
                    FROM (
                        SELECT v.Plate, v.EntryTime AS MovementTime, v.Id AS SortId,
                               'Araç Girişi' AS Movement, NULL AS Fee, 'Giriş kaydedildi' AS Details
                        FROM Visits v
                        WHERE substr(v.EntryTime,1,10) BETWEEN $from AND $to
                          AND ($plate='' OR REPLACE(REPLACE(UPPER(TRIM(v.Plate)), ' ', ''), '-', '')=$plate)
                        UNION ALL
                        SELECT v.Plate, v.ExitTime AS MovementTime, v.Id AS SortId,
                               'Araç Çıkışı' AS Movement, COALESCE(v.Fee,0) AS Fee,
                               CASE WHEN v.PaymentMethod LIKE 'Ödeme Yapmadan Çıkış:%' THEN v.PaymentMethod
                                    WHEN v.PaymentMethod LIKE 'Muaf:%' THEN v.PaymentMethod
                                    WHEN v.Paid=1 THEN 'Kart tahsil edildi'
                                    WHEN COALESCE(v.Fee,0)=0 THEN 'Ücretsiz çıkış'
                                    ELSE 'Ücret tahsil edilmedi' END AS Details
                        FROM Visits v
                        WHERE v.ExitTime IS NOT NULL AND substr(v.ExitTime,1,10) BETWEEN $from AND $to
                          AND ($plate='' OR REPLACE(REPLACE(UPPER(TRIM(v.Plate)), ' ', ''), '-', '')=$plate)
                    )
                    ORDER BY MovementTime DESC, SortId DESC, Movement DESC;";
            command.Parameters.AddWithValue("$from", start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue("$to", end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue("$plate", plateFilterValue);
            using var reader = command.ExecuteReader();
            table.Load(reader);
            FormatReportCurrencyColumns(table, "Ücret (TL)");
            FormatReportDateColumns(table, "Hareket Tarihi", "Giriş Tarihi", "Çıkış Tarihi", "Tahsilat Tarihi");
            BindTextTable(grid, table);
        }
        show.Click += (_, _) => LoadReport();
        export.Click += (_, _) => ExportGridToCsv(grid, "AracRaporu.csv");
        if (LicenseManager.UsageMode != LicenseUsageMode.Designtime)
            LoadReport();
        return layout;
    }

    private static void FormatReportDateColumns(DataTable table, params string[] columnNames)
    {
        foreach (string columnName in columnNames)
        {
            if (!table.Columns.Contains(columnName))
                continue;

            foreach (DataRow row in table.Rows)
            {
                if (row[columnName] == DBNull.Value)
                    continue;

                string rawValue = Convert.ToString(row[columnName], CultureInfo.InvariantCulture) ?? string.Empty;
                if (DateTime.TryParse(rawValue, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime dateTime))
                    row[columnName] = dateTime.ToString("dd.MM.yyyy HH:mm", CultureInfo.GetCultureInfo("tr-TR"));
            }
        }
    }

    private static void FormatReportCurrencyColumns(DataTable table, params string[] columnNames)
    {
        CultureInfo turkishCulture = CultureInfo.GetCultureInfo("tr-TR");
        foreach (string columnName in columnNames)
        {
            if (!table.Columns.Contains(columnName))
                continue;

            DataColumn sourceColumn = table.Columns[columnName]!;
            var displayColumn = table.Columns.Add(columnName + "__Formatted", typeof(string));
            displayColumn.SetOrdinal(sourceColumn.Ordinal);
            foreach (DataRow row in table.Rows)
            {
                object value = row[sourceColumn];
                row[displayColumn] = value == DBNull.Value
                    ? string.Empty
                    : TryConvertReportAmount(value, out decimal amount)
                        ? amount.ToString("N2", turkishCulture)
                        : "Okunamadı";
            }

            table.Columns.Remove(sourceColumn);
            displayColumn.ColumnName = columnName;
        }
    }

    private static bool TryConvertReportAmount(object value, out decimal amount)
    {
        CultureInfo invariantCulture = CultureInfo.InvariantCulture;
        CultureInfo turkishCulture = CultureInfo.GetCultureInfo("tr-TR");
        const NumberStyles styles = NumberStyles.Number | NumberStyles.AllowExponent;

        if (value is byte[] bytes)
        {
            string text = System.Text.Encoding.UTF8.GetString(bytes).Trim('\0', ' ', '\t', '\r', '\n');
            if (decimal.TryParse(text, styles, invariantCulture, out amount) ||
                decimal.TryParse(text, styles, turkishCulture, out amount))
                return true;

            if (bytes.Length == 16)
            {
                try
                {
                    amount = new decimal(new[]
                    {
                        BitConverter.ToInt32(bytes, 0),
                        BitConverter.ToInt32(bytes, 4),
                        BitConverter.ToInt32(bytes, 8),
                        BitConverter.ToInt32(bytes, 12)
                    });
                    return true;
                }
                catch (ArgumentException)
                {
                }
            }

            if (bytes.Length == sizeof(double))
            {
                try
                {
                    double number = BitConverter.ToDouble(bytes, 0);
                    if (double.IsFinite(number))
                    {
                        amount = Convert.ToDecimal(number, invariantCulture);
                        return true;
                    }
                }
                catch (OverflowException)
                {
                }
            }

            amount = 0m;
            return false;
        }

        try
        {
            amount = Convert.ToDecimal(value, invariantCulture);
            return true;
        }
        catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException)
        {
            string text = Convert.ToString(value, invariantCulture) ?? string.Empty;
            return decimal.TryParse(text, styles, invariantCulture, out amount) ||
                   decimal.TryParse(text, styles, turkishCulture, out amount);
        }
    }

    private Control BuildPlateHistory()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Color.White, Padding = new Padding(12) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var toolbar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1 };
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 105));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
        toolbar.Controls.Add(new Label { Text = "Plaka ara", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 10F, FontStyle.Bold) }, 0, 0);
        var search = CreateTextBox("Örnek: 03 ABC 123");
        toolbar.Controls.Add(search, 1, 0);
        var find = CreateSmallButton("Plakayı Getir");
        toolbar.Controls.Add(find, 2, 0);
        layout.Controls.Add(toolbar, 0, 0);

        var content = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Color.White, Padding = new Padding(0, 8, 0, 0) };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(content, 0, 1);

        var historyPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0, 0, 8, 0) };
        historyPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        historyPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        historyPanel.Controls.Add(SectionHeading("Ziyaret Geçmişi"), 0, 0);
        var historyGrid = CreateReportGrid();
        historyPanel.Controls.Add(historyGrid, 0, 1);
        content.Controls.Add(historyPanel, 0, 0);

        var notesPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = new Padding(8, 0, 0, 0) };
        notesPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        notesPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 102));
        notesPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        notesPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        notesPanel.Controls.Add(SectionHeading("Vukuat Notları"), 0, 0);

        var noteEntry = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(0, 0, 0, 8) };
        noteEntry.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        noteEntry.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145));
        noteEntry.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var noteText = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            MaxLength = 500,
            ScrollBars = ScrollBars.Vertical,
            Font = new Font("Segoe UI", 9.5F),
            PlaceholderText = "Örn. Ücret ödemeden ayrıldı"
        };
        noteEntry.Controls.Add(noteText, 0, 0);
        var noteActions = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = new Padding(8, 0, 0, 0) };
        noteActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        noteActions.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        noteActions.RowStyles.Add(new RowStyle(SizeType.Absolute, 6));
        noteActions.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var addNote = CreateActionButton("＋ Not Ekle", _blue, Color.White);
        addNote.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        addNote.Margin = Padding.Empty;
        noteActions.Controls.Add(addNote, 0, 0);
        var deleteNoteButton = CreateSmallButton("Notu Sil");
        deleteNoteButton.ForeColor = _red;
        noteActions.Controls.Add(deleteNoteButton, 0, 2);
        noteEntry.Controls.Add(noteActions, 1, 0);
        notesPanel.Controls.Add(noteEntry, 0, 1);

        notesPanel.Controls.Add(new Label
        {
            Text = "Aynı plakaya birden fazla not ekleyebilirsiniz.",
            Dock = DockStyle.Fill,
            ForeColor = Color.FromArgb(105, 113, 128),
            Font = new Font("Segoe UI", 8.5F),
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, 2);
        var notesGrid = CreateReportGrid();
        notesGrid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        notesGrid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        notesGrid.RowsDefaultCellStyle.WrapMode = DataGridViewTriState.True;
        notesPanel.Controls.Add(notesGrid, 0, 3);
        content.Controls.Add(notesPanel, 1, 0);

        void LoadPlateData()
        {
            string plate = NormalizePlate(search.Text);
            if (string.IsNullOrWhiteSpace(plate))
            {
                historyGrid.DataSource = null;
                notesGrid.DataSource = null;
                return;
            }

            try
            {
                using var connection = OpenDatabase();
                var history = new DataTable();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = @"
SELECT Plate AS [Plaka], EntryTime AS [Giriş Tarihi], ExitTime AS [Çıkış Tarihi],
       CASE WHEN ExitTime IS NULL THEN 'İçeride' ELSE 'Çıkış Yapıldı' END AS [Ziyaret Durumu],
       ROUND(COALESCE(Fee,0),2) AS [Ücret (TL)],
       CASE WHEN PaymentMethod LIKE 'Ödeme Yapmadan Çıkış:%' THEN PaymentMethod WHEN PaymentMethod LIKE 'Muaf:%' THEN PaymentMethod WHEN Paid=1 THEN 'Kart' WHEN ExitTime IS NOT NULL THEN 'Ücretsiz' ELSE '-' END AS [Ödeme]
FROM Visits
WHERE REPLACE(REPLACE(UPPER(TRIM(Plate)), ' ', ''), '-', '') =
      REPLACE(REPLACE(UPPER($plate), ' ', ''), '-', '')
ORDER BY EntryTime DESC;";
                    command.Parameters.AddWithValue("$plate", plate);
                    using var reader = command.ExecuteReader();
                    history.Load(reader);
                }
                FormatReportDateColumns(history, "Giriş Tarihi", "Çıkış Tarihi");
                BindTextTable(historyGrid, history);

                var notes = new DataTable();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = @"
SELECT Id, CreatedAt AS [Not Tarihi], Note AS [Vukuat Notu]
FROM PlateNotes
WHERE REPLACE(REPLACE(UPPER(TRIM(Plate)), ' ', ''), '-', '') =
      REPLACE(REPLACE(UPPER($plate), ' ', ''), '-', '')
ORDER BY CreatedAt DESC, Id DESC;";
                    command.Parameters.AddWithValue("$plate", plate);
                    using var reader = command.ExecuteReader();
                    notes.Load(reader);
                }
                FormatReportDateColumns(notes, "Not Tarihi");
                BindTextTable(notesGrid, notes);
                if (notesGrid.Columns.Contains("Id"))
                    notesGrid.Columns["Id"].Visible = false;
                if (notesGrid.Columns.Contains("Not Tarihi"))
                    notesGrid.Columns["Not Tarihi"].FillWeight = 28;
                if (notesGrid.Columns.Contains("Vukuat Notu"))
                    notesGrid.Columns["Vukuat Notu"].FillWeight = 72;
                notesGrid.ClearSelection();
            }
            catch (Exception ex)
            {
                AppErrorLog.Write(ex);
                historyGrid.DataSource = null;
                notesGrid.DataSource = null;
                MessageBox.Show("Plaka bilgileri sorgulanamadı:\n" + ex.Message,
                    "Plaka Geçmişi Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        void AddPlateNote()
        {
            string plate = NormalizePlate(search.Text);
            string note = noteText.Text.Trim();
            if (string.IsNullOrWhiteSpace(plate))
            {
                MessageBox.Show("Not eklemek için önce plaka girin.", "Vukuat Notu", MessageBoxButtons.OK, MessageBoxIcon.Information);
                search.Focus();
                return;
            }
            if (string.IsNullOrWhiteSpace(note))
            {
                MessageBox.Show("Eklenecek notu yazın.", "Vukuat Notu", MessageBoxButtons.OK, MessageBoxIcon.Information);
                noteText.Focus();
                return;
            }

            try
            {
                SavePlateNote(plate, note);

                search.Text = plate;
                noteText.Clear();
                LoadPlateData();
                RefreshDashboard();
                noteText.Focus();
            }
            catch (Exception ex)
            {
                AppErrorLog.Write(ex);
                MessageBox.Show("Vukuat notu kaydedilemedi:\n" + ex.Message,
                    "Not Kaydetme Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        void DeleteSelectedPlateNote()
        {
            if (notesGrid.SelectedRows.Count != 1 || !notesGrid.Columns.Contains("Id"))
            {
                MessageBox.Show(this, "Silmek için önce vukuat listesinden bir not seçin.",
                    "Vukuat Notu", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string plate = NormalizePlate(search.Text);
            DataGridViewRow selectedRow = notesGrid.SelectedRows[0];
            long noteId = Convert.ToInt64(selectedRow.Cells["Id"].Value, CultureInfo.InvariantCulture);
            string note = Convert.ToString(selectedRow.Cells["Vukuat Notu"].Value, CultureInfo.CurrentCulture) ?? string.Empty;
            if (MessageBox.Show(this, $"{plate} plakası için seçili vukuat notu silinsin mi?\n\n{note}",
                    "Vukuat Notunu Sil", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            try
            {
                using var connection = OpenDatabase();
                using var transaction = connection.BeginTransaction();
                using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = @"
DELETE FROM PlateNotes
WHERE Id=$id
  AND REPLACE(REPLACE(UPPER(TRIM(Plate)), ' ', ''), '-', '') =
      REPLACE(REPLACE(UPPER($plate), ' ', ''), '-', '');";
                command.Parameters.AddWithValue("$id", noteId);
                command.Parameters.AddWithValue("$plate", plate);
                if (command.ExecuteNonQuery() != 1)
                    throw new InvalidOperationException("Seçilen vukuat notu bulunamadı. Plakayı yeniden aratıp tekrar deneyin.");

                WriteAudit(connection, transaction, "Plaka Vukuat Notu Silindi", $"{plate} | {note}");
                transaction.Commit();
                LoadPlateData();
                RefreshDashboard();
            }
            catch (Exception ex)
            {
                AppErrorLog.Write(ex);
                MessageBox.Show(this, "Vukuat notu silinemedi:\n" + ex.Message,
                    "Not Silme Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        find.Click += (_, _) => LoadPlateData();
        addNote.Click += (_, _) => AddPlateNote();
        deleteNoteButton.Click += (_, _) => DeleteSelectedPlateNote();
        search.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { LoadPlateData(); e.SuppressKeyPress = true; } };
        noteText.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && e.Control)
            {
                AddPlateNote();
                e.SuppressKeyPress = true;
            }
        };
        return layout;
    }

    private static DataGridViewTextBoxColumn CreateBoundTextColumn(
        string name, string dataPropertyName, string headerText, float fillWeight)
    {
        return new DataGridViewTextBoxColumn
        {
            Name = name,
            DataPropertyName = dataPropertyName,
            HeaderText = headerText,
            FillWeight = fillWeight,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            MinimumWidth = 55
        };
    }

    private static void BindTextTable(DataGridView grid, DataTable table)
    {
        grid.SuspendLayout();
        try
        {
            grid.DataSource = null;
            grid.AutoGenerateColumns = false;
            grid.Columns.Clear();
            foreach (DataColumn field in table.Columns)
            {
                grid.Columns.Add(new DataGridViewTextBoxColumn
                {
                    Name = field.ColumnName,
                    DataPropertyName = field.ColumnName,
                    HeaderText = field.ColumnName,
                    SortMode = DataGridViewColumnSortMode.NotSortable,
                    MinimumWidth = 55
                });
            }
            grid.DataSource = table;
        }
        finally
        {
            grid.ResumeLayout();
        }
    }

    private DataGridView CreateReportGrid()
    {
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None,
            RowHeadersVisible = false,
            AutoGenerateColumns = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BackgroundColor = Color.White,
            BorderStyle = BorderStyle.None,
            GridColor = _line,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            EnableHeadersVisualStyles = false
        };
        grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(235, 240, 249);
        grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        grid.ColumnHeadersHeight = 36;
        grid.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
        grid.RowsDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        grid.RowTemplate.Height = 32;
        grid.RowTemplate.MinimumHeight = 32;
        grid.DataError += DataGridView_DataError;
        return grid;
    }

    private Control BuildSettingsPage()
    {
        var tabs = new TabControl { Dock = DockStyle.Fill, Font = new Font("Segoe UI", 9.5F), Padding = new Point(12, 5) };
        var tariffTab = new TabPage("Tarife Yönetimi") { BackColor = Color.White, Padding = new Padding(12) };
        var exemptTab = new TabPage("Muaf Araçlar") { BackColor = Color.White, Padding = new Padding(12) };
        var notificationTab = new TabPage("Bildirimler") { BackColor = Color.White, Padding = new Padding(12) };
        var backupTab = new TabPage("Yedekleme") { BackColor = Color.White, Padding = new Padding(12) };
        tariffTab.Controls.Add(BuildTariffSettings());
        exemptTab.Controls.Add(BuildExemptVehicleSettings());
        notificationTab.Controls.Add(BuildNotificationSettings());
        backupTab.Controls.Add(BuildBackupSettings());
        tabs.TabPages.Add(tariffTab);
        tabs.TabPages.Add(exemptTab);
        tabs.TabPages.Add(notificationTab);
        tabs.TabPages.Add(backupTab);
        return tabs;
    }

    private Control BuildTariffSettings()
    {
        var outer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Color.White };
        outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
        outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        outer.Controls.Add(SectionHeading("Tarife ve Ücret Ayarları"), 0, 0);

        var settings = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 6, RowCount = 2, Padding = new Padding(0, 6, 0, 6) };
        settings.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34));
        settings.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33));
        settings.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 95));
        settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33));
        settings.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        settings.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        settings.Controls.Add(new Label { Text = "Ücretsiz Süre (dk)", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
        var free = new NumericUpDown { Dock = DockStyle.Fill, Minimum = 0, Maximum = 1440, Value = 90, TextAlign = HorizontalAlignment.Right };
        settings.Controls.Add(free, 1, 0);
        var flatFeeLabel = new Label { Text = "Sabit Ücret (TL)", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
        settings.Controls.Add(flatFeeLabel, 2, 0);
        var flatFee = new NumericUpDown { Dock = DockStyle.Fill, Minimum = 0, Maximum = 100000, DecimalPlaces = 2, Increment = 5, Value = 45, TextAlign = HorizontalAlignment.Right };
        settings.Controls.Add(flatFee, 3, 0);
        settings.Controls.Add(new Label { Text = "Tarife Türü", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 4, 0);
        var mode = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        mode.Items.AddRange(new object[] { "Sabit Ücret", "Kademeli" });
        mode.SelectedIndex = 0;
        settings.Controls.Add(mode, 5, 0);
        var hint = new Label
        {
            Text = "Sabit tarifede ücretsiz süre sonrasında tek ücret alınır. Kademeli tarifede aşağıdaki süre aralıkları kullanılır.",
            Dock = DockStyle.Fill,
            ForeColor = Color.FromArgb(97, 107, 123),
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft
        };
        settings.Controls.Add(hint, 0, 1);
        settings.SetColumnSpan(hint, 6);
        outer.Controls.Add(settings, 0, 1);

        var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        bottom.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        var tiersGrid = CreateReportGrid();
        tiersGrid.ReadOnly = false;
        tiersGrid.AllowUserToAddRows = true;
        tiersGrid.AllowUserToDeleteRows = true;
        tiersGrid.EditingControlShowing += TariffTiersGrid_EditingControlShowing;
        tiersGrid.CellValidating += TariffTiersGrid_CellValidating;
        tiersGrid.CellParsing += TariffTiersGrid_CellParsing;
        // Kademeli tarife tablosunun sütunlarını da açıkça tanımla.
        tiersGrid.DataSource = null;
        tiersGrid.AutoGenerateColumns = false;
        tiersGrid.Columns.Clear();
        tiersGrid.Columns.Add(CreateBoundTextColumn("FromMinute", "FromMinute", "Başlangıç (dk)", 34));
        tiersGrid.Columns.Add(CreateBoundTextColumn("ToMinute", "ToMinute", "Bitiş (dk) — boş = sınırsız", 38));
        tiersGrid.Columns.Add(CreateBoundTextColumn("Fee", "Fee", "Ücret (TL)", 28));
        var tiers = new DataTable();
        tiers.Columns.Add("FromMinute", typeof(int));
        tiers.Columns.Add("ToMinute", typeof(int));
        tiers.Columns.Add("Fee", typeof(decimal));
        LoadTiersIntoTable(tiers);
        tiersGrid.DataSource = tiers;
        var gridPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        gridPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        gridPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        gridPanel.Controls.Add(new Label { Text = "Kademeli tarife aralıkları (dakika cinsinden toplam park süresi)", Dock = DockStyle.Fill, Font = new Font("Segoe UI", 9F, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
        gridPanel.Controls.Add(tiersGrid, 0, 1);
        bottom.Controls.Add(gridPanel, 0, 0);
        var actions = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1 };
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
        var reset = CreateSmallButton("Ayarları Sıfırla");
        reset.Click += (_, _) => ResetTariffSettings(free, flatFee, mode, tiersGrid);
        actions.Controls.Add(reset, 1, 0);
        var save = CreateActionButton("Ayarları Kaydet", _blue, Color.White);
        save.Height = 38;
        save.Click += (_, _) => SaveTariffSettings(free, flatFee, mode, tiersGrid);
        actions.Controls.Add(save, 2, 0);
        bottom.Controls.Add(actions, 0, 1);
        outer.Controls.Add(bottom, 0, 2);

        using (var connection = OpenDatabase())
        {
            free.Value = Math.Max(free.Minimum, Math.Min(free.Maximum, ReadSettingInt(connection, "FreeMinutes", 90)));
            flatFee.Value = Math.Max(flatFee.Minimum, Math.Min(flatFee.Maximum, ReadSettingDecimal(connection, "FlatFee", 45m)));
            mode.SelectedIndex = string.Equals(GetSetting(connection, "TariffMode"), "Tiered", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        }
        mode.SelectedIndexChanged += (_, _) => UpdateTariffModeControls();
        UpdateTariffModeControls();
        return outer;

        void UpdateTariffModeControls()
        {
            bool tiered = mode.SelectedIndex == 1;
            flatFeeLabel.Enabled = !tiered;
            flatFee.Enabled = !tiered;
            tiersGrid.Enabled = tiered;
            hint.Text = tiered
                ? "Kademeli tarife seçildi. Aralık ve ücret alanlarına yalnızca sayısal değer girin."
                : "Sabit tarife seçildi. Ücretsiz süre sonrasında sabit ücret alınır.";
        }
    }

    private Control BuildExemptVehicleSettings()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, BackColor = Color.White };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(SectionHeading("Ödemeden Muaf Araçlar"), 0, 0);

        var fields = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Padding = new Padding(0, 2, 0, 4) };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        fields.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        fields.Controls.Add(new Label { Text = "Plaka", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
        fields.Controls.Add(new Label { Text = "Muafiyet Sebebi", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 1, 0);

        var plate = CreateTextBox("Örnek: 03 ABC 123");
        var reason = CreateTextBox("Ödemeden muaf olma sebebi");
        reason.MaxLength = 300;
        fields.Controls.Add(plate, 0, 1);
        fields.Controls.Add(reason, 1, 1);
        layout.Controls.Add(fields, 0, 1);

        var grid = CreateReportGrid();
        var actions = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(0, 2, 0, 4) };
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        var save = CreateActionButton("Muafiyeti Kaydet / Güncelle", _green, Color.White);
        save.Click += (_, _) => SaveExemptVehicle(plate, reason, grid);
        var delete = CreateActionButton("Seçili Muafiyeti Sil", _red, Color.White);
        delete.Click += (_, _) => DeleteExemptVehicle(grid, plate, reason);
        actions.Controls.Add(save, 0, 0);
        actions.Controls.Add(delete, 1, 0);
        layout.Controls.Add(actions, 0, 2);

        grid.ReadOnly = true;
        grid.SelectionChanged += (_, _) =>
        {
            if (grid.CurrentRow == null || grid.CurrentRow.IsNewRow)
                return;
            plate.Text = grid.CurrentRow.Cells["Plaka"].Value?.ToString() ?? string.Empty;
            reason.Text = grid.CurrentRow.Cells["Muafiyet Sebebi"].Value?.ToString() ?? string.Empty;
        };
        LoadExemptVehicles(grid);
        layout.Controls.Add(grid, 0, 3);
        return layout;
    }

    private Control BuildNotificationSettings()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, RowCount = 4, Height = 235, Padding = new Padding(4) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));

        var heading = SectionHeading("Kapanış Uyarısı");
        layout.Controls.Add(heading, 0, 0);
        layout.SetColumnSpan(heading, 2);

        layout.Controls.Add(new Label
        {
            Text = "Uyarı saati",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, 1);

        var reminderTime = new DateTimePicker
        {
            Format = DateTimePickerFormat.Custom,
            CustomFormat = "HH:mm",
            ShowUpDown = true,
            Value = DateTime.Today.Add(DefaultParkingClosingReminderTime),
            Width = 110,
            Anchor = AnchorStyles.Left
        };
        layout.Controls.Add(reminderTime, 1, 1);

        var hint = new Label
        {
            Text = "Seçilen saatten sonra içeride araç varsa kapanış uyarısı günde bir kez gösterilir. Varsayılan saat 23:00'tür.",
            Dock = DockStyle.Fill,
            BackColor = _paleBlue,
            ForeColor = _navy,
            Padding = new Padding(10),
            TextAlign = ContentAlignment.MiddleLeft
        };
        layout.Controls.Add(hint, 0, 2);
        layout.SetColumnSpan(hint, 2);

        var save = CreateActionButton("Uyarı Saatini Kaydet", _blue, Color.White);
        save.Width = 220;
        save.Height = 38;
        save.Anchor = AnchorStyles.Left;
        save.Click += (_, _) => SaveParkingClosingReminderSettings(reminderTime);
        layout.Controls.Add(save, 0, 3);
        layout.SetColumnSpan(save, 2);

        using (var connection = OpenDatabase())
            reminderTime.Value = DateTime.Today.Add(ReadParkingClosingReminderTime(connection));

        return layout;
    }

    private Control BuildBackupSettings()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 1, RowCount = 5, Height = 255, Padding = new Padding(4) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(SectionHeading("Veritabanı Yedekleme ve Geri Yükleme"), 0, 0);
        layout.Controls.Add(new Label
        {
            Text = "Veritabanı, Windows kullanıcı profilinizde saklanır. Düzenli olarak farklı bir diske veya güvenli ağ konumuna yedek alın.",
            Dock = DockStyle.Fill,
            BackColor = _paleBlue,
            ForeColor = _navy,
            Padding = new Padding(10),
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, 1);
        var backup = CreateActionButton("Veritabanını Yedekle", _green, Color.White);
        backup.Width = 220; backup.Height = 38; backup.Anchor = AnchorStyles.Left;
        backup.Click += (_, _) => BackupDatabase();
        layout.Controls.Add(backup, 0, 2);
        var restore = CreateActionButton("Yedekten Geri Yükle", _blue, Color.White);
        restore.Width = 220; restore.Height = 38; restore.Anchor = AnchorStyles.Left;
        restore.Click += (_, _) => RestoreDatabase();
        layout.Controls.Add(restore, 0, 3);
        layout.Controls.Add(new Label { Text = "Veritabanı yolu: " + _databasePath, Dock = DockStyle.Fill, ForeColor = Color.FromArgb(100, 109, 125), AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft }, 0, 4);
        return layout;
    }

    private sealed class AnalyticsBarChart : Control
    {
        private readonly string _title;
        private readonly Color _barColor;
        private readonly bool _currency;
        private string[] _labels = Array.Empty<string>();
        private decimal[] _values = Array.Empty<decimal>();

        public AnalyticsBarChart(string title, Color barColor, bool currency)
        {
            _title = title;
            _barColor = barColor;
            _currency = currency;
            BackColor = Color.White;
            ForeColor = Color.FromArgb(31, 41, 55);
            Font = new Font("Segoe UI", 8.5F);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void SetData(string[] labels, decimal[] values)
        {
            _labels = labels;
            _values = values;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics graphics = e.Graphics;
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            graphics.Clear(Color.White);

            using var borderPen = new Pen(Color.FromArgb(220, 226, 238));
            graphics.DrawRectangle(borderPen, 0, 0, Math.Max(0, Width - 1), Math.Max(0, Height - 1));

            using var titleFont = new Font("Segoe UI", 10F, FontStyle.Bold);
            using var titleBrush = new SolidBrush(Color.FromArgb(31, 41, 55));
            graphics.DrawString(_title, titleFont, titleBrush, 16, 13);

            float left = 66;
            float right = 17;
            float top = 52;
            float bottom = 43;
            float plotWidth = Width - left - right;
            float plotHeight = Height - top - bottom;
            if (plotWidth <= 10 || plotHeight <= 10 || _values.Length == 0)
                return;

            decimal maximum = _values.Length == 0 ? 0 : _values.Max();
            decimal axisMaximum = maximum <= 0 ? 4 : CeilingToNiceAxis(maximum);
            float slotWidth = plotWidth / _values.Length;

            using var gridPen = new Pen(Color.FromArgb(232, 236, 243));
            using var axisFont = new Font("Segoe UI", 7.5F);
            using var axisBrush = new SolidBrush(Color.FromArgb(112, 120, 134));
            for (int tick = 0; tick <= 4; tick++)
            {
                float y = top + plotHeight - (plotHeight * tick / 4F);
                decimal tickValue = axisMaximum * tick / 4m;
                graphics.DrawLine(gridPen, left, y, left + plotWidth, y);
                string tickText = FormatAxisTick(tickValue);
                var tickSize = graphics.MeasureString(tickText, axisFont);
                graphics.DrawString(tickText, axisFont, axisBrush, left - tickSize.Width - 8, y - tickSize.Height / 2);
            }

            using var barBrush = new SolidBrush(_barColor);
            using var labelFont = new Font("Segoe UI", 7.5F);
            using var labelBrush = new SolidBrush(Color.FromArgb(105, 113, 128));
            using var valueFont = new Font("Segoe UI", 7F, FontStyle.Bold);
            using var valueBrush = new SolidBrush(Color.FromArgb(76, 85, 99));
            int labelStep = _labels.Length > 25 ? 4 : _labels.Length > 18 ? 3 : _labels.Length > 12 ? 2 : 1;

            for (int i = 0; i < _values.Length; i++)
            {
                decimal value = Math.Max(0, _values[i]);
                float barHeight = (float)(value / axisMaximum) * plotHeight;
                float barWidth = Math.Max(2, Math.Min(28, slotWidth * 0.62F));
                float x = left + i * slotWidth + (slotWidth - barWidth) / 2F;
                float y = top + plotHeight - barHeight;
                if (barHeight > 0)
                    graphics.FillRectangle(barBrush, x, y, barWidth, barHeight);

                if (_values.Length <= 12 && value > 0)
                {
                    string valueText = _currency ? value.ToString("N0", Tr) + " ₺" : value.ToString("N0", Tr);
                    var valueSize = graphics.MeasureString(valueText, valueFont);
                    graphics.DrawString(valueText, valueFont, valueBrush,
                        left + i * slotWidth + (slotWidth - valueSize.Width) / 2F,
                        Math.Max(top, y - valueSize.Height - 3));
                }

                if (i % labelStep == 0 || i == _labels.Length - 1)
                {
                    string label = _labels[i];
                    var labelSize = graphics.MeasureString(label, labelFont);
                    graphics.DrawString(label, labelFont, labelBrush,
                        left + i * slotWidth + (slotWidth - labelSize.Width) / 2F,
                        top + plotHeight + 8);
                }
            }
        }

        private static decimal CeilingToNiceAxis(decimal value)
        {
            if (value <= 0)
                return 4;

            decimal roughStep = value / 4m;
            decimal magnitude = (decimal)Math.Pow(10, Math.Floor(Math.Log10((double)roughStep)));
            decimal normalized = roughStep / magnitude;
            decimal niceStep = normalized <= 1 ? 1 : normalized <= 2 ? 2 : normalized <= 5 ? 5 : 10;
            decimal step = niceStep * magnitude;
            return Math.Ceiling(value / step) * step;
        }

        private string FormatAxisTick(decimal value)
        {
            if (!_currency)
                return value.ToString("N0", Tr);
            if (value >= 1_000_000m)
                return (value / 1_000_000m).ToString("0.#", Tr) + " mn ₺";
            if (value >= 1_000m)
                return (value / 1_000m).ToString("0.#", Tr) + " bin ₺";
            return value.ToString("N0", Tr) + " ₺";
        }
    }
}
