using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace MaskNetAnalyzer
{
    public class MainForm : Form
    {
        // Obsidian Luxury Palette matching MASK 11 by Sirch
        private static readonly Color BgRoot     = Color.FromArgb(10, 11, 16);
        private static readonly Color BgSurface  = Color.FromArgb(18, 20, 29);
        private static readonly Color BgElevated = Color.FromArgb(26, 29, 42);
        private static readonly Color BorderCol  = Color.FromArgb(44, 49, 68);
        private static readonly Color TextMain   = Color.FromArgb(240, 243, 250);
        private static readonly Color TextMuted  = Color.FromArgb(148, 158, 178);
        private static readonly Color AccentBlue = Color.FromArgb(72, 168, 245);
        private static readonly Color AccentGreen= Color.FromArgb(56, 206, 142);
        private static readonly Color AccentRed  = Color.FromArgb(244, 67, 84);
        private static readonly Color AccentAmber= Color.FromArgb(245, 148, 52);

        private readonly NetworkEngine _engine = new NetworkEngine();
        private readonly Timer _uiTimer = new Timer();

        // Capture timer state
        private int _targetDurationSec = 0; // 0 = unlimited
        private DateTime _captureStartLocal;

        // Header controls
        private Label _lblOsBadge;
        private Label _lblEtwStatus;
        private Button _btnElevate;

        // KPI labels
        private Label _kpiTelemetryVal, _kpiTelemetrySub;
        private Label _kpiDomainsVal, _kpiDomainsSub;
        private Label _kpiUploadVal, _kpiUploadSub;
        private Label _kpiRamVal, _kpiRamSub;

        // Controls bar
        private Button _btnCap1m, _btnCap3m, _btnCap5m, _btnCapFree, _btnStop;
        private Button _btnSaveJson, _btnExportHtml;
        private Label _lblTimer;
        private TextBox _txtSearch;
        private ComboBox _cmbCatFilter;
        private CheckBox _chkHideLocal;

        // Tabs & Grids
        private TabControl _tabs;
        private DataGridView _gridConn;
        private DataGridView _gridProc;

        // Comparison Tab Controls
        private CaptureReport _compWinReport;
        private CaptureReport _compMaskReport;
        private Label _lblCompWinFile, _lblCompMaskFile;
        private Button _btnLoadWin, _btnLoadMask, _btnUseCurrentAsWin, _btnUseCurrentAsMask, _btnExportCompHtml;
        private Panel _pnlCompCanvas;
        private ListBox _lstEliminatedDomains;
        private ListBox _lstSilencedProcs;

        public MainForm()
        {
            Text = "MASK NetAnalyzer — Audit Réseau & Télémétrie (by Sirch)";
            Size = new Size(1280, 820);
            MinimumSize = new Size(1060, 700);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = BgRoot;
            ForeColor = TextMain;
            Font = new Font("Segoe UI", 9.5f);
            DoubleBuffered = true;

            LoadEmbeddedIcon();
            BuildUi();
            RefreshSystemBadges();

            _uiTimer.Interval = 700;
            _uiTimer.Tick += (s, e) => OnUiTick();
            _uiTimer.Start();

            FormClosing += (s, e) =>
            {
                _uiTimer.Stop();
                _engine.Dispose();
            };
        }

        private void LoadEmbeddedIcon()
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("mask11.ico"))
                {
                    if (s != null) Icon = new Icon(s);
                }
            }
            catch { }
        }

        private Image LoadEmbeddedLogo()
        {
            try
            {
                Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("logo_dark.png");
                if (s != null) return Image.FromStream(s);
            }
            catch { }
            return null;
        }

        private void BuildUi()
        {
            // ==================== 1. HEADER BAR ====================
            var pnlHeader = new Panel { Dock = DockStyle.Top, Height = 68, BackColor = Color.FromArgb(6, 7, 10), Padding = new Padding(16, 8, 16, 8) };
            pnlHeader.Paint += (s, e) =>
            {
                using (var pen = new Pen(BorderCol))
                    e.Graphics.DrawLine(pen, 0, pnlHeader.Height - 1, pnlHeader.Width, pnlHeader.Height - 1);
            };

            var picLogo = new PictureBox { Location = new Point(14, 10), Size = new Size(256, 46), SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Transparent };
            picLogo.Image = LoadEmbeddedLogo();
            pnlHeader.Controls.Add(picLogo);

            var lblTitle = new Label
            {
                Text = "BY SIRCH",
                Location = new Point(280, 15),
                AutoSize = true,
                Font = new Font("Segoe UI Semibold", 10.5f),
                ForeColor = TextMain
            };
            var lblSub = new Label
            {
                Text = "Inspecteur réseau, DNS && télémétrie — MASK 11 vs Windows 11",
                Location = new Point(280, 38),
                AutoSize = true,
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = TextMuted
            };
            pnlHeader.Controls.Add(lblTitle);
            pnlHeader.Controls.Add(lblSub);

            var pnlRightHdr = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Padding = new Padding(0, 11, 0, 0),
                BackColor = Color.Transparent
            };

            _lblOsBadge = new Label
            {
                AutoSize = true,
                Padding = new Padding(10, 6, 10, 6),
                Margin = new Padding(6, 0, 6, 0),
                Font = new Font("Segoe UI Semibold", 9f),
                BackColor = BgElevated,
                ForeColor = AccentGreen
            };
            _lblEtwStatus = new Label
            {
                AutoSize = true,
                Padding = new Padding(10, 6, 10, 6),
                Margin = new Padding(6, 0, 6, 0),
                Font = new Font("Segoe UI Semibold", 8.5f),
                BackColor = BgElevated,
                ForeColor = TextMuted
            };
            _btnElevate = MakeButton("Mode Admin (ETW)", Color.FromArgb(46, 54, 78), TextMain, 140);
            _btnElevate.Click += (s, e) => RelaunchAsAdmin();

            pnlRightHdr.Controls.Add(_lblOsBadge);
            pnlRightHdr.Controls.Add(_lblEtwStatus);
            pnlRightHdr.Controls.Add(_btnElevate);
            pnlHeader.Controls.Add(pnlRightHdr);

            // ==================== 2. KPI STRIP ====================
            var tblKpi = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 96,
                ColumnCount = 4,
                RowCount = 1,
                Padding = new Padding(14, 10, 14, 6),
                BackColor = BgRoot
            };
            for (int i = 0; i < 4; i++) tblKpi.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));

            tblKpi.Controls.Add(CreateKpiCard("TÉLÉMÉTRIE & PUB MICROSOFT", out _kpiTelemetryVal, out _kpiTelemetrySub, AccentRed), 0, 0);
            tblKpi.Controls.Add(CreateKpiCard("DESTINATIONS EXTERNES", out _kpiDomainsVal, out _kpiDomainsSub, TextMain), 1, 0);
            tblKpi.Controls.Add(CreateKpiCard("DONNÉES ENVOYÉES (UPLOAD)", out _kpiUploadVal, out _kpiUploadSub, AccentAmber), 2, 0);
            tblKpi.Controls.Add(CreateKpiCard("RAM & PROCESSUS AU REPOS", out _kpiRamVal, out _kpiRamSub, AccentBlue), 3, 0);

            // ==================== 3. ACTION / TIMER BAR ====================
            var pnlBar = new Panel { Dock = DockStyle.Top, Height = 52, BackColor = BgSurface, Padding = new Padding(14, 9, 14, 9) };
            pnlBar.Paint += (s, e) =>
            {
                using (var pen = new Pen(BorderCol))
                {
                    e.Graphics.DrawLine(pen, 0, 0, pnlBar.Width, 0);
                    e.Graphics.DrawLine(pen, 0, pnlBar.Height - 1, pnlBar.Width, pnlBar.Height - 1);
                }
            };

            var flLeft = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false, BackColor = Color.Transparent };
            _btnCap1m   = MakeButton("Capture 1 min", Color.FromArgb(30, 88, 66), Color.White, 108);
            _btnCap3m   = MakeButton("Capture 3 min", Color.FromArgb(30, 108, 78), Color.White, 108);
            _btnCap5m   = MakeButton("Capture 5 min ★", Color.FromArgb(36, 136, 94), Color.White, 124);
            _btnCapFree = MakeButton("Capture Libre", Color.FromArgb(44, 68, 114), Color.White, 108);
            _btnStop    = MakeButton("Arrêter", Color.FromArgb(148, 38, 48), Color.White, 86);
            _btnStop.Enabled = false;

            _btnCap1m.Click   += (s, e) => BeginCapture(60);
            _btnCap3m.Click   += (s, e) => BeginCapture(180);
            _btnCap5m.Click   += (s, e) => BeginCapture(300);
            _btnCapFree.Click += (s, e) => BeginCapture(0);
            _btnStop.Click    += (s, e) => EndCapture(false);

            _lblTimer = new Label
            {
                Text = "En attente",
                AutoSize = true,
                Font = new Font("Consolas", 11f, FontStyle.Bold),
                ForeColor = TextMuted,
                Padding = new Padding(12, 6, 8, 0)
            };

            flLeft.Controls.AddRange(new Control[] { _btnCap1m, _btnCap3m, _btnCap5m, _btnCapFree, _btnStop, _lblTimer });

            var flRight = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, BackColor = Color.Transparent };
            _btnSaveJson   = MakeButton("Sauver Rapport (.json)", BgElevated, TextMain, 155);
            _btnExportHtml = MakeButton("Exporter Visuel (.html)", BgElevated, AccentBlue, 155);
            _btnSaveJson.Click   += (s, e) => SaveCurrentJson();
            _btnExportHtml.Click += (s, e) => ExportCurrentHtml();
            flRight.Controls.AddRange(new Control[] { _btnSaveJson, _btnExportHtml });

            pnlBar.Controls.Add(flLeft);
            pnlBar.Controls.Add(flRight);

            // ==================== 4. TABS ====================
            _tabs = new TabControl
            {
                Dock = DockStyle.Fill,
                Padding = new Point(16, 6),
                Font = new Font("Segoe UI Semibold", 9.5f)
            };

            var tabConn = new TabPage("  1. Connexions & Destinations  ") { BackColor = BgRoot, ForeColor = TextMain, Padding = new Padding(10) };
            var tabProc = new TabPage("  2. Par Processus (.exe)  ") { BackColor = BgRoot, ForeColor = TextMain, Padding = new Padding(10) };
            var tabComp = new TabPage("  3. Comparateur MASK 11 vs Windows 11  ") { BackColor = BgRoot, ForeColor = TextMain, Padding = new Padding(12) };

            BuildConnectionsTab(tabConn);
            BuildProcessesTab(tabProc);
            BuildCompareTab(tabComp);

            _tabs.TabPages.AddRange(new[] { tabConn, tabProc, tabComp });

            // Add in proper docking order (Fill first, then Top in reverse order!)
            Controls.Add(_tabs);
            Controls.Add(pnlBar);
            Controls.Add(tblKpi);
            Controls.Add(pnlHeader);
        }

        private Panel CreateKpiCard(string title, out Label valLbl, out Label subLbl, Color accent)
        {
            var card = new Panel { Dock = DockStyle.Fill, BackColor = BgSurface, Margin = new Padding(6, 0, 6, 0), Padding = new Padding(14, 10, 14, 10) };
            card.Paint += (s, e) =>
            {
                using (var pen = new Pen(BorderCol))
                    e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
                using (var br = new SolidBrush(accent))
                    e.Graphics.FillRectangle(br, 0, 0, 4, card.Height);
            };
            var lblT = new Label { Text = title, UseMnemonic = false, Location = new Point(14, 8), AutoSize = true, Font = new Font("Segoe UI Semibold", 7.8f), ForeColor = TextMuted };
            valLbl = new Label { Text = "0", Location = new Point(13, 26), AutoSize = true, Font = new Font("Segoe UI Bold", 18f), ForeColor = accent };
            subLbl = new Label { Text = "Prêt", Location = new Point(14, 58), AutoSize = true, Font = new Font("Segoe UI", 8.2f), ForeColor = TextMuted };
            card.Controls.AddRange(new Control[] { lblT, valLbl, subLbl });
            return card;
        }

        private Button MakeButton(string text, Color bg, Color fg, int width)
        {
            var b = new Button
            {
                Text = text,
                Width = width,
                Height = 32,
                FlatStyle = FlatStyle.Flat,
                BackColor = bg,
                ForeColor = fg,
                Font = new Font("Segoe UI Semibold", 8.8f),
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 8, 0)
            };
            b.FlatAppearance.BorderColor = BorderCol;
            b.FlatAppearance.BorderSize = 1;
            return b;
        }

        private void BuildConnectionsTab(TabPage page)
        {
            var flFilter = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 38, BackColor = BgRoot, Padding = new Padding(2, 4, 2, 4) };
            var lblF = new Label { Text = "Filtrer :", AutoSize = true, ForeColor = TextMuted, Padding = new Padding(0, 6, 4, 0) };
            _txtSearch = new TextBox { Width = 240, BackColor = BgSurface, ForeColor = TextMain, BorderStyle = BorderStyle.FixedSingle };
            _txtSearch.TextChanged += (s, e) => UpdateGrids();

            _cmbCatFilter = new ComboBox { Width = 210, DropDownStyle = ComboBoxStyle.DropDownList, BackColor = BgSurface, ForeColor = TextMain, FlatStyle = FlatStyle.Flat };
            _cmbCatFilter.Items.AddRange(new object[]
            {
                "Toutes les catégories",
                "Télémétrie Microsoft",
                "Cloud / Pub / Bing MS",
                "SmartScreen / Sécurité",
                "Windows Update / Store",
                "Navigateur",
                "Application / Tiers",
                "Local / Horloge NTP"
            });
            _cmbCatFilter.SelectedIndex = 0;
            _cmbCatFilter.SelectedIndexChanged += (s, e) => UpdateGrids();

            _chkHideLocal = new CheckBox { Text = "Masquer Local / NTP", Checked = true, AutoSize = true, ForeColor = TextMuted, Padding = new Padding(10, 4, 0, 0) };
            _chkHideLocal.CheckedChanged += (s, e) => UpdateGrids();

            flFilter.Controls.AddRange(new Control[] { lblF, _txtSearch, _cmbCatFilter, _chkHideLocal });

            _gridConn = CreateDarkGrid();
            _gridConn.Columns.Add("Cat", "Catégorie");
            _gridConn.Columns.Add("Proc", "Processus");
            _gridConn.Columns.Add("Pid", "PID");
            _gridConn.Columns.Add("Domain", "Domaine / Serveur contacté");
            _gridConn.Columns.Add("IpPort", "IP : Port");
            _gridConn.Columns.Add("Proto", "Proto");
            _gridConn.Columns.Add("Hits", "Hits");
            _gridConn.Columns.Add("Sent", "Envoyé");
            _gridConn.Columns.Add("Recv", "Reçu");
            _gridConn.Columns.Add("Status", "Statut / Source");
            _gridConn.Columns.Add("Last", "Dernier");

            _gridConn.Columns["Cat"].Width = 155;
            _gridConn.Columns["Proc"].Width = 148;
            _gridConn.Columns["Pid"].Width = 58;
            _gridConn.Columns["Domain"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            _gridConn.Columns["IpPort"].Width = 160;
            _gridConn.Columns["Proto"].Width = 62;
            _gridConn.Columns["Hits"].Width = 54;
            _gridConn.Columns["Sent"].Width = 88;
            _gridConn.Columns["Recv"].Width = 88;
            _gridConn.Columns["Status"].Width = 122;
            _gridConn.Columns["Last"].Width = 72;

            // Context menu to copy domain/IP
            var ctx = new ContextMenuStrip();
            ctx.Items.Add("Copier le domaine / IP", null, (s, e) =>
            {
                if (_gridConn.SelectedRows.Count > 0)
                {
                    string dom = (_gridConn.SelectedRows[0].Cells["Domain"].Value ?? "").ToString();
                    string ip = (_gridConn.SelectedRows[0].Cells["IpPort"].Value ?? "").ToString();
                    Clipboard.SetText(string.IsNullOrEmpty(dom) || dom.StartsWith("(") ? ip : dom);
                }
            });
            _gridConn.ContextMenuStrip = ctx;

            page.Controls.Add(_gridConn);
            page.Controls.Add(flFilter);
        }

        private void BuildProcessesTab(TabPage page)
        {
            _gridProc = CreateDarkGrid();
            _gridProc.Columns.Add("Proc", "Processus (.exe)");
            _gridProc.Columns.Add("Cat", "Catégorie dominante");
            _gridProc.Columns.Add("Dests", "Destinations uniques");
            _gridProc.Columns.Add("Tel", "Pings Télémétrie / Pub");
            _gridProc.Columns.Add("Hits", "Total Hits");
            _gridProc.Columns.Add("Sent", "Envoyé (Upload)");
            _gridProc.Columns.Add("Recv", "Reçu (Download)");
            _gridProc.Columns.Add("Path", "Chemin complet");

            _gridProc.Columns["Proc"].Width = 165;
            _gridProc.Columns["Cat"].Width = 165;
            _gridProc.Columns["Dests"].Width = 130;
            _gridProc.Columns["Tel"].Width = 135;
            _gridProc.Columns["Hits"].Width = 85;
            _gridProc.Columns["Sent"].Width = 110;
            _gridProc.Columns["Recv"].Width = 110;
            _gridProc.Columns["Path"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;

            page.Controls.Add(_gridProc);
        }

        private void BuildCompareTab(TabPage page)
        {
            var pnlTop = new Panel { Dock = DockStyle.Top, Height = 92, BackColor = BgSurface, Padding = new Padding(12) };
            pnlTop.Paint += (s, e) =>
            {
                using (var pen = new Pen(BorderCol)) e.Graphics.DrawRectangle(pen, 0, 0, pnlTop.Width - 1, pnlTop.Height - 1);
            };

            _btnLoadWin = MakeButton("Charger Windows 11 (.json)", Color.FromArgb(128, 36, 46), Color.White, 190);
            _btnLoadWin.Location = new Point(12, 12);
            _btnLoadWin.Click += (s, e) => LoadCompFile(false);

            _btnUseCurrentAsWin = MakeButton("Utiliser capture actuelle", BgElevated, TextMuted, 162);
            _btnUseCurrentAsWin.Location = new Point(210, 12);
            _btnUseCurrentAsWin.Click += (s, e) => { _compWinReport = _engine.BuildReport("Windows 11 Classique"); UpdateCompareView(); };

            _lblCompWinFile = new Label { Text = "Aucun rapport Windows 11 chargé", Location = new Point(382, 19), AutoSize = true, ForeColor = TextMuted };

            _btnLoadMask = MakeButton("Charger MASK 11 (.json)", Color.FromArgb(30, 118, 82), Color.White, 190);
            _btnLoadMask.Location = new Point(12, 50);
            _btnLoadMask.Click += (s, e) => LoadCompFile(true);

            _btnUseCurrentAsMask = MakeButton("Utiliser capture actuelle", BgElevated, AccentGreen, 162);
            _btnUseCurrentAsMask.Location = new Point(210, 50);
            _btnUseCurrentAsMask.Click += (s, e) => { _compMaskReport = _engine.BuildReport("MASK 11 (by Sirch)"); UpdateCompareView(); };

            _lblCompMaskFile = new Label { Text = "Aucun rapport MASK 11 chargé", Location = new Point(382, 57), AutoSize = true, ForeColor = TextMuted };

            _btnExportCompHtml = MakeButton("Exporter Comparatif HTML", Color.FromArgb(42, 92, 168), Color.White, 190);
            _btnExportCompHtml.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnExportCompHtml.Location = new Point(pnlTop.Width - 208, 30);
            _btnExportCompHtml.Click += (s, e) => ExportComparisonHtml();

            pnlTop.Controls.AddRange(new Control[]
            {
                _btnLoadWin, _btnUseCurrentAsWin, _lblCompWinFile,
                _btnLoadMask, _btnUseCurrentAsMask, _lblCompMaskFile,
                _btnExportCompHtml
            });

            var split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                SplitterDistance = 305,
                BackColor = BgRoot,
                Panel1MinSize = 200,
                Panel2MinSize = 140
            };

            _pnlCompCanvas = new Panel { Dock = DockStyle.Fill, BackColor = BgSurface, Padding = new Padding(14) };
            typeof(Panel).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_pnlCompCanvas, true, null);
            _pnlCompCanvas.Paint += OnPaintComparisonCanvas;
            split.Panel1.Controls.Add(_pnlCompCanvas);

            var tblLists = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(0, 8, 0, 0), BackColor = BgRoot };
            tblLists.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            tblLists.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));

            var grpDom = new Panel { Dock = DockStyle.Fill, BackColor = BgSurface, Margin = new Padding(0, 0, 6, 0), Padding = new Padding(10) };
            var lblD = new Label { Text = "Domaines Télémétrie / Pub éliminés sur MASK 11 :", Dock = DockStyle.Top, Height = 24, Font = new Font("Segoe UI Semibold", 9.5f), ForeColor = AccentRed };
            _lstEliminatedDomains = new ListBox { Dock = DockStyle.Fill, BackColor = Color.FromArgb(14, 15, 22), ForeColor = Color.FromArgb(255, 158, 168), BorderStyle = BorderStyle.None, Font = new Font("Consolas", 9.5f) };
            grpDom.Controls.Add(_lstEliminatedDomains);
            grpDom.Controls.Add(lblD);

            var grpProc = new Panel { Dock = DockStyle.Fill, BackColor = BgSurface, Margin = new Padding(6, 0, 0, 0), Padding = new Padding(10) };
            var lblP = new Label { Text = "Processus devenus silencieux sur MASK 11 :", Dock = DockStyle.Top, Height = 24, Font = new Font("Segoe UI Semibold", 9.5f), ForeColor = AccentGreen };
            _lstSilencedProcs = new ListBox { Dock = DockStyle.Fill, BackColor = Color.FromArgb(14, 15, 22), ForeColor = Color.FromArgb(130, 232, 185), BorderStyle = BorderStyle.None, Font = new Font("Consolas", 9.5f) };
            grpProc.Controls.Add(_lstSilencedProcs);
            grpProc.Controls.Add(lblP);

            tblLists.Controls.Add(grpDom, 0, 0);
            tblLists.Controls.Add(grpProc, 1, 0);
            split.Panel2.Controls.Add(tblLists);

            page.Controls.Add(split);
            page.Controls.Add(pnlTop);
        }

        private DataGridView CreateDarkGrid()
        {
            var g = new DataGridView
            {
                Dock = DockStyle.Fill,
                BackgroundColor = BgRoot,
                BorderStyle = BorderStyle.None,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                GridColor = Color.FromArgb(28, 32, 46),
                RowHeadersVisible = false,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                ReadOnly = true,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                EnableHeadersVisualStyles = false,
                AutoGenerateColumns = false
            };
            g.ColumnHeadersHeight = 32;
            g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
            g.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = BgElevated,
                ForeColor = TextMuted,
                Font = new Font("Segoe UI Semibold", 8.5f),
                SelectionBackColor = BgElevated,
                Padding = new Padding(6, 0, 6, 0)
            };
            g.DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = BgSurface,
                ForeColor = TextMain,
                SelectionBackColor = Color.FromArgb(40, 52, 78),
                SelectionForeColor = Color.White,
                Font = new Font("Segoe UI", 9f),
                Padding = new Padding(6, 3, 6, 3)
            };
            g.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle { BackColor = Color.FromArgb(14, 16, 24) };
            g.RowTemplate.Height = 27;
            typeof(DataGridView).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(g, true, null);
            return g;
        }

        private void RefreshSystemBadges()
        {
            var snap = _engine.GetSystemSnapshot();
            _lblOsBadge.Text = snap.IsMask11 ? "OS : MASK 11 (by Sirch)" : "OS : " + snap.OsProductName;
            _lblOsBadge.ForeColor = snap.IsMask11 ? AccentGreen : AccentRed;

            _lblEtwStatus.Text = _engine.IsAdmin
                ? (_engine.EtwActive ? "● ETW KERNEL ACTIF" : "● ADMIN PRÊT (ETW)")
                : "○ Mode Standard (DNS/TCP)";
            _lblEtwStatus.ForeColor = _engine.IsAdmin ? AccentGreen : AccentAmber;
            _btnElevate.Visible = !_engine.IsAdmin;

            _kpiRamVal.Text = snap.UsedRamGb.ToString("0.00") + " Go";
            _kpiRamSub.Text = snap.RunningProcessCount + " proc. • " + snap.RunningServiceCount + " services • " + snap.HostsBlockedCount + " hosts bloqués";
        }

        private void RelaunchAsAdmin()
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = Application.ExecutablePath,
                    UseShellExecute = true,
                    Verb = "runas"
                };
                Process.Start(psi);
                Close();
            }
            catch { }
        }

        private void BeginCapture(int durationSec)
        {
            _targetDurationSec = durationSec;
            _captureStartLocal = DateTime.Now;
            _engine.StartCapture();

            _btnCap1m.Enabled = false;
            _btnCap3m.Enabled = false;
            _btnCap5m.Enabled = false;
            _btnCapFree.Enabled = false;
            _btnStop.Enabled = true;

            RefreshSystemBadges();
            OnUiTick();
        }

        private void EndCapture(bool autoFinished)
        {
            _engine.StopCapture();
            _btnCap1m.Enabled = true;
            _btnCap3m.Enabled = true;
            _btnCap5m.Enabled = true;
            _btnCapFree.Enabled = true;
            _btnStop.Enabled = false;
            _lblTimer.Text = autoFinished ? "Capture terminée ✔" : "Capture arrêtée";
            _lblTimer.ForeColor = AccentGreen;
            RefreshSystemBadges();
            UpdateGrids();

            if (autoFinished)
            {
                MessageBox.Show(this,
                    "Capture chronométrée terminée !\nClique sur « Sauver Rapport (.json) » pour l'utiliser dans le comparateur MASK 11 vs Windows 11.",
                    "MASK NetAnalyzer — by Sirch", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void OnUiTick()
        {
            if (_engine.IsCapturing)
            {
                int elapsed = (int)(DateTime.Now - _captureStartLocal).TotalSeconds;
                if (_targetDurationSec > 0)
                {
                    int rem = Math.Max(0, _targetDurationSec - elapsed);
                    _lblTimer.Text = string.Format("● {0:00}:{1:00} restant", rem / 60, rem % 60);
                    _lblTimer.ForeColor = AccentAmber;
                    if (rem == 0)
                    {
                        EndCapture(true);
                        return;
                    }
                }
                else
                {
                    _lblTimer.Text = string.Format("● EN COURS ({0:00}:{1:00})", elapsed / 60, elapsed % 60);
                    _lblTimer.ForeColor = AccentGreen;
                }
                UpdateGrids();
            }
        }

        private void UpdateGrids()
        {
            var report = _engine.BuildReport();

            // Update KPI cards
            _kpiTelemetryVal.Text = report.TelemetryAndAdsCount.ToString();
            _kpiTelemetryVal.ForeColor = report.TelemetryAndAdsCount == 0 ? AccentGreen : AccentRed;
            _kpiTelemetrySub.Text = string.Format("Télémétrie: {0} • Pub/Cloud: {1} • Bloqués hosts: {2}", report.TelemetryOnlyCount, report.CloudAdsOnlyCount, report.BlockedByHostsCount);

            _kpiDomainsVal.Text = report.UniqueExternalDomains.ToString();
            _kpiDomainsSub.Text = string.Format("{0} processus parlent • SmartScreen: {1} • Update/Store: {2}", report.ActiveTalkingProcesses, report.SmartScreenCount, report.WindowsUpdateStoreCount);

            long sent = report.TotalBytesSent > 0 ? report.TotalBytesSent : report.NicDeltaBytesSent;
            long recv = report.TotalBytesReceived > 0 ? report.TotalBytesReceived : report.NicDeltaBytesReceived;
            _kpiUploadVal.Text = FormatUtils.FormatBytes(sent);
            _kpiUploadSub.Text = "Reçu (Download) : " + FormatUtils.FormatBytes(recv);

            _kpiRamVal.Text = report.UsedRamGb.ToString("0.00") + " Go (" + report.UsedRamPercent.ToString("0") + "%)";
            _kpiRamSub.Text = report.RunningProcessCount + " proc. • " + report.RunningServiceCount + " services actifs";

            // Filter connections grid
            string q = (_txtSearch.Text ?? "").Trim().ToLowerInvariant();
            string catSel = _cmbCatFilter.SelectedIndex > 0 ? _cmbCatFilter.SelectedItem.ToString() : null;
            bool hideLocal = _chkHideLocal.Checked;

            var filtered = report.Connections.Where(r =>
            {
                if (hideLocal && r.Category == TrafficCategory.LocalOrNtp) return false;
                if (catSel != null && r.CategoryLabel != catSel) return false;
                if (q.Length > 0)
                {
                    bool m = (r.Domain ?? "").ToLowerInvariant().Contains(q)
                          || (r.ProcessName ?? "").ToLowerInvariant().Contains(q)
                          || (r.RemoteIp ?? "").ToLowerInvariant().Contains(q);
                    if (!m) return false;
                }
                return true;
            }).ToList();

            int firstRowConn = _gridConn.FirstDisplayedScrollingRowIndex;
            _gridConn.SuspendLayout();
            _gridConn.Rows.Clear();
            foreach (var r in filtered)
            {
                int idx = _gridConn.Rows.Add(
                    r.CategoryLabel,
                    r.ProcessName,
                    r.Pid,
                    string.IsNullOrEmpty(r.Domain) ? "(IP directe)" : r.Domain,
                    string.IsNullOrEmpty(r.RemoteIp) ? "-" : (r.RemoteIp + ":" + r.RemotePort),
                    r.Protocol,
                    r.HitCount,
                    FormatUtils.FormatBytes(r.BytesSent),
                    FormatUtils.FormatBytes(r.BytesReceived),
                    r.BlockedByHosts ? "BLOQUÉ (hosts)" : r.Source,
                    r.LastSeen
                );
                var row = _gridConn.Rows[idx];
                row.Cells["Cat"].Style.ForeColor = CategoryMeta.GetColor(r.Category);
                row.Cells["Cat"].Style.Font = new Font("Segoe UI Semibold", 8.8f);
                if (r.BlockedByHosts) row.Cells["Status"].Style.ForeColor = AccentGreen;
            }
            if (firstRowConn >= 0 && firstRowConn < _gridConn.Rows.Count) _gridConn.FirstDisplayedScrollingRowIndex = firstRowConn;
            _gridConn.ResumeLayout();

            // Update processes grid
            _gridProc.SuspendLayout();
            _gridProc.Rows.Clear();
            foreach (var p in report.Processes)
            {
                int idx = _gridProc.Rows.Add(
                    p.ProcessName,
                    p.TopCategory,
                    p.UniqueDestinations,
                    p.TelemetryDestinations,
                    p.TotalHits,
                    FormatUtils.FormatBytes(p.BytesSent),
                    FormatUtils.FormatBytes(p.BytesReceived),
                    p.ProcessPath
                );
                _gridProc.Rows[idx].Cells["Cat"].Style.ForeColor = CategoryMeta.GetColor(p.DominantCategory);
                if (p.TelemetryDestinations > 0) _gridProc.Rows[idx].Cells["Tel"].Style.ForeColor = AccentRed;
            }
            _gridProc.ResumeLayout();
        }

        private void SaveCurrentJson()
        {
            var r = _engine.BuildReport();
            string prefix = r.IsMask11 ? "MASK11" : "Windows11";
            using (var sfd = new SaveFileDialog
            {
                Filter = "Rapport MASK NetAnalyzer (*.json)|*.json",
                FileName = string.Format("{0}_{1:yyyy-MM-dd_HHmm}.json", prefix, DateTime.Now)
            })
            {
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    CaptureReport.SaveJson(r, sfd.FileName);
                    MessageBox.Show(this, "Rapport sauvegardé :\n" + sfd.FileName, "MASK NetAnalyzer", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
        }

        private void ExportCurrentHtml()
        {
            var r = _engine.BuildReport();
            string prefix = r.IsMask11 ? "Audit_MASK11" : "Audit_Windows11";
            using (var sfd = new SaveFileDialog
            {
                Filter = "Rapport Visuel HTML (*.html)|*.html",
                FileName = string.Format("{0}_{1:yyyy-MM-dd_HHmm}.html", prefix, DateTime.Now)
            })
            {
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    HtmlReportGenerator.GenerateSingleReport(r, sfd.FileName);
                    Process.Start(new ProcessStartInfo(sfd.FileName) { UseShellExecute = true });
                }
            }
        }

        private void LoadCompFile(bool isMask)
        {
            using (var ofd = new OpenFileDialog { Filter = "Rapport MASK NetAnalyzer (*.json)|*.json" })
            {
                if (ofd.ShowDialog(this) == DialogResult.OK)
                {
                    try
                    {
                        var r = CaptureReport.LoadJson(ofd.FileName);
                        if (isMask)
                        {
                            _compMaskReport = r;
                            _lblCompMaskFile.Text = Path.GetFileName(ofd.FileName) + "  (" + r.ProfileLabel + " • " + r.DurationSeconds + "s)";
                            _lblCompMaskFile.ForeColor = AccentGreen;
                        }
                        else
                        {
                            _compWinReport = r;
                            _lblCompWinFile.Text = Path.GetFileName(ofd.FileName) + "  (" + r.ProfileLabel + " • " + r.DurationSeconds + "s)";
                            _lblCompWinFile.ForeColor = AccentRed;
                        }
                        UpdateCompareView();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, "Erreur de lecture JSON : " + ex.Message, "Erreur", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }

        private void UpdateCompareView()
        {
            _pnlCompCanvas.Invalidate();
            _lstEliminatedDomains.Items.Clear();
            _lstSilencedProcs.Items.Clear();
            if (_compWinReport == null || _compMaskReport == null) return;

            var winTel = new HashSet<string>(
                _compWinReport.Connections.Where(c => (c.Category == TrafficCategory.TelemetryMS || c.Category == TrafficCategory.CloudAdsBingMS) && !c.BlockedByHosts)
                .Select(c => string.IsNullOrEmpty(c.Domain) ? c.RemoteIp : c.Domain),
                StringComparer.OrdinalIgnoreCase);

            var maskTel = new HashSet<string>(
                _compMaskReport.Connections.Where(c => (c.Category == TrafficCategory.TelemetryMS || c.Category == TrafficCategory.CloudAdsBingMS) && !c.BlockedByHosts)
                .Select(c => string.IsNullOrEmpty(c.Domain) ? c.RemoteIp : c.Domain),
                StringComparer.OrdinalIgnoreCase);

            foreach (var d in winTel.Except(maskTel, StringComparer.OrdinalIgnoreCase).OrderBy(x => x))
                _lstEliminatedDomains.Items.Add("✕ " + d);
            if (_lstEliminatedDomains.Items.Count == 0) _lstEliminatedDomains.Items.Add("(Aucune différence sur ces captures)");

            var winP = new HashSet<string>(_compWinReport.Processes.Select(p => p.ProcessName), StringComparer.OrdinalIgnoreCase);
            var maskP = new HashSet<string>(_compMaskReport.Processes.Select(p => p.ProcessName), StringComparer.OrdinalIgnoreCase);
            foreach (var p in winP.Except(maskP, StringComparer.OrdinalIgnoreCase).OrderBy(x => x))
                _lstSilencedProcs.Items.Add("✔ " + p);
            if (_lstSilencedProcs.Items.Count == 0) _lstSilencedProcs.Items.Add("(Aucune différence sur ces captures)");
        }

        private void OnPaintComparisonCanvas(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(BgSurface);

            using (var pen = new Pen(BorderCol))
                g.DrawRectangle(pen, 0, 0, _pnlCompCanvas.Width - 1, _pnlCompCanvas.Height - 1);

            if (_compWinReport == null || _compMaskReport == null)
            {
                using (var f = new Font("Segoe UI", 11f))
                using (var b = new SolidBrush(TextMuted))
                {
                    var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString("Charge un rapport Windows 11 Classique (.json) et un rapport MASK 11 (.json)\npour afficher le comparatif visuel côte à côte !",
                        f, b, new RectangleF(20, 20, _pnlCompCanvas.Width - 40, _pnlCompCanvas.Height - 40), sf);
                }
                return;
            }

            long winSent = _compWinReport.TotalBytesSent > 0 ? _compWinReport.TotalBytesSent : _compWinReport.NicDeltaBytesSent;
            long maskSent = _compMaskReport.TotalBytesSent > 0 ? _compMaskReport.TotalBytesSent : _compMaskReport.NicDeltaBytesSent;

            var rows = new[]
            {
                Tuple.Create("Télémétrie & Pub MS", (double)_compWinReport.TelemetryAndAdsCount, (double)_compMaskReport.TelemetryAndAdsCount, _compWinReport.TelemetryAndAdsCount + " pings", _compMaskReport.TelemetryAndAdsCount + " pings"),
                Tuple.Create("Destinations externes", (double)_compWinReport.UniqueExternalDomains, (double)_compMaskReport.UniqueExternalDomains, _compWinReport.UniqueExternalDomains + " dom.", _compMaskReport.UniqueExternalDomains + " dom."),
                Tuple.Create("Processus parlants", (double)_compWinReport.ActiveTalkingProcesses, (double)_compMaskReport.ActiveTalkingProcesses, _compWinReport.ActiveTalkingProcesses + " proc.", _compMaskReport.ActiveTalkingProcesses + " proc."),
                Tuple.Create("Données envoyées", (double)winSent, (double)maskSent, FormatUtils.FormatBytes(winSent), FormatUtils.FormatBytes(maskSent)),
                Tuple.Create("RAM au repos", _compWinReport.UsedRamGb, _compMaskReport.UsedRamGb, _compWinReport.UsedRamGb.ToString("0.00") + " Go", _compMaskReport.UsedRamGb.ToString("0.00") + " Go"),
                Tuple.Create("Processus totaux", (double)_compWinReport.RunningProcessCount, (double)_compMaskReport.RunningProcessCount, _compWinReport.RunningProcessCount.ToString(), _compMaskReport.RunningProcessCount.ToString())
            };

            int padX = 20;
            int labelW = 175;
            int deltaW = 115;
            int barAreaW = Math.Max(160, _pnlCompCanvas.Width - padX * 2 - labelW - deltaW - 20);
            int rowH = Math.Max(40, (_pnlCompCanvas.Height - 28) / rows.Length);

            using (var fLbl = new Font("Segoe UI Semibold", 9.2f))
            using (var fBar = new Font("Segoe UI Semibold", 8f))
            using (var fDelta = new Font("Segoe UI Bold", 10f))
            using (var brText = new SolidBrush(TextMain))
            using (var brTrack = new SolidBrush(Color.FromArgb(26, 30, 44)))
            using (var brWin = new SolidBrush(AccentRed))
            using (var brMask = new SolidBrush(AccentGreen))
            using (var brDark = new SolidBrush(Color.FromArgb(10, 12, 18)))
            {
                for (int i = 0; i < rows.Length; i++)
                {
                    var r = rows[i];
                    int y = 14 + i * rowH;
                    double max = Math.Max(1.0, Math.Max(r.Item2, r.Item3));
                    int w1 = r.Item2 <= 0 ? 4 : Math.Max(8, (int)((r.Item2 / max) * barAreaW));
                    int w2 = r.Item3 <= 0 ? 4 : Math.Max(8, (int)((r.Item3 / max) * barAreaW));
                    int bx = padX + labelW;

                    g.DrawString(r.Item1, fLbl, brText, padX, y + 8);

                    // Win11 bar (draw label inside if wide enough, otherwise crisp white right next to bar!)
                    g.FillRectangle(brTrack, bx, y, barAreaW, 15);
                    g.FillRectangle(brWin, bx, y, w1, 15);
                    string s1 = "Win11 : " + r.Item4;
                    if (w1 >= 145) g.DrawString(s1, fBar, brDark, bx + 6, y + 1);
                    else g.DrawString(s1, fBar, brText, bx + w1 + 8, y + 1);

                    // MASK 11 bar
                    g.FillRectangle(brTrack, bx, y + 18, barAreaW, 15);
                    g.FillRectangle(brMask, bx, y + 18, w2, 15);
                    string s2 = "MASK 11 : " + r.Item5;
                    if (w2 >= 145) g.DrawString(s2, fBar, brDark, bx + 6, y + 19);
                    else g.DrawString(s2, fBar, brText, bx + w2 + 8, y + 19);

                    // Delta badge
                    string delta = FormatUtils.FormatDeltaPercent(r.Item2, r.Item3);
                    using (var brD = new SolidBrush(r.Item3 <= r.Item2 ? AccentGreen : AccentRed))
                        g.DrawString(delta, fDelta, brD, bx + barAreaW + 14, y + 8);
                }
            }
        }

        private void ExportComparisonHtml()
        {
            if (_compWinReport == null || _compMaskReport == null)
            {
                MessageBox.Show(this, "Charge d'abord les deux rapports (Windows 11 Classique ET MASK 11).", "Comparateur", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            using (var sfd = new SaveFileDialog
            {
                Filter = "Rapport Comparatif HTML (*.html)|*.html",
                FileName = string.Format("Comparatif_MASK11_vs_Win11_{0:yyyy-MM-dd}.html", DateTime.Now)
            })
            {
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    HtmlReportGenerator.GenerateComparisonReport(_compWinReport, _compMaskReport, sfd.FileName);
                    Process.Start(new ProcessStartInfo(sfd.FileName) { UseShellExecute = true });
                }
            }
        }
    }
}
