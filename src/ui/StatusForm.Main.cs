using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

namespace Mando
{
    // ==================== STATUS FORM SHELL, SIDEBAR & ESTADO VIEW ====================
    partial class StatusForm : Form
    {
        private MonitorAppContext Ctx;
        private UiPalette Palette;

        // Chrome & sidebar navigation (resizable matte desktop shell)
        private Panel SidebarPanel;
        private Panel SidebarRightBorder;
        private Label BrandTitleLbl;
        private Panel SidebarStatusDot;
        private Label SidebarStatusLbl;
        private Label SidebarDemoPill;
        private Panel SidebarTopDivider;
        private Panel SidebarBottomHost;
        private Panel SidebarBottomDivider;
        private NavItemButton[] NavItems;
        private FlatButton HideBtn;
        private FlatButton ExitBtn;

        private Panel ContentHostPanel;
        private Panel[] TopTabPanels;
        private int ActiveTopTab = 0;

        // Theme tracking collections
        private List<CardPanel> Cards = new List<CardPanel>();
        private List<CollapsibleSection> CollapsibleSections = new List<CollapsibleSection>();
        private List<Panel> DividerPanels = new List<Panel>();
        private List<Label> HeadingLabels = new List<Label>();
        private List<Label> MutedLabels = new List<Label>();
        private List<Label> BodyLabels = new List<Label>();
        private List<FlatButton> FlatButtons = new List<FlatButton>();
        private List<FlatToggle> FlatToggles = new List<FlatToggle>();
        private List<FlatInputHost> InputHosts = new List<FlatInputHost>();
        private List<Control> InputControls = new List<Control>();
        private List<Panel> InputBorders = new List<Panel>();
        private ToolTip SharedToolTip;

        // View 0: Estado y conexión
        private Label StatusPageTitleLbl;
        private Label StatusPageSubLbl;
        private Panel StatusPageDivider;
        private CardPanel ConnCard;
        private Label ConnCardSubLbl;
        private FlatInputHost UrlHost;
        private TextBox UrlBox;
        private FlatButton CopyBtn;
        private Panel ConnStatusDot;
        private Label StatusLabel;

        private CardPanel SysCard;
        private FlatToggle StartupToggle;
        private bool SuppressStartupEvent = false;
        private FlatToggle AutoUsbToggle;
        private FlatToggle GamepadTouchpadToggle;
        private Label SleepSecLbl;
        private FlatInputHost SleepSecHost;
        private NumericUpDown SleepSecInput;
        private Label SleepSecHintLbl;
        private FlatButton ReapplyUsbBtn;

        private CardPanel ThemeCard;
        private Label ThemeCardSubLbl;
        private FlatButton ThemeSlateBtn;
        private FlatButton ThemeMossBtn;
        private FlatButton ThemeStealthBtn;

        private bool LastConnOk = true;
        private Color StatusDotColor;
        private int LastSyncedDemoEnabled = -1;
        private bool WasMinimized = false;

        private System.Windows.Forms.Timer RefreshTimer;
        private System.Windows.Forms.Timer SleepSaveTimer;
        private System.Windows.Forms.Timer CopyFeedbackTimer;
        private int RefreshInFlight = 0;
        private string PrimaryUrl = "";
        private Rectangle LastNormalBounds = Rectangle.Empty;
        private Size LastNormalClientSize = Size.Empty;

        // Strict 4 font sizes / 2 weights (disposed in Dispose)
        private Font DisplayFont;   // 15pt Bold   (page headers)
        private Font TitleFont;     // 12pt Bold   (section headers & brand)
        private Font BodyFont;      // 9.5pt Reg   (body copy & inputs)
        private Font BodyBoldFont;  // 9.5pt Bold  (strong body / buttons)
        private Font MetaFont;      // 8.5pt Reg   (hints & metadata)
        private Font MetaBoldFont;  // 8.5pt Bold  (badges & compact headers)
        private Font MonoFont;      // 9.5pt Reg   (URLs, hex color, ports)

        public StatusForm(Icon icon, MonitorAppContext ctx)
        {
            Ctx = ctx;
            Palette = UiPalette.FromTheme(Program.CurrentTheme);
            StatusDotColor = Palette.Ok;
            SelectedCityName = AppConfig.WeatherCity;
            SelectedCityLat = AppConfig.WeatherLat;
            SelectedCityLon = AppConfig.WeatherLon;

            InitFonts();
            SharedToolTip = new ToolTip();
            SharedToolTip.AutoPopDelay = 6000;
            SharedToolTip.InitialDelay = 450;
            SharedToolTip.ReshowDelay = 200;

            this.Icon = icon;
            this.Text = "Mando Desktop — Panel de Control";
            this.AutoScaleMode = AutoScaleMode.Dpi;
            int initW = Math.Max(940, AppConfig.WindowWidth);
            int initH = Math.Max(620, AppConfig.WindowHeight);
            this.ClientSize = new Size(initW, initH);
            this.MinimumSize = new Size(940, 640);
            this.FormBorderStyle = FormBorderStyle.Sizable;
            this.MaximizeBox = true;
            if (AppConfig.WindowX >= -2000 && AppConfig.WindowY >= -2000 && IsLocationOnAnyScreen(AppConfig.WindowX, AppConfig.WindowY, initW, initH))
            {
                this.StartPosition = FormStartPosition.Manual;
                this.Location = new Point(AppConfig.WindowX, AppConfig.WindowY);
            }
            else
            {
                this.StartPosition = FormStartPosition.CenterScreen;
            }
            this.KeyPreview = true;
            this.BackColor = Palette.Bg;
            this.ForeColor = Palette.Text;
            this.Font = BodyFont;
            this.DoubleBuffered = true;

            BuildShellLayout();
            BuildViewStatus(TopTabPanels[0]);
            BuildViewDeckAndRules(TopTabPanels[1]);
            BuildViewWeatherAndFootball(TopTabPanels[2]);
            BuildViewHwAlerts(TopTabPanels[3]);
            BuildTabDemo(TopTabPanels[4]);
            BuildVoiceTab(TopTabPanels[5]);
            BuildDisplayTab(TopTabPanels[6]);
            BuildAgentsTab(TopTabPanels[7]);

            LoadButtonsFromConfig();
            LoadRulesFromConfig();
            LoadTeamsUi();
            LoadHwAlertsUi();
            LoadVoiceUi();
            LoadDisplayUi();
            LoadAgentsUi();

            SelectTopTab((AppConfig.LastActiveTab >= 0 && AppConfig.LastActiveTab <= 7) ? AppConfig.LastActiveTab : 0);
            ApplyFormTheme(Program.CurrentTheme);
            SyncDemoUi();
            SyncNavDirtyDots();

            LastNormalBounds = this.Bounds;
            LastNormalClientSize = this.ClientSize;
            this.Move += delegate
            {
                if (this.WindowState == FormWindowState.Normal && this.Visible)
                {
                    LastNormalBounds = this.Bounds;
                    LastNormalClientSize = this.ClientSize;
                }
            };
            this.ResizeEnd += delegate
            {
                if (this.WindowState == FormWindowState.Normal && this.Visible)
                {
                    LastNormalBounds = this.Bounds;
                    LastNormalClientSize = this.ClientSize;
                }
            };

            RefreshTimer = new System.Windows.Forms.Timer();
            RefreshTimer.Interval = 2000;
            RefreshTimer.Tick += delegate
            {
                if (!IsUiActiveForPolling())
                {
                    RefreshTimer.Stop();
                    return;
                }
                RefreshInfo();
                SyncDemoUi();
            };

            this.Load += delegate
            {
                if (AppConfig.WindowMaximized)
                {
                    this.WindowState = FormWindowState.Maximized;
                }
                RefreshInfo();
            };

            this.FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                SaveWindowPrefsIfChanged();
                if (!Program.AllowExit && e.CloseReason == CloseReason.UserClosing)
                {
                    if (!ConfirmHideWithUnsavedCheck())
                    {
                        e.Cancel = true;
                        return;
                    }
                    e.Cancel = true;
                    this.Hide();
                }
            };
        }

        private static bool IsLocationOnAnyScreen(int x, int y, int w, int h)
        {
            Rectangle probe = new Rectangle(x, y, Math.Max(120, Math.Min(w, 400)), Math.Max(80, Math.Min(h, 240)));
            Screen[] screens = Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
            {
                if (screens[i].WorkingArea.IntersectsWith(probe)) return true;
            }
            return false;
        }

        private void SaveWindowPrefsIfChanged()
        {
            try
            {
                if (this.IsDisposed || this.Disposing) return;
                bool isMax = (this.WindowState == FormWindowState.Maximized);
                Rectangle norm = (this.WindowState == FormWindowState.Normal) ? this.Bounds : LastNormalBounds;
                Size normClient = (this.WindowState == FormWindowState.Normal) ? this.ClientSize : LastNormalClientSize;
                int saveX = (norm.Width > 0 && norm.Height > 0) ? norm.X : AppConfig.WindowX;
                int saveY = (norm.Width > 0 && norm.Height > 0) ? norm.Y : AppConfig.WindowY;
                int saveW = (normClient.Width > 0) ? Math.Max(940, normClient.Width) : AppConfig.WindowWidth;
                int saveH = (normClient.Height > 0) ? Math.Max(620, normClient.Height) : AppConfig.WindowHeight;
                int saveTab = (ActiveTopTab >= 0 && ActiveTopTab <= 7) ? ActiveTopTab : 0;

                bool changed =
                    AppConfig.WindowX != saveX ||
                    AppConfig.WindowY != saveY ||
                    AppConfig.WindowWidth != saveW ||
                    AppConfig.WindowHeight != saveH ||
                    AppConfig.WindowMaximized != isMax ||
                    AppConfig.LastActiveTab != saveTab;

                if (!changed) return;
                AppConfig.WindowX = saveX;
                AppConfig.WindowY = saveY;
                AppConfig.WindowWidth = saveW;
                AppConfig.WindowHeight = saveH;
                AppConfig.WindowMaximized = isMax;
                AppConfig.LastActiveTab = saveTab;
                AppConfig.Save(Program.BaseDir);
            }
            catch { }
        }

        private void HideToTray()
        {
            if (ConfirmHideWithUnsavedCheck())
            {
                SaveWindowPrefsIfChanged();
                this.Hide();
            }
        }

        private bool IsUiActiveForPolling()
        {
            return !this.IsDisposed && !this.Disposing && this.Visible && this.WindowState != FormWindowState.Minimized;
        }

        private void SyncAllLiveTimersState(bool refreshNow)
        {
            bool active = IsUiActiveForPolling();
            if (RefreshTimer != null)
            {
                if (active && !RefreshTimer.Enabled) RefreshTimer.Start();
                else if (!active && RefreshTimer.Enabled) RefreshTimer.Stop();
            }
            if (active && refreshNow)
            {
                RefreshInfo();
                SyncDemoUi();
                if (ActiveTopTab == 6) RefreshDisplayLiveStatus();
                if (ActiveTopTab == 7) RefreshAgentsLiveStatus();
            }
            SyncDisplayLiveTimerState();
            SyncAgentsLiveTimerState();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (this.IsDisposed || this.Disposing) return;
            SyncAllLiveTimersState(this.Visible && this.WindowState != FormWindowState.Minimized);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (this.IsDisposed || this.Disposing) return;
            bool isMin = (this.WindowState == FormWindowState.Minimized);
            if (isMin != WasMinimized)
            {
                WasMinimized = isMin;
                SyncAllLiveTimersState(!isMin);
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { ThemeHelper.ApplyDarkTitleBar(this.Handle); } catch { }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.D1) || keyData == (Keys.Control | Keys.NumPad1))
            {
                SelectTopTab(0);
                return true;
            }
            if (keyData == (Keys.Control | Keys.D2) || keyData == (Keys.Control | Keys.NumPad2))
            {
                SelectTopTab(1);
                return true;
            }
            if (keyData == (Keys.Control | Keys.D3) || keyData == (Keys.Control | Keys.NumPad3))
            {
                SelectTopTab(2);
                return true;
            }
            if (keyData == (Keys.Control | Keys.D4) || keyData == (Keys.Control | Keys.NumPad4))
            {
                SelectTopTab(3);
                return true;
            }
            if (keyData == (Keys.Control | Keys.D5) || keyData == (Keys.Control | Keys.NumPad5))
            {
                SelectTopTab(4);
                return true;
            }
            if (keyData == (Keys.Control | Keys.D6) || keyData == (Keys.Control | Keys.NumPad6))
            {
                SelectTopTab(5);
                return true;
            }
            if (keyData == (Keys.Control | Keys.D7) || keyData == (Keys.Control | Keys.NumPad7))
            {
                SelectTopTab(6);
                return true;
            }
            if (keyData == (Keys.Control | Keys.D8) || keyData == (Keys.Control | Keys.NumPad8))
            {
                SelectTopTab(7);
                return true;
            }
            if (keyData == (Keys.Control | Keys.S))
            {
                SaveActiveDirtyView();
                return true;
            }
            if (keyData == Keys.Escape)
            {
                HideToTray();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private bool ConfirmHideWithUnsavedCheck()
        {
            if (!HasUnsavedChanges()) return true;
            DialogResult res = MessageBox.Show(
                this,
                "Tenés cambios sin guardar.\n\n" +
                "• Sí: Guardar todos los cambios y ocultar\n" +
                "• No: Descartar cambios y ocultar\n" +
                "• Cancelar: Seguir editando",
                "Cambios sin guardar",
                MessageBoxButtons.YesNoCancel,
                MessageBoxIcon.Warning
            );
            if (res == DialogResult.Cancel) return false;
            if (res == DialogResult.Yes)
            {
                return SaveAllDirtyViews();
            }
            DiscardAllDirtyViews();
            return true;
        }

        private void InitFonts()
        {
            DisplayFont = new Font("Segoe UI", 15.0f, FontStyle.Bold);
            TitleFont = new Font("Segoe UI", 12.0f, FontStyle.Bold);
            BodyFont = new Font("Segoe UI", 9.5f, FontStyle.Regular);
            BodyBoldFont = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            MetaFont = new Font("Segoe UI", 8.5f, FontStyle.Regular);
            MetaBoldFont = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            MonoFont = new Font("Consolas", 9.5f, FontStyle.Regular);
        }

        private static void DisposeFont(ref Font f)
        {
            if (f != null)
            {
                try { f.Dispose(); } catch { }
                f = null;
            }
        }

        public void StopTimersForShutdown()
        {
            SaveWindowPrefsIfChanged();
            if (RefreshTimer != null)
            {
                try { RefreshTimer.Stop(); } catch { }
            }
            if (SleepSaveTimer != null)
            {
                bool pendingSave = SleepSaveTimer.Enabled;
                try { SleepSaveTimer.Stop(); } catch { }
                if (pendingSave)
                {
                    try { AppConfig.Save(Program.BaseDir); } catch { }
                }
            }
            if (CopyFeedbackTimer != null)
            {
                try { CopyFeedbackTimer.Stop(); } catch { }
            }
            if (IconRefreshTimer != null)
            {
                try { IconRefreshTimer.Stop(); } catch { }
            }
            StopDisplayTimersForShutdown();
            StopAgentsTimersForShutdown();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                StopTimersForShutdown();
                if (RefreshTimer != null)
                {
                    try { RefreshTimer.Dispose(); } catch { }
                    RefreshTimer = null;
                }
                if (SleepSaveTimer != null)
                {
                    try { SleepSaveTimer.Dispose(); } catch { }
                    SleepSaveTimer = null;
                }
                if (CopyFeedbackTimer != null)
                {
                    try { CopyFeedbackTimer.Dispose(); } catch { }
                    CopyFeedbackTimer = null;
                }
                if (IconRefreshTimer != null)
                {
                    try { IconRefreshTimer.Dispose(); } catch { }
                    IconRefreshTimer = null;
                }
                DisposeDisplayTimers();
                DisposeAgentsTimers();
                if (SharedToolTip != null)
                {
                    try { SharedToolTip.Dispose(); } catch { }
                    SharedToolTip = null;
                }
            }
            base.Dispose(disposing);
            if (disposing)
            {
                DisposeFont(ref DisplayFont);
                DisposeFont(ref TitleFont);
                DisposeFont(ref BodyFont);
                DisposeFont(ref BodyBoldFont);
                DisposeFont(ref MetaFont);
                DisposeFont(ref MetaBoldFont);
                DisposeFont(ref MonoFont);
            }
        }

        // ==================== SHELL: SIDEBAR + CONTENT HOST ====================
        private void BuildShellLayout()
        {
            // Right content host (AutoScroll disabled here so individual tab pages manage overflow cleanly)
            ContentHostPanel = new Panel();
            ContentHostPanel.Dock = DockStyle.Fill;
            ContentHostPanel.BackColor = Palette.Bg;
            ContentHostPanel.AutoScroll = false;
            this.Controls.Add(ContentHostPanel);

            // Left sidebar
            SidebarPanel = new Panel();
            SidebarPanel.Dock = DockStyle.Left;
            SidebarPanel.Width = 196;
            SidebarPanel.BackColor = Palette.Card;
            this.Controls.Add(SidebarPanel);

            SidebarRightBorder = new Panel();
            SidebarRightBorder.Dock = DockStyle.Right;
            SidebarRightBorder.Width = 1;
            SidebarRightBorder.BackColor = Palette.Border;
            SidebarPanel.Controls.Add(SidebarRightBorder);
            DividerPanels.Add(SidebarRightBorder);

            // Brand header block (compact so all 8 nav items fit comfortably at minimum height)
            BrandTitleLbl = new Label();
            BrandTitleLbl.Text = "Mando Desktop";
            BrandTitleLbl.Font = TitleFont;
            BrandTitleLbl.Location = new Point(14, 10);
            BrandTitleLbl.AutoSize = true;
            SidebarPanel.Controls.Add(BrandTitleLbl);

            SidebarStatusDot = new Panel();
            SidebarStatusDot.Location = new Point(16, 44);
            SidebarStatusDot.Size = new Size(8, 8);
            SidebarStatusDot.Paint += delegate(object sender, PaintEventArgs e)
            {
                PaintStatusDot(e.Graphics, SidebarStatusDot.ClientRectangle, StatusDotColor);
            };
            SidebarPanel.Controls.Add(SidebarStatusDot);

            SidebarStatusLbl = new Label();
            SidebarStatusLbl.Text = "Solo USB · :" + Program.Port;
            SidebarStatusLbl.Font = MetaFont;
            SidebarStatusLbl.Location = new Point(30, 40);
            SidebarStatusLbl.Size = new Size(152, 16);
            SidebarPanel.Controls.Add(SidebarStatusLbl);
            MutedLabels.Add(SidebarStatusLbl);

            SidebarDemoPill = new Label();
            SidebarDemoPill.Text = "DEMO ACTIVO";
            SidebarDemoPill.Font = MetaBoldFont;
            SidebarDemoPill.TextAlign = ContentAlignment.MiddleCenter;
            SidebarDemoPill.Location = new Point(14, 59);
            SidebarDemoPill.Size = new Size(98, 18);
            SidebarDemoPill.Visible = false;
            SidebarPanel.Controls.Add(SidebarDemoPill);

            SidebarTopDivider = new Panel();
            SidebarTopDivider.Location = new Point(12, 82);
            SidebarTopDivider.Size = new Size(171, 1);
            SidebarPanel.Controls.Add(SidebarTopDivider);
            DividerPanels.Add(SidebarTopDivider);

            // 8 navigation items (34px tall, 4px gap -> 8*38 = 304px total)
            string[] labels = new string[] { "Estado", "Botonera", "Clima y Fútbol", "Alertas HW", "Simulador Demo", "Voz", "Brillo PC", "Agentes IA" };
            string[] icons = new string[] { "status", "deck", "weather", "alerts", "demo", "voice", "display", "agents" };
            NavItems = new NavItemButton[8];
            TopTabPanels = new Panel[8];

            int navY = 90;
            for (int i = 0; i < 8; i++)
            {
                int idx = i;
                NavItemButton item = new NavItemButton();
                item.LabelText = labels[i];
                item.IconKey = icons[i];
                item.Font = BodyFont;
                item.Location = new Point(12, navY);
                item.Size = new Size(171, 34);
                item.ItemClick += delegate { SelectTopTab(idx); };
                SidebarPanel.Controls.Add(item);
                NavItems[i] = item;
                navY += 38; // 34 + 4 gap

                Panel page = new Panel();
                page.Dock = DockStyle.Fill;
                page.AutoScroll = true;
                page.AutoScrollMargin = new Size(0, 0);
                page.Visible = false;
                page.BackColor = Palette.Bg;
                ContentHostPanel.Controls.Add(page);
                TopTabPanels[i] = page;
            }

            // Bottom pinned footer actions inside sidebar
            SidebarBottomHost = new Panel();
            SidebarBottomHost.Dock = DockStyle.Bottom;
            SidebarBottomHost.Height = 86;
            SidebarPanel.Controls.Add(SidebarBottomHost);

            SidebarBottomDivider = new Panel();
            SidebarBottomDivider.Location = new Point(12, 0);
            SidebarBottomDivider.Size = new Size(171, 1);
            SidebarBottomHost.Controls.Add(SidebarBottomDivider);
            DividerPanels.Add(SidebarBottomDivider);

            HideBtn = MakeFlatButton(SidebarBottomHost, "Ocultar a bandeja", 12, 10, 171, 32, "ghost");
            HideBtn.Click += delegate { HideToTray(); };

            ExitBtn = MakeFlatButton(SidebarBottomHost, "Cerrar app", 12, 46, 171, 32, "danger");
            ExitBtn.Click += delegate { Ctx.ExitApp(); };
        }

        private static void PaintStatusDot(Graphics g, Rectangle rect, Color color)
        {
            SmoothingMode prev = g.SmoothingMode;
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush br = new SolidBrush(color))
                {
                    g.FillEllipse(br, 0, 0, rect.Width - 1, rect.Height - 1);
                }
            }
            finally
            {
                g.SmoothingMode = prev;
            }
        }

        private void SelectTopTab(int index)
        {
            if (index < 0 || index >= TopTabPanels.Length) return;
            ActiveTopTab = index;
            for (int i = 0; i < TopTabPanels.Length; i++)
            {
                TopTabPanels[i].Visible = (i == index);
            }
            UpdateNavColors();
            if (index == 6) RefreshDisplayLiveStatus();
            if (index == 7) RefreshAgentsLiveStatus();
            SyncDisplayLiveTimerState();
            SyncAgentsLiveTimerState();
        }

        private void SyncNavDirtyDots()
        {
            if (NavItems == null || NavItems.Length < 8) return;
            NavItems[1].Dirty = DeckDirty;
            NavItems[2].Dirty = WeatherFootballDirty;
            NavItems[3].Dirty = HwAlertsDirty;
            NavItems[5].Dirty = VoiceDirty;
        }

        private void UpdateNavColors()
        {
            if (SidebarPanel != null)
            {
                SidebarPanel.BackColor = Palette.Card;
            }
            if (SidebarBottomHost != null)
            {
                SidebarBottomHost.BackColor = Palette.Card;
            }
            if (ContentHostPanel != null)
            {
                ContentHostPanel.BackColor = Palette.Bg;
            }
            if (NavItems != null)
            {
                for (int i = 0; i < NavItems.Length; i++)
                {
                    NavItems[i].Active = (i == ActiveTopTab);
                    NavItems[i].ApplyPalette(Palette);
                    NavItems[i].Invalidate();
                }
            }
            if (TopTabPanels != null)
            {
                for (int i = 0; i < TopTabPanels.Length; i++)
                {
                    if (TopTabPanels[i] != null) TopTabPanels[i].BackColor = Palette.Bg;
                }
            }
        }

        // ==================== SHARED CONTROL BUILDERS ====================
        private FlatButton MakeFlatButton(Control parent, string text, int x, int y, int w, int h, string variant)
        {
            FlatButton btn = new FlatButton();
            btn.Text = text;
            btn.Variant = variant;
            btn.Font = (variant == "primary" || variant == "segmented-active") ? BodyBoldFont : BodyFont;
            btn.Location = new Point(x, y);
            btn.Size = new Size(w, h);
            btn.ApplyPalette(Palette);
            parent.Controls.Add(btn);
            FlatButtons.Add(btn);
            return btn;
        }

        private FlatToggle MakeFlatToggle(Control parent, string label, int x, int y, int w, int h)
        {
            FlatToggle t = new FlatToggle();
            t.LabelText = label;
            t.Font = BodyFont;
            t.Location = new Point(x, y);
            t.Size = new Size(w, h);
            t.ApplyPalette(Palette);
            parent.Controls.Add(t);
            FlatToggles.Add(t);
            return t;
        }

        private FlatInputHost MakeInputHost(Control parent, Control inner, int x, int y, int w, int h)
        {
            FlatInputHost host = new FlatInputHost();
            host.Location = new Point(x, y);
            host.Size = new Size(w, h);
            host.ApplyPalette(Palette);
            if (inner != null)
            {
                inner.BackColor = Palette.Input;
                inner.ForeColor = Palette.Text;
                if (inner.Parent == null)
                {
                    inner.Dock = DockStyle.Fill;
                    host.Controls.Add(inner);
                }
                if (!InputControls.Contains(inner)) InputControls.Add(inner);
            }
            host.BindInput(inner);
            parent.Controls.Add(host);
            InputHosts.Add(host);
            return host;
        }

        private CollapsibleSection MakeCollapsibleSection(Control parent, string title, string summary, int bodyHeight, bool expanded)
        {
            CollapsibleSection sec = new CollapsibleSection();
            sec.Title = title;
            sec.SummaryText = summary ?? "";
            sec.HeaderHeight = 38;
            sec.BodyHeight = bodyHeight;
            sec.SetFonts(BodyBoldFont, MetaFont);
            sec.ApplyPalette(Palette);
            sec.SetExpandedSilent(expanded);
            parent.Controls.Add(sec);
            CollapsibleSections.Add(sec);
            return sec;
        }

        private static void SyncTabScrollReset(Panel tab, int contentH)
        {
            if (tab == null || tab.IsDisposed) return;
            if (contentH <= tab.ClientSize.Height && (tab.AutoScrollPosition.X != 0 || tab.AutoScrollPosition.Y != 0))
            {
                tab.AutoScrollPosition = new Point(0, 0);
            }
            tab.PerformLayout();
            if (contentH <= tab.ClientSize.Height && (tab.VerticalScroll.Visible || tab.HorizontalScroll.Visible))
            {
                tab.AutoScroll = false;
                tab.AutoScroll = true;
            }
        }

        private CardPanel MakeCard(Control parent, int x, int y, int w, int h, string heading, bool accentBorder)
        {
            CardPanel card = new CardPanel();
            card.Location = new Point(x, y);
            card.Size = new Size(w, h);
            card.BorderThickness = accentBorder ? 2 : 1;
            parent.Controls.Add(card);
            Cards.Add(card);

            if (!string.IsNullOrEmpty(heading))
            {
                Label hdr = new Label();
                hdr.Text = heading;
                hdr.Font = TitleFont;
                hdr.Location = new Point(20, 10);
                hdr.AutoSize = true;
                card.Controls.Add(hdr);
                HeadingLabels.Add(hdr);
            }
            return card;
        }

        private Label MakeMutedLabel(Control parent, string text, int x, int y, int w, int h)
        {
            Label lbl = new Label();
            lbl.Text = text;
            lbl.Font = MetaFont;
            lbl.Location = new Point(x, y);
            if (w > 0 && h > 0) lbl.Size = new Size(w, h);
            else lbl.AutoSize = true;
            parent.Controls.Add(lbl);
            MutedLabels.Add(lbl);
            return lbl;
        }

        private Label MakeBodyLabel(Control parent, string text, int x, int y)
        {
            Label lbl = new Label();
            lbl.Text = text;
            lbl.Font = BodyFont;
            lbl.Location = new Point(x, y);
            lbl.AutoSize = true;
            parent.Controls.Add(lbl);
            BodyLabels.Add(lbl);
            return lbl;
        }

        private void AttachDarkCombo(ComboBox cb)
        {
            cb.DrawMode = DrawMode.OwnerDrawFixed;
            cb.ItemHeight = 22;
            cb.FlatStyle = FlatStyle.Flat;
            cb.Font = BodyFont;
            cb.DrawItem += delegate(object sender, DrawItemEventArgs e)
            {
                if (e.Index < 0)
                {
                    using (SolidBrush emptyBr = new SolidBrush(Palette.Input))
                    {
                        e.Graphics.FillRectangle(emptyBr, e.Bounds);
                    }
                    return;
                }
                bool selected = cb.Enabled && ((e.State & DrawItemState.Selected) == DrawItemState.Selected);
                Color bg = selected ? Palette.Elevated : Palette.Input;
                Color fg = !cb.Enabled ? Palette.TextDisabled : (selected ? Palette.Accent : Palette.Text);
                using (SolidBrush br = new SolidBrush(bg))
                {
                    e.Graphics.FillRectangle(br, e.Bounds);
                }
                object item = cb.Items[e.Index];
                string txt = item != null ? item.ToString() : "";
                TextRenderer.DrawText(
                    e.Graphics,
                    txt,
                    cb.Font,
                    new Rectangle(e.Bounds.X + 6, e.Bounds.Y, e.Bounds.Width - 10, e.Bounds.Height),
                    fg,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis
                );
            };
            InputControls.Add(cb);
        }

        // ==================== VIEW 0: ESTADO Y CONEXIÓN ====================
        private void BuildViewStatus(Panel tab)
        {
            StatusPageTitleLbl = new Label();
            StatusPageTitleLbl.Text = "Estado y conexión";
            StatusPageTitleLbl.Font = DisplayFont;
            StatusPageTitleLbl.Location = new Point(20, 8);
            StatusPageTitleLbl.AutoSize = true;
            tab.Controls.Add(StatusPageTitleLbl);
            BodyLabels.Add(StatusPageTitleLbl);

            StatusPageSubLbl = MakeMutedLabel(
                tab,
                "Conexión exclusiva por cable USB vía ADB, inicio automático y apariencia.",
                20, 42, 680, 18
            );
            StatusPageSubLbl.Font = MetaFont;

            StatusPageDivider = new Panel();
            StatusPageDivider.Location = new Point(20, 63);
            StatusPageDivider.Size = new Size(720, 1);
            tab.Controls.Add(StatusPageDivider);
            DividerPanels.Add(StatusPageDivider);

            // Connection card (URL + Copy + Reconnect USB ADB on a single action row)
            PrimaryUrl = "http://127.0.0.1:" + Program.Port;
            ConnCard = MakeCard(tab, 20, 74, 720, 126, "Conexión USB (solo local)", false);
            ConnCardSubLbl = MakeMutedLabel(
                ConnCard,
                "Túnel exclusivo por cable USB vía ADB reverse (loopback local 127.0.0.1).",
                20, 39, 680, 16
            );

            UrlBox = new TextBox();
            UrlBox.ReadOnly = true;
            UrlBox.BorderStyle = BorderStyle.None;
            UrlBox.Font = MonoFont;
            UrlBox.Text = PrimaryUrl;
            UrlHost = MakeInputHost(ConnCard, UrlBox, 20, 60, 360, 32);
            UrlHost.Padding = new Padding(10, 7, 10, 5);

            CopyBtn = MakeFlatButton(ConnCard, "Copiar URL USB", 390, 60, 136, 32, "primary");
            CopyFeedbackTimer = new System.Windows.Forms.Timer();
            CopyFeedbackTimer.Interval = 1500;
            CopyFeedbackTimer.Tick += delegate
            {
                if (CopyFeedbackTimer != null) CopyFeedbackTimer.Stop();
                if (CopyBtn != null && !CopyBtn.IsDisposed) CopyBtn.Text = "Copiar URL USB";
            };
            CopyBtn.Click += delegate
            {
                try
                {
                    if (!string.IsNullOrEmpty(PrimaryUrl))
                    {
                        Clipboard.SetText(PrimaryUrl);
                        CopyBtn.Text = "¡Copiada!";
                        if (CopyFeedbackTimer != null)
                        {
                            CopyFeedbackTimer.Stop();
                            CopyFeedbackTimer.Start();
                        }
                    }
                }
                catch { }
            };

            ReapplyUsbBtn = MakeFlatButton(ConnCard, "Reconectar USB ADB", 534, 60, 166, 32, "secondary");
            ReapplyUsbBtn.Enabled = AppConfig.AutoUsbAdb;
            ReapplyUsbBtn.Click += delegate
            {
                UsbPhoneWatcher.ForceReapplyNow();
                RefreshInfo();
            };

            ConnStatusDot = new Panel();
            ConnStatusDot.Location = new Point(20, 104);
            ConnStatusDot.Size = new Size(8, 8);
            ConnStatusDot.Paint += delegate(object sender, PaintEventArgs e)
            {
                PaintStatusDot(e.Graphics, ConnStatusDot.ClientRectangle, StatusDotColor);
            };
            ConnCard.Controls.Add(ConnStatusDot);

            StatusLabel = new Label();
            StatusLabel.Text = "Iniciando...";
            StatusLabel.Font = MetaFont;
            StatusLabel.Location = new Point(34, 100);
            StatusLabel.Size = new Size(666, 18);
            ConnCard.Controls.Add(StatusLabel);
            MutedLabels.Add(StatusLabel);

            // System card
            SysCard = MakeCard(tab, 20, 212, 720, 176, "Sistema y comportamiento", false);

            StartupToggle = MakeFlatToggle(SysCard, "Iniciar con Windows (minimizado en iconos ocultos)", 20, 44, 660, 26);
            StartupToggle.SetCheckedSilent(Program.IsStartupEnabled());
            StartupToggle.CheckedChanged += delegate
            {
                if (SuppressStartupEvent) return;
                Program.SetStartupEnabled(StartupToggle.Checked);
                if (Ctx != null) Ctx.SyncStartupMenu();
            };

            AutoUsbToggle = MakeFlatToggle(SysCard, "Auto-conectar celular por USB vía ADB (túnel local + encender pantalla)", 20, 72, 660, 26);
            AutoUsbToggle.SetCheckedSilent(AppConfig.AutoUsbAdb);
            AutoUsbToggle.CheckedChanged += delegate
            {
                AppConfig.AutoUsbAdb = AutoUsbToggle.Checked;
                if (ReapplyUsbBtn != null) ReapplyUsbBtn.Enabled = AutoUsbToggle.Checked;
                AppConfig.Save(Program.BaseDir);
                if (AutoUsbToggle.Checked) UsbPhoneWatcher.ForceReapplyNow();
                RefreshInfo();
            };

            GamepadTouchpadToggle = MakeFlatToggle(SysCard, "Cambiar pantallas deslizando el touchpad del joystick (PlayStation)", 20, 102, 660, 26);
            GamepadTouchpadToggle.SetCheckedSilent(AppConfig.GamepadTouchpadNavEnabled);
            GamepadTouchpadToggle.CheckedChanged += delegate
            {
                AppConfig.GamepadTouchpadNavEnabled = GamepadTouchpadToggle.Checked;
                AppConfig.Save(Program.BaseDir);
            };

            SleepSecLbl = MakeBodyLabel(SysCard, "Apagar pantalla al desconectar USB (seg):", 20, 138);

            SleepSecInput = new NumericUpDown();
            SleepSecInput.Minimum = 5;
            SleepSecInput.Maximum = 300;
            SleepSecInput.Value = Math.Max(5, Math.Min(300, AppConfig.DisconnectSleepSeconds));
            SleepSecInput.BorderStyle = BorderStyle.None;
            SleepSecInput.Font = BodyFont;
            SleepSaveTimer = new System.Windows.Forms.Timer();
            SleepSaveTimer.Interval = 400;
            SleepSaveTimer.Tick += delegate
            {
                if (SleepSaveTimer != null) SleepSaveTimer.Stop();
                AppConfig.Save(Program.BaseDir);
            };
            SleepSecInput.ValueChanged += delegate
            {
                AppConfig.DisconnectSleepSeconds = (int)SleepSecInput.Value;
                if (SleepSaveTimer != null)
                {
                    SleepSaveTimer.Stop();
                    SleepSaveTimer.Start();
                }
            };
            SleepSecHost = MakeInputHost(SysCard, SleepSecInput, 294, 134, 88, 28);

            SleepSecHintLbl = MakeMutedLabel(SysCard, "Rango: 5–300 segundos de espera antes de standby.", 394, 140, 300, 16);

            // Theme card
            ThemeCard = MakeCard(tab, 20, 398, 720, 108, "Apariencia — Tema", false);
            ThemeCardSubLbl = MakeMutedLabel(
                ThemeCard,
                "Cambia paleta y formas en la PC y el celular al instante.",
                20, 38, 680, 16
            );

            ThemeSlateBtn = MakeFlatButton(ThemeCard, "Matte Slate · Técnico", 20, 60, 220, 34, "primary");
            ThemeSlateBtn.Click += delegate { SelectAppTheme("slate"); };

            ThemeMossBtn = MakeFlatButton(ThemeCard, "Moss Carbon · Verde", 250, 60, 220, 34, "secondary");
            ThemeMossBtn.Click += delegate { SelectAppTheme("moss"); };

            ThemeStealthBtn = MakeFlatButton(ThemeCard, "Midnight Stealth · Noche", 480, 60, 220, 34, "secondary");
            ThemeStealthBtn.Click += delegate { SelectAppTheme("stealth"); };

            tab.Resize += delegate { LayoutStatusView(tab); };
            LayoutStatusView(tab);
        }

        private void LayoutStatusView(Panel tab)
        {
            if (ConnCard == null || SysCard == null) return;
            int pad = 20;
            int sx = tab.AutoScrollPosition.X;
            int sy = tab.AutoScrollPosition.Y;
            int contentW = Math.Max(640, Math.Min(860, tab.ClientSize.Width - pad * 2));
            tab.SuspendLayout();
            try
            {
                StatusPageTitleLbl.Location = new Point(pad + sx, 8 + sy);
                int subY = Math.Max(42, 8 + StatusPageTitleLbl.PreferredHeight + 1);
                StatusPageSubLbl.SetBounds(pad + sx, subY + sy, contentW, 18);
                int divY = subY + 21;
                StatusPageDivider.SetBounds(pad + sx, divY + sy, contentW, 1);

                int innerW = contentW - 40;
                int connY = divY + 11;
                ConnCard.SetBounds(pad + sx, connY + sy, contentW, 126);
                ConnCardSubLbl.SetBounds(20, 39, innerW, 16);
                int copyW = 136;
                int usbW = 162;
                int gap = 8;
                int urlW = Math.Max(180, innerW - copyW - usbW - gap * 2);
                UrlHost.SetBounds(20, 60, urlW, 32);
                CopyBtn.SetBounds(20 + urlW + gap, 60, copyW, 32);
                ReapplyUsbBtn.SetBounds(20 + urlW + gap + copyW + gap, 60, usbW, 32);
                StatusLabel.SetBounds(34, 100, innerW - 14, 18);

                int sysY = connY + 126 + 12;
                SysCard.SetBounds(pad + sx, sysY + sy, contentW, 176);
                StartupToggle.SetBounds(20, 44, innerW, 26);
                AutoUsbToggle.SetBounds(20, 74, innerW, 26);
                if (GamepadTouchpadToggle != null) GamepadTouchpadToggle.SetBounds(20, 104, innerW, 26);
                SleepSecLbl.Location = new Point(20, 141);
                SleepSecHost.SetBounds(294, 136, 88, 28);
                if (SleepSecHintLbl != null)
                {
                    int hintX = 392;
                    SleepSecHintLbl.SetBounds(hintX, 142, Math.Max(120, 20 + innerW - hintX), 16);
                }

                int themeY = sysY + 176 + 12;
                if (ThemeCard != null)
                {
                    ThemeCard.SetBounds(pad + sx, themeY + sy, contentW, 108);
                    ThemeCardSubLbl.SetBounds(20, 39, innerW, 16);
                    int tGap = 10;
                    int tBtnW = Math.Max(140, (innerW - tGap * 2) / 3);
                    ThemeSlateBtn.SetBounds(20, 60, tBtnW, 34);
                    ThemeMossBtn.SetBounds(20 + tBtnW + tGap, 60, tBtnW, 34);
                    ThemeStealthBtn.SetBounds(20 + (tBtnW + tGap) * 2, 60, innerW - (tBtnW + tGap) * 2, 34);
                }
            }
            finally
            {
                tab.ResumeLayout(true);
            }
            SyncTabScrollReset(tab, (ThemeCard != null ? ThemeCard.Bottom : 510) + 12);
        }

        public void SelectAppTheme(string themeId)
        {
            Program.SetTheme(themeId);
            ApplyFormTheme(Program.CurrentTheme);
        }

        // ==================== LIVE DYNAMIC THEME ====================
        public void ApplyFormTheme(string themeId)
        {
            this.SuspendLayout();
            try
            {
                Palette = UiPalette.FromTheme(themeId);
                StatusDotColor = LastConnOk ? Palette.Ok : Palette.DangerText;

                this.BackColor = Palette.Bg;
                this.ForeColor = Palette.Text;

                if (BrandTitleLbl != null) BrandTitleLbl.ForeColor = Palette.Text;
                if (SidebarDemoPill != null)
                {
                    SidebarDemoPill.BackColor = Palette.AccentDim;
                    SidebarDemoPill.ForeColor = Palette.Accent;
                }

                UpdateNavColors();

                for (int i = 0; i < DividerPanels.Count; i++)
                {
                    DividerPanels[i].BackColor = Palette.Border;
                }
                for (int i = 0; i < Cards.Count; i++)
                {
                    Cards[i].BackColor = Palette.Card;
                    Cards[i].FillColor = Palette.Card;
                    Cards[i].BorderColor = Cards[i].BorderThickness > 1 ? Palette.BorderStrong : Palette.Border;
                    Cards[i].CornerRadius = Palette.CardRadius;
                }
                for (int i = 0; i < CollapsibleSections.Count; i++)
                {
                    CollapsibleSections[i].ApplyPalette(Palette);
                }
                for (int i = 0; i < HeadingLabels.Count; i++)
                {
                    HeadingLabels[i].ForeColor = Palette.Text;
                }
                for (int i = 0; i < MutedLabels.Count; i++)
                {
                    MutedLabels[i].ForeColor = Palette.Muted;
                }
                for (int i = 0; i < BodyLabels.Count; i++)
                {
                    BodyLabels[i].ForeColor = Palette.Text;
                }
                if (ThemeSlateBtn != null) ThemeSlateBtn.Variant = (Palette.Id == "slate") ? "primary" : "secondary";
                if (ThemeMossBtn != null) ThemeMossBtn.Variant = (Palette.Id == "moss") ? "primary" : "secondary";
                if (ThemeStealthBtn != null) ThemeStealthBtn.Variant = (Palette.Id == "stealth") ? "primary" : "secondary";
                for (int i = 0; i < FlatButtons.Count; i++)
                {
                    FlatButtons[i].ApplyPalette(Palette);
                }
                for (int i = 0; i < FlatToggles.Count; i++)
                {
                    FlatToggles[i].ApplyPalette(Palette);
                }
                for (int i = 0; i < InputHosts.Count; i++)
                {
                    InputHosts[i].ApplyPalette(Palette);
                }
                for (int i = 0; i < InputControls.Count; i++)
                {
                    Control ctrl = InputControls[i];
                    DarkComboBox dcb = ctrl as DarkComboBox;
                    if (dcb != null)
                    {
                        dcb.ApplyPalette(Palette);
                    }
                    else if (!(ctrl.Parent is FlatInputHost))
                    {
                        ctrl.BackColor = ctrl.Enabled ? Palette.Input : Palette.Card;
                        ctrl.ForeColor = ctrl.Enabled ? Palette.Text : Palette.TextDisabled;
                    }
                }
                for (int i = 0; i < InputBorders.Count; i++)
                {
                    InputBorders[i].BackColor = Palette.BorderControl;
                }
                if (StatusLabel != null)
                {
                    StatusLabel.ForeColor = LastConnOk ? Palette.Muted : Palette.DangerText;
                }
                if (SidebarStatusLbl != null)
                {
                    SidebarStatusLbl.ForeColor = LastConnOk ? Palette.Muted : Palette.DangerText;
                }
                if (TeamsCheckedList != null)
                {
                    TeamsCheckedList.BackColor = Palette.Input;
                    TeamsCheckedList.ForeColor = Palette.Text;
                }
                if (DeckCanvas != null)
                {
                    DeckCanvas.SetPalette(Palette);
                }
                ApplyCustomDirtyBarTheme();
                UpdateColorSwatchPreview();
                ApplyDemoTheme();
                ApplyVoiceTheme();
                ApplyDisplayTheme();
                ApplyAgentsTheme();

                if (Ctx != null) Ctx.SyncMenuTheme(Palette.Id);
            }
            finally
            {
                this.ResumeLayout(false);
            }
            this.Invalidate(true);
        }

        public void SyncStartupCheckbox()
        {
            SuppressStartupEvent = true;
            try
            {
                if (StartupToggle != null) StartupToggle.SetCheckedSilent(Program.IsStartupEnabled());
            }
            finally
            {
                SuppressStartupEvent = false;
            }
        }

        public void SyncDemoUi()
        {
            bool on = DemoSimulator.Enabled;
            int stateVal = on ? 1 : 0;
            SyncDemoTabToggle(on);
            if (LastSyncedDemoEnabled == stateVal) return;
            LastSyncedDemoEnabled = stateVal;
            if (SidebarDemoPill != null) SidebarDemoPill.Visible = on;
            if (Ctx != null) Ctx.SyncDemoMenu();
        }

        public void RefreshInfo()
        {
            if (this.IsDisposed || this.Disposing) return;
            if (Interlocked.CompareExchange(ref RefreshInFlight, 1, 0) != 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string primary = "";
                string urlText = "";
                string statusText = "";
                string errorText = "";
                bool ok = false;
                try
                {
                    primary = "http://127.0.0.1:" + Program.Port;
                    urlText = primary;
                    statusText = Program.GetStatusSummary();
                    ok = true;
                }
                catch (Exception ex)
                {
                    errorText = ex.Message;
                }
                finally
                {
                    Interlocked.Exchange(ref RefreshInFlight, 0);
                }

                if (this.IsDisposed || this.Disposing || !this.IsHandleCreated) return;
                try
                {
                    this.BeginInvoke(new MethodInvoker(delegate
                    {
                        if (this.IsDisposed || this.Disposing) return;
                        Color nextDotColor = ok ? Palette.Ok : Palette.DangerText;
                        bool dotChanged = (StatusDotColor.ToArgb() != nextDotColor.ToArgb());
                        LastConnOk = ok;
                        StatusDotColor = nextDotColor;
                        if (ok)
                        {
                            if (!string.IsNullOrEmpty(primary)) PrimaryUrl = primary;
                            if (UrlBox != null && !UrlBox.IsDisposed && !string.Equals(UrlBox.Text, urlText, StringComparison.Ordinal))
                            {
                                UrlBox.Text = urlText;
                            }
                            if (StatusLabel != null && !StatusLabel.IsDisposed)
                            {
                                if (!string.Equals(StatusLabel.Text, statusText, StringComparison.Ordinal))
                                {
                                    StatusLabel.Text = statusText;
                                }
                                if (StatusLabel.ForeColor != Palette.Muted) StatusLabel.ForeColor = Palette.Muted;
                            }
                            if (SidebarStatusLbl != null && !SidebarStatusLbl.IsDisposed)
                            {
                                string sbText = "Solo USB · :" + Program.Port;
                                if (!string.Equals(SidebarStatusLbl.Text, sbText, StringComparison.Ordinal))
                                {
                                    SidebarStatusLbl.Text = sbText;
                                }
                                if (SidebarStatusLbl.ForeColor != Palette.Muted) SidebarStatusLbl.ForeColor = Palette.Muted;
                            }
                        }
                        else
                        {
                            string msg = string.IsNullOrEmpty(errorText) ? "Error al consultar estado del servidor." : ("Error: " + errorText);
                            if (StatusLabel != null && !StatusLabel.IsDisposed)
                            {
                                if (!string.Equals(StatusLabel.Text, msg, StringComparison.Ordinal)) StatusLabel.Text = msg;
                                if (StatusLabel.ForeColor != Palette.DangerText) StatusLabel.ForeColor = Palette.DangerText;
                            }
                            if (SidebarStatusLbl != null && !SidebarStatusLbl.IsDisposed)
                            {
                                if (!string.Equals(SidebarStatusLbl.Text, "Error", StringComparison.Ordinal)) SidebarStatusLbl.Text = "Error";
                                if (SidebarStatusLbl.ForeColor != Palette.DangerText) SidebarStatusLbl.ForeColor = Palette.DangerText;
                            }
                        }
                        if (dotChanged)
                        {
                            if (SidebarStatusDot != null && !SidebarStatusDot.IsDisposed) SidebarStatusDot.Invalidate();
                            if (ConnStatusDot != null && !ConnStatusDot.IsDisposed) ConnStatusDot.Invalidate();
                        }
                    }));
                }
                catch { }
            });
        }
    }
}
