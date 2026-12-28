// Signature: CROM-Reviewed-2026-03-14
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text;
using Crom.Common;
using Crom.Configuration;
using Crom.Services;

namespace Crom.UI;

public sealed class ConfigEditorForm : Form
{
    private static readonly Color BgColor = Color.FromArgb(20, 20, 21);
    private static readonly Color CardColor = Color.FromArgb(35, 35, 37);
    private static readonly Color CardBorderColor = Color.FromArgb(50, 50, 53);
    private static readonly Color InputBgColor = Color.FromArgb(25, 25, 26);
    private static readonly Color AccentColor = Color.FromArgb(152, 58, 35);
    private static readonly Color AccentHoverColor = Color.FromArgb(176, 72, 47);
    private static readonly Color AccentPressColor = Color.FromArgb(130, 48, 28);
    private static readonly Color TextPrimary = Color.FromArgb(242, 242, 242);
    private static readonly Color TextSecondary = Color.FromArgb(160, 160, 164);
    private static readonly Color GridHeaderColor = Color.FromArgb(30, 30, 32);
    private static readonly Color GridLineColor = Color.FromArgb(42, 42, 45);
    private static readonly Color SelectionColor = Color.FromArgb(64, 38, 31);
    private static readonly Color InputBorderColor = Color.FromArgb(62, 62, 66);
    private static readonly Color NewRowHintColor = Color.FromArgb(122, 122, 122);
    private static readonly Color BtnSecondaryColor = Color.FromArgb(48, 48, 48);
    private static readonly Color BtnSecondaryHoverColor = Color.FromArgb(62, 62, 62);
    private static readonly Color BtnSecondaryPressColor = Color.FromArgb(40, 40, 40);
    private static readonly Color BtnSecondaryBorderColor = Color.FromArgb(70, 70, 70);
    private static readonly Color DividerColor = Color.FromArgb(40, 40, 43);
    private static readonly Font DeleteFont = new(
        "Segoe UI",
        9f,
        FontStyle.Bold,
        GraphicsUnit.Point
    );
    private static readonly Color DeleteFgColor = Color.FromArgb(200, 85, 85);

    private const int CornerRadius = 8;
    private const int CellPadding = 8;
    private const int SwatchSize = 14;
    private const int EmSetCueBanner = 0x1501;
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaUseImmersiveDarkModeBefore20H1 = 19;
    private const string NewRowHintText = "Double-click for a new row";

    private readonly string _configPath;
    private readonly TextBox _listenUrlTextBox = new();
    private readonly DataGridView _webhooksGrid = new();
    private readonly DataGridView _nameColorsGrid = new();
    private readonly DataGridView _senderWebhooksGrid = new();
    private readonly DataGridView _queueGrid = new();
    private readonly Label _queueSummaryLabel = new();
    private readonly WebhookMessageQueue? _messageQueue;
    private readonly System.Windows.Forms.Timer? _queueRefreshTimer;

    public ConfigEditorForm(string configPath, WebhookMessageQueue? messageQueue = null)
    {
        _configPath = configPath;
        _messageQueue = messageQueue;

        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);

        Text = "CROM Relay Settings";
        Size = new Size(1100, 940);
        MinimumSize = new Size(880, 700);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        MinimizeBox = true;
        ShowIcon = true;
        Icon = LoadWindowIcon();
        BackColor = BgColor;
        Font = new Font("Segoe UI", 10f, FontStyle.Regular, GraphicsUnit.Point);

        BuildLayout();
        LoadConfig();

        if (_messageQueue is not null)
        {
            _queueRefreshTimer = new System.Windows.Forms.Timer { Interval = 500 };
            _queueRefreshTimer.Tick += (_, _) => RefreshQueueView();
            _queueRefreshTimer.Start();
            RefreshQueueView();
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        TryEnableDarkTitleBar();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);

        // Grids select their first row once displayed, so clear it here rather than on load.
        _webhooksGrid.ClearSelection();
        _nameColorsGrid.ClearSelection();
        _senderWebhooksGrid.ClearSelection();
        _queueGrid.ClearSelection();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _queueRefreshTimer?.Stop();
        _queueRefreshTimer?.Dispose();
        base.OnFormClosed(e);
    }

    // ── Layout ───────────────────────────────────────────────────────────

    private void BuildLayout()
    {
        // ── Header ──────────────────────────────────────────────────────
        var header = new Panel { Dock = DockStyle.Top, BackColor = BgColor };

        var iconBox = new PictureBox
        {
            Image = Icon!.ToBitmap(),
            SizeMode = PictureBoxSizeMode.Zoom,
            Size = new Size(40, 40),
            Location = new Point(24, 22),
        };

        var titleLabel = new Label
        {
            Text = "Chat Relay Of Mortals",
            AutoSize = true,
            Font = new Font("Segoe UI", 18f, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = TextPrimary,
            Location = new Point(74, 14),
        };

        var subtitleLabel = new Label
        {
            Text = "Configure how Conan Exiles chat events are relayed to Discord.",
            AutoSize = true,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point),
            ForeColor = TextSecondary,
            Location = new Point(77, titleLabel.Top + titleLabel.PreferredHeight),
        };
        header.Height = subtitleLabel.Top + subtitleLabel.PreferredHeight + 18;

        var headerDivider = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 1,
            BackColor = DividerColor,
        };

        header.Controls.AddRange([iconBox, titleLabel, subtitleLabel, headerDivider]);

        // ── Footer ──────────────────────────────────────────────────────
        var footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 68,
            BackColor = BgColor,
        };

        var footerDivider = new Panel
        {
            Dock = DockStyle.Top,
            Height = 1,
            BackColor = DividerColor,
        };

        var saveButton = BuildButton("Save changes", true);
        saveButton.Click += OnSave;

        var cancelButton = BuildButton("Cancel", false);
        cancelButton.Click += (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };

        var buttonFlow = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
            BackColor = Color.Transparent,
            Padding = new Padding(0),
            Margin = new Padding(0),
        };

        buttonFlow.Controls.AddRange([saveButton, cancelButton]);
        footer.Controls.Add(buttonFlow);
        footer.Controls.Add(footerDivider);
        footerDivider.BringToFront();

        void PositionFooterButtons()
        {
            Size preferred = buttonFlow.GetPreferredSize(Size.Empty);
            buttonFlow.Location = new Point(
                footer.ClientSize.Width - preferred.Width - 24,
                footer.ClientSize.Height - preferred.Height - 12
            );
        }

        footer.Resize += (_, _) => PositionFooterButtons();
        PositionFooterButtons();

        // ── Body ────────────────────────────────────────────────────────
        var body = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = BgColor,
            Padding = new Padding(24, 16, 24, 12),
        };

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 3,
            BackColor = Color.Transparent,
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

        // Listener URL card – spans both columns
        Control listenInput = BuildTextInput();
        int listenInputHeight = listenInput.Height;
        var listenCard = BuildCard(
            "Listener URL",
            "The HTTP endpoint where game chat events are received.",
            listenInput
        );
        // Sized from the fonts so nothing clips at higher display scaling.
        listenCard.Height =
            listenCard.Padding.Vertical
            + listenInputHeight
            + listenCard.Controls.OfType<Label>().Sum(label => label.PreferredHeight);
        listenCard.Margin = new Padding(0, 0, 0, 12);
        grid.SetColumnSpan(listenCard, 2);

        // Webhooks card – left column, spans both rows
        StyleGrid(_webhooksGrid);
        _webhooksGrid.Columns.Add("Url", "Webhook URL");
        AddDeleteColumn(_webhooksGrid);
        var webhooksCard = BuildCard(
            "Discord Webhooks",
            "Target Discord webhook URLs that will receive relayed messages.",
            BuildEditableGridContent(_webhooksGrid)
        );
        webhooksCard.Margin = new Padding(0, 0, 0, 12);
        webhooksCard.Dock = DockStyle.Fill;

        // Name colors card – right column, top
        StyleGrid(_nameColorsGrid);
        _nameColorsGrid.Columns.Add("Sender", "Sender");
        _nameColorsGrid.Columns.Add("Color", "Color (#RRGGBB)");
        AddColorSwatches(_nameColorsGrid);
        AddDeleteColumn(_nameColorsGrid);
        var colorsCard = BuildCard(
            "Sender Color Overrides",
            "Assign specific embed colors per sender name.",
            BuildEditableGridContent(_nameColorsGrid)
        );
        colorsCard.Margin = new Padding(0, 0, 0, 12);

        // Sender webhooks card – right column, bottom
        StyleGrid(_senderWebhooksGrid);
        _senderWebhooksGrid.Columns.Add("Sender", "Sender");
        _senderWebhooksGrid.Columns.Add("Webhook", "Webhook URL");
        AddDeleteColumn(_senderWebhooksGrid);
        var senderCard = BuildCard(
            "Sender Webhook Routes",
            "Route specific senders to dedicated webhook URLs.",
            BuildEditableGridContent(_senderWebhooksGrid)
        );
        senderCard.Margin = new Padding(0);
        senderCard.Dock = DockStyle.Fill;

        // Queue status card – left column, bottom
        var queueContent = BuildQueueContent();
        var queueCard = BuildCard(
            "Message Queue",
            _messageQueue is not null
                ? "Messages waiting to be sent to Discord."
                : "Queue unavailable — relay is not running.",
            queueContent
        );
        queueCard.Margin = new Padding(0, 0, 0, 0);
        queueCard.Dock = DockStyle.Fill;

        // Left column: stack webhooks (60%) + queue (40%)
        var leftStack = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 12, 0),
        };
        leftStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        leftStack.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
        leftStack.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
        leftStack.Controls.Add(webhooksCard, 0, 0);
        leftStack.Controls.Add(queueCard, 0, 1);

        // Right column: stack colors (60%) + routes (40%) to match left
        var rightStack = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 0),
        };
        rightStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        rightStack.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
        rightStack.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
        rightStack.Controls.Add(colorsCard, 0, 0);
        rightStack.Controls.Add(senderCard, 0, 1);

        grid.Controls.Add(listenCard, 0, 0);
        grid.Controls.Add(leftStack, 0, 1);
        grid.SetRowSpan(leftStack, 2);
        grid.Controls.Add(rightStack, 1, 1);
        grid.SetRowSpan(rightStack, 2);

        body.Controls.Add(grid);

        // Add in dock order: body fills whatever header/footer leave.
        Controls.Add(body);
        Controls.Add(footer);
        Controls.Add(header);

        AcceptButton = saveButton;
        CancelButton = cancelButton;
    }

    private static Panel BuildCard(string title, string description, Control content)
    {
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = CardColor,
            Padding = new Padding(20, 16, 20, 16),
        };

        card.Paint += (_, e) => PaintRounded(e.Graphics, card, CardColor, CardBorderColor);
        card.Resize += (_, _) => card.Invalidate();

        var titleLabel = new Label
        {
            Text = title,
            Dock = DockStyle.Top,
            AutoSize = true,
            Font = new Font("Segoe UI", 10.5f, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = TextPrimary,
            Padding = new Padding(0, 0, 0, 2),
        };

        var descLabel = new Label
        {
            Text = description,
            Dock = DockStyle.Top,
            AutoSize = true,
            Font = new Font("Segoe UI", 8.75f, FontStyle.Regular, GraphicsUnit.Point),
            ForeColor = TextSecondary,
            Padding = new Padding(0, 0, 0, 10),
        };

        content.Dock = DockStyle.Fill;

        // Dock.Top children render top-down in reverse add order.
        card.Controls.Add(content);
        card.Controls.Add(descLabel);
        card.Controls.Add(titleLabel);

        return card;
    }

    private Control BuildTextInput()
    {
        _listenUrlTextBox.Dock = DockStyle.Top;
        _listenUrlTextBox.BackColor = InputBgColor;
        _listenUrlTextBox.ForeColor = TextPrimary;
        _listenUrlTextBox.BorderStyle = BorderStyle.None;
        _listenUrlTextBox.Font = new Font("Segoe UI", 10.5f, FontStyle.Regular, GraphicsUnit.Point);

        if (OperatingSystem.IsWindows())
        {
            _listenUrlTextBox.HandleCreated += (_, _) =>
                SendMessage(
                    _listenUrlTextBox.Handle,
                    EmSetCueBanner,
                    1,
                    "e.g. http://localhost:5000/"
                );
        }

        var frame = new Panel
        {
            Dock = DockStyle.Top,
            Height = _listenUrlTextBox.PreferredHeight + 18,
            BackColor = InputBgColor,
            Padding = new Padding(12, 9, 12, 0),
            Cursor = Cursors.IBeam,
        };
        frame.Controls.Add(_listenUrlTextBox);
        frame.Paint += (_, e) =>
            PaintRounded(
                e.Graphics,
                frame,
                InputBgColor,
                _listenUrlTextBox.Focused ? AccentHoverColor : InputBorderColor
            );
        frame.Resize += (_, _) => frame.Invalidate();
        frame.Click += (_, _) => _listenUrlTextBox.Focus();
        _listenUrlTextBox.GotFocus += (_, _) => frame.Invalidate();
        _listenUrlTextBox.LostFocus += (_, _) => frame.Invalidate();

        // BuildCard docks its content to fill, so keep the frame at its own height inside a host.
        var host = new Panel { Height = frame.Height };
        host.Controls.Add(frame);
        return host;
    }

    private static Button BuildButton(string text, bool primary)
    {
        Color bg = primary ? AccentColor : BtnSecondaryColor;
        Color hover = primary ? AccentHoverColor : BtnSecondaryHoverColor;
        Color press = primary ? AccentPressColor : BtnSecondaryPressColor;

        var btn = new RoundedButton
        {
            Text = text,
            Width = primary ? 140 : 100,
            Height = 38,
            FlatStyle = FlatStyle.Flat,
            BackColor = bg,
            ForeColor = primary ? Color.White : TextPrimary,
            Cursor = Cursors.Hand,
            Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold, GraphicsUnit.Point),
            Margin = new Padding(8, 0, 0, 0),
        };
        btn.FlatAppearance.BorderColor = primary ? bg : BtnSecondaryBorderColor;
        btn.FlatAppearance.MouseOverBackColor = hover;
        btn.FlatAppearance.MouseDownBackColor = press;

        return btn;
    }

    /// <summary>
    /// Fills a control as a rounded rectangle, blending its corners into the parent colour.
    /// </summary>
    private static void PaintRounded(Graphics graphics, Control control, Color fill, Color border)
    {
        graphics.Clear(control.Parent is { } parent ? OpaqueBackColor(parent) : BgColor);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;

        var bounds = new Rectangle(0, 0, control.Width - 1, control.Height - 1);
        var corner = new Size(CornerRadius * 2, CornerRadius * 2);
        using var brush = new SolidBrush(fill);
        using var pen = new Pen(border);
        graphics.FillRoundedRectangle(brush, bounds, corner);
        graphics.DrawRoundedRectangle(pen, bounds, corner);
    }

    private static Color OpaqueBackColor(Control control)
    {
        Control? current = control;
        while (current is not null && current.BackColor.A < 255)
        {
            current = current.Parent;
        }

        return current?.BackColor ?? BgColor;
    }

    private sealed class RoundedButton : Button
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            bool hovered = ClientRectangle.Contains(PointToClient(MousePosition));
            Color fill =
                hovered && Capture ? FlatAppearance.MouseDownBackColor
                : hovered ? FlatAppearance.MouseOverBackColor
                : BackColor;
            Color border = Focused && ShowFocusCues ? TextPrimary : FlatAppearance.BorderColor;

            PaintRounded(e.Graphics, this, fill, border);
            TextRenderer.DrawText(
                e.Graphics,
                Text,
                Font,
                ClientRectangle,
                ForeColor,
                TextFormatFlags.HorizontalCenter
                    | TextFormatFlags.VerticalCenter
                    | (ShowKeyboardCues ? 0 : TextFormatFlags.HidePrefix)
            );
        }
    }

    private static void StyleGrid(DataGridView grid)
    {
        grid.AllowUserToAddRows = true;
        grid.AllowUserToDeleteRows = true;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        grid.BackgroundColor = InputBgColor;
        grid.BorderStyle = BorderStyle.None;
        grid.RowHeadersVisible = false;
        grid.EnableHeadersVisualStyles = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.MultiSelect = false;
        grid.GridColor = GridLineColor;
        grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        grid.ColumnHeadersHeight = 34;
        grid.RowTemplate.Height = 34;

        grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = GridHeaderColor,
            ForeColor = TextSecondary,
            SelectionBackColor = GridHeaderColor,
            SelectionForeColor = TextSecondary,
            Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold, GraphicsUnit.Point),
            Padding = new Padding(CellPadding, 0, CellPadding, 0),
            Alignment = DataGridViewContentAlignment.MiddleLeft,
        };

        grid.DefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = InputBgColor,
            ForeColor = TextPrimary,
            SelectionBackColor = SelectionColor,
            SelectionForeColor = TextPrimary,
            Padding = new Padding(CellPadding, 0, CellPadding, 0),
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point),
        };
    }

    private static void AddDeleteColumn(DataGridView grid)
    {
        var col = new DataGridViewTextBoxColumn
        {
            Name = "Delete",
            HeaderText = "",
            Width = 40,
            MinimumWidth = 40,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable,
        };
        grid.Columns.Add(col);
        int hoveredRow = -1;

        grid.CellPainting += (_, e) =>
        {
            if (e.ColumnIndex < 0 || grid.Columns[e.ColumnIndex].Name != "Delete" || e.RowIndex < 0)
                return;

            e.Handled = true;
            e.PaintBackground(e.CellBounds, (e.State & DataGridViewElementStates.Selected) != 0);

            if (!grid.Rows[e.RowIndex].IsNewRow)
            {
                TextRenderer.DrawText(
                    e.Graphics!,
                    "\u2715",
                    DeleteFont,
                    e.CellBounds,
                    e.RowIndex == hoveredRow ? DeleteFgColor : NewRowHintColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
                );
            }
        };

        grid.CellClick += (_, e) =>
        {
            if (
                e.RowIndex >= 0
                && e.ColumnIndex >= 0
                && grid.Columns[e.ColumnIndex].Name == "Delete"
                && !grid.Rows[e.RowIndex].IsNewRow
            )
            {
                grid.Rows.RemoveAt(e.RowIndex);
            }
        };

        grid.CellMouseEnter += (_, e) =>
        {
            if (
                e.ColumnIndex >= 0
                && grid.Columns[e.ColumnIndex].Name == "Delete"
                && e.RowIndex >= 0
                && !grid.Rows[e.RowIndex].IsNewRow
            )
            {
                grid.Cursor = Cursors.Hand;
                hoveredRow = e.RowIndex;
                grid.InvalidateCell(e.ColumnIndex, e.RowIndex);
            }
        };

        grid.CellMouseLeave += (_, _) =>
        {
            grid.Cursor = Cursors.Default;
            hoveredRow = -1;
            grid.InvalidateColumn(col.Index);
        };
    }

    /// <summary>
    /// Previews each valid colour in the space reserved left of its text.
    /// </summary>
    private static void AddColorSwatches(DataGridView grid)
    {
        DataGridViewColumn column = grid.Columns["Color"]!;
        column.DefaultCellStyle.Padding = new Padding(
            CellPadding * 2 + SwatchSize,
            0,
            CellPadding,
            0
        );

        grid.CellPainting += (_, e) =>
        {
            if (
                e.RowIndex < 0
                || e.ColumnIndex != column.Index
                || !ColorHelper.TryParseColor(e.Value?.ToString() ?? string.Empty, out int rgb)
            )
            {
                return;
            }

            e.Handled = true;
            e.Paint(e.CellBounds, DataGridViewPaintParts.All);

            var swatch = new Rectangle(
                e.CellBounds.Left + CellPadding + 3,
                e.CellBounds.Top + (e.CellBounds.Height - SwatchSize) / 2,
                SwatchSize,
                SwatchSize
            );
            using var brush = new SolidBrush(Color.FromArgb(255, Color.FromArgb(rgb)));
            using var pen = new Pen(BtnSecondaryBorderColor);
            e.Graphics!.FillRectangle(brush, swatch);
            e.Graphics.DrawRectangle(pen, swatch);
        };
    }

    private static Control BuildEditableGridContent(DataGridView grid)
    {
        ConfigureNewRowIndicator(grid);
        return grid;
    }

    private static void ConfigureNewRowIndicator(DataGridView grid)
    {
        grid.CellPainting += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0)
            {
                return;
            }

            if (!grid.Rows[e.RowIndex].IsNewRow || e.ColumnIndex != 0)
            {
                return;
            }

            e.Handled = true;
            e.PaintBackground(e.CellBounds, (e.State & DataGridViewElementStates.Selected) != 0);
            e.Paint(e.CellBounds, DataGridViewPaintParts.Border);

            Graphics? graphics = e.Graphics;
            if (graphics is null)
            {
                return;
            }

            TextRenderer.DrawText(
                graphics,
                NewRowHintText,
                grid.DefaultCellStyle.Font,
                new Rectangle(
                    e.CellBounds.Left + CellPadding,
                    e.CellBounds.Top,
                    e.CellBounds.Width - CellPadding * 2,
                    e.CellBounds.Height
                ),
                NewRowHintColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis
            );
        };

        grid.CellToolTipTextNeeded += (_, e) =>
        {
            if (e.RowIndex >= 0 && grid.Rows[e.RowIndex].IsNewRow)
            {
                e.ToolTipText = "Double-click for a new entry.";
            }
        };

        grid.CellMouseEnter += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && grid.Rows[e.RowIndex].IsNewRow)
            {
                grid.Cursor = Cursors.Hand;
            }
        };

        grid.CellMouseLeave += (_, _) =>
        {
            grid.Cursor = Cursors.Default;
        };

        grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex < 0 || !grid.Rows[e.RowIndex].IsNewRow)
            {
                return;
            }

            DataGridViewColumn? firstEditableColumn = grid
                .Columns.Cast<DataGridViewColumn>()
                .FirstOrDefault(column => column.Name != "Delete" && !column.ReadOnly);

            if (firstEditableColumn is null)
            {
                return;
            }

            grid.CurrentCell = grid.Rows[e.RowIndex].Cells[firstEditableColumn.Index];
            grid.BeginEdit(true);
        };
    }

    // ── Config I/O ───────────────────────────────────────────────────────

    private Control BuildQueueContent()
    {
        var container = new Panel { Dock = DockStyle.Fill };

        _queueSummaryLabel.Text = _messageQueue is not null
            ? "Queue is empty — messages are sent immediately."
            : "Start the relay to see queued messages.";
        _queueSummaryLabel.Dock = DockStyle.Top;
        _queueSummaryLabel.AutoSize = true;
        _queueSummaryLabel.Font = new Font("Segoe UI", 8.75f, FontStyle.Italic, GraphicsUnit.Point);
        _queueSummaryLabel.ForeColor = TextSecondary;
        _queueSummaryLabel.Padding = new Padding(0, 0, 0, 4);

        StyleGrid(_queueGrid);
        _queueGrid.ReadOnly = true;
        _queueGrid.AllowUserToAddRows = false;
        _queueGrid.AllowUserToDeleteRows = false;
        _queueGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _queueGrid.RowTemplate.Height = 26;
        _queueGrid.ColumnHeadersHeight = 28;

        _queueGrid.Columns.Add(
            new DataGridViewTextBoxColumn
            {
                Name = "Sender",
                HeaderText = "Sender",
                FillWeight = 25,
            }
        );
        _queueGrid.Columns.Add(
            new DataGridViewTextBoxColumn
            {
                Name = "Message",
                HeaderText = "Message",
                FillWeight = 55,
            }
        );
        _queueGrid.Columns.Add(
            new DataGridViewTextBoxColumn
            {
                Name = "ETA",
                HeaderText = "ETA",
                FillWeight = 20,
            }
        );

        // Dock order matters: summary label must be added AFTER the grid
        // so it renders at the top, with the grid filling remaining space.
        _queueGrid.Dock = DockStyle.Fill;
        container.Controls.Add(_queueGrid);
        container.Controls.Add(_queueSummaryLabel);

        return container;
    }

    private void RefreshQueueView()
    {
        if (_messageQueue is null)
            return;

        var snapshot = _messageQueue.GetSnapshot();
        int count = snapshot.Count;

        _queueSummaryLabel.Text =
            count == 0
                ? "Queue is empty — messages are sent immediately."
                : $"{count} message{(count == 1 ? "" : "s")} queued";

        if (_queueGrid.RowCount != count)
        {
            _queueGrid.Rows.Clear();
            if (count > 0)
                _queueGrid.Rows.Add(count);
            _queueGrid.ClearSelection();
        }

        for (int i = 0; i < count; i++)
        {
            var (entry, estimatedWait) = snapshot[i];
            DataGridViewRow row = _queueGrid.Rows[i];

            row.Cells["Sender"].Value = entry.Message.Sender;
            row.Cells["Message"].Value = TruncateText(entry.Message.Message, 60);
            row.Cells["ETA"].Value =
                estimatedWait <= TimeSpan.Zero ? "now" : FormatWait(estimatedWait);
        }
    }

    private static string FormatWait(TimeSpan wait)
    {
        if (wait.TotalSeconds < 1)
            return "< 1s";
        if (wait.TotalSeconds < 60)
            return $"~{(int)Math.Ceiling(wait.TotalSeconds)}s";
        return $"~{(int)Math.Ceiling(wait.TotalMinutes)}m";
    }

    private static string TruncateText(string text, int maxLength)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;
        text = text.ReplaceLineEndings(" ");
        return text.Length <= maxLength ? text : text[..(maxLength - 1)] + "\u2026";
    }

    // ── Config I/O (continued) ───────────────────────────────────────────

    private void LoadConfig()
    {
        if (!File.Exists(_configPath))
        {
            return;
        }

        IniConfig config = IniConfig.Load(_configPath);
        _listenUrlTextBox.Text = FirstNonEmpty(
            config.Get("Webhooks", "ListenUrl"),
            config.Get("Webhooks", "ConanWebhookURL")
        );

        IEnumerable<string> allWebhooks = ParseList(config.Get("Webhooks", "DiscordWebhookURLs"))
            .Concat(ParseList(config.Get("Webhooks", "DiscordWebhookURL")));

        foreach (string webhook in allWebhooks.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            _webhooksGrid.Rows.Add(webhook);
        }

        foreach (KeyValuePair<string, string> pair in config.GetSection("NameColors"))
        {
            _nameColorsGrid.Rows.Add(pair.Key, pair.Value);
        }

        foreach (KeyValuePair<string, string> pair in config.GetSection("SenderWebhooks"))
        {
            foreach (string webhook in ParseList(pair.Value))
            {
                _senderWebhooksGrid.Rows.Add(pair.Key, webhook);
            }
        }
    }

    private void OnSave(object? sender, EventArgs e)
    {
        string listenUrl = _listenUrlTextBox.Text.Trim();
        List<string> webhooks = ReadWebhooks();

        if (string.IsNullOrWhiteSpace(listenUrl))
        {
            MessageBox.Show(
                "The listener URL cannot be empty.",
                "Validation",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning
            );
            return;
        }

        if (!TryReadNameColors(out Dictionary<string, string> nameColors))
        {
            return;
        }

        Dictionary<string, List<string>> senderWebhooks = ReadSenderWebhooks();
        WriteIniFile(listenUrl, webhooks, nameColors, senderWebhooks);

        DialogResult = DialogResult.OK;
        Close();
    }

    private List<string> ReadWebhooks()
    {
        var webhooks = new List<string>();

        foreach (DataGridViewRow row in _webhooksGrid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            string url = row.Cells[0].Value?.ToString()?.Trim() ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(url))
            {
                webhooks.Add(url);
            }
        }

        return webhooks.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private bool TryReadNameColors(out Dictionary<string, string> result)
    {
        result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (DataGridViewRow row in _nameColorsGrid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            string name = row.Cells[0].Value?.ToString()?.Trim() ?? string.Empty;
            string colorRaw = row.Cells[1].Value?.ToString()?.Trim() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(colorRaw))
            {
                continue;
            }

            if (!TryNormalizeColor(colorRaw, out string normalizedColor))
            {
                MessageBox.Show(
                    $"Invalid color for sender '{name}': {colorRaw}",
                    "Validation",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning
                );
                return false;
            }

            result[name] = normalizedColor;
        }

        return true;
    }

    private Dictionary<string, List<string>> ReadSenderWebhooks()
    {
        var result = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (DataGridViewRow row in _senderWebhooksGrid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }

            string name = row.Cells[0].Value?.ToString()?.Trim() ?? string.Empty;
            string webhook = row.Cells[1].Value?.ToString()?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(webhook))
            {
                continue;
            }

            if (!result.TryGetValue(name, out List<string>? urls))
            {
                urls = new List<string>();
                result[name] = urls;
            }

            if (!urls.Contains(webhook, StringComparer.OrdinalIgnoreCase))
            {
                urls.Add(webhook);
            }
        }

        return result;
    }

    private void WriteIniFile(
        string listenUrl,
        IReadOnlyCollection<string> webhooks,
        IReadOnlyDictionary<string, string> nameColors,
        IReadOnlyDictionary<string, List<string>> senderWebhooks
    )
    {
        // Load current configuration to preserve startup setting
        bool startWithWindows = false;
        try
        {
            AppConfig currentConfig = AppConfig.Load(_configPath);
            startWithWindows = currentConfig.StartWithWindows;
        }
        catch
        {
            // If loading fails, default to false
        }

        // Write both current and legacy keys so older configs remain compatible.
        var lines = new List<string>
        {
            "[General]",
            $"StartWithWindows={startWithWindows.ToString().ToLowerInvariant()}",
            string.Empty,
            "[Webhooks]",
            $"ListenUrl={listenUrl}",
            $"ConanWebhookURL={listenUrl}",
            $"DiscordWebhookURLs={string.Join(',', webhooks)}",
            $"DiscordWebhookURL={string.Join(',', webhooks)}",
            string.Empty,
            "[NameColors]",
        };

        foreach (
            KeyValuePair<string, string> pair in nameColors.OrderBy(
                pair => pair.Key,
                StringComparer.OrdinalIgnoreCase
            )
        )
        {
            lines.Add($"{pair.Key}={pair.Value}");
        }

        lines.Add(string.Empty);
        lines.Add("[SenderWebhooks]");

        foreach (
            KeyValuePair<string, List<string>> pair in senderWebhooks.OrderBy(
                pair => pair.Key,
                StringComparer.OrdinalIgnoreCase
            )
        )
        {
            lines.Add($"{pair.Key}={string.Join(',', pair.Value)}");
        }

        File.WriteAllLines(_configPath, lines, Encoding.UTF8);
        Logger.Log(
            $"Saved config to {_configPath}. Webhooks={webhooks.Count}, colors={nameColors.Count}, senderRoutes={senderWebhooks.Count}"
        );
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    private static IEnumerable<string> ParseList(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Enumerable.Empty<string>();
        }

        return value.Split(
            [',', ';'],
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
        );
    }

    private static bool TryNormalizeColor(string raw, out string normalized)
    {
        normalized = string.Empty;
        if (!ColorHelper.TryParseColor(raw, out int parsedColor))
        {
            return false;
        }

        normalized = $"#{parsedColor:X6}";
        return true;
    }

    private static string FirstNonEmpty(params string[] values)
    {
        return values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ?? string.Empty;
    }

    private static Icon LoadWindowIcon()
    {
        Icon? extractedIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        return extractedIcon is not null ? (Icon)extractedIcon.Clone() : SystemIcons.Application;
    }

    // ── Dark title bar (DWM) ─────────────────────────────────────────────

    private void TryEnableDarkTitleBar()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        int useDarkMode = 1;
        int size = Marshal.SizeOf<int>();

        int result = DwmSetWindowAttribute(
            Handle,
            DwmwaUseImmersiveDarkMode,
            ref useDarkMode,
            size
        );
        if (result != 0)
        {
            _ = DwmSetWindowAttribute(
                Handle,
                DwmwaUseImmersiveDarkModeBefore20H1,
                ref useDarkMode,
                size
            );
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(
        IntPtr hwnd,
        int dwAttribute,
        ref int pvAttribute,
        int cbAttribute
    );

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, string lParam);
}
